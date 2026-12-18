using System.Data;
using System.Text;
using CqrsApiExample.Application.Common.Exceptions;
using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Application.Common.Interfaces.Persistence;
using CqrsApiExample.Domain.Common.Models;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Outbox;
using CqrsApiExample.Infrastructure.Persistence.Configurations;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using Microsoft.Data.SqlClient;

namespace CqrsApiExample.Infrastructure.Persistence.Ado;

/// <summary>Como a <see cref="AdoUnitOfWork"/> envia seus comandos ao SQL Server.</summary>
internal enum AdoWriteMode
{
    /// <summary>
    ///     Um único comando com a transação e todos os INSERTs: uma só ida e volta,
    ///     como o command batching do EF Core (o padrão).
    /// </summary>
    Batched,

    /// <summary>
    ///     Uma transação no cliente e um comando por INSERT: o BEGIN, cada INSERT e o
    ///     COMMIT são idas e voltas separadas. Existe para medir o que o batching economiza.
    /// </summary>
    CommandPerStatement
}

/// <summary>
///     Versão ADO.NET da <c>UnitOfWork</c>. Insere os agregados adicionados neste
///     escopo, atualiza os carregados que mudaram, e grava os eventos de
///     domínio (como linhas do outbox) numa só transação, então a
///     garantia do outbox é a mesma do EF Core: os eventos existem se, e somente se,
///     as alterações foram confirmadas. O <see cref="AdoWriteMode"/> decide se
///     isso leva uma ida e volta ou uma por comando.
/// </summary>
/// <remarks>
///     Usada quando <c>Persistence:Provider</c> é <c>Ado</c>. Scoped, como o
///     <see cref="AggregateChangeSet"/> que ela compartilha com o <c>AdoUserRepository</c>: o repositório
///     registra no change set o que adiciona e o que carrega, e esta classe
///     converte os agregados em data models (<see cref="DataModelMapper"/>)
///     e os grava. Um carregado só gera UPDATE se o data model dele mudou
///     (<see cref="AuditableDataModel.HasSameValuesAs"/>). Um novo data model
///     precisa de um caso em <see cref="Insert(AuditableDataModel, string)"/>
///     e em <see cref="Update(AuditableDataModel, string)"/>. Deletes ainda
///     não existem.
///     As migrations do EF são donas do schema, então o SQL abaixo precisa acompanhá-las.
/// </remarks>
internal sealed class AdoUnitOfWork(
    SqlConnectionFactory connections,
    AggregateChangeSet changes,
    TimeProvider timeProvider,
    ICurrentUser currentUser,
    AdoWriteMode mode = AdoWriteMode.Batched) : IUnitOfWork
{
    // Exposto para os testes conferirem qual modo a DI escolheu (sempre Batched).
    public AdoWriteMode Mode => mode;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        List<AggregateRoot> added = [.. changes.Added];
        List<LoadedAggregate> loaded = [.. changes.Loaded];

        // Só os carregados que mudaram geram UPDATE: um command que só leu
        // não escreve nada, e o ModifiedAt não muda à toa.
        List<LoadedAggregate> changed = [.. loaded.Where(HasChanged)];

        List<AggregateRoot> loadedAggregates = [.. loaded.Select(item => item.Aggregate)];
        List<AggregateRoot> aggregates = [.. added, .. loadedAggregates];
        List<IDomainEvent> domainEvents = [.. aggregates.SelectMany(aggregate => aggregate.GetDomainEvents())];

        if (added.Count == 0 && changed.Count == 0 && domainEvents.Count == 0)
        {
            return;
        }

        // Lido uma vez, para os agregados e suas linhas do outbox terem o mesmo horário.
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        // Aqui não há interceptor: CreatedAt/CreatedBy (inserts) e
        // ModifiedAt/ModifiedBy (updates) são preenchidos nos data models, o
        // trabalho que o AuditableEntityInterceptor faz no EF Core. "By" fica
        // nulo quando ninguém está autenticado.
        Guid? userId = currentUser.Id;
        List<AuditableDataModel> inserts = [.. added.Select(ToCreatedDataModel)];
        List<AuditableDataModel> updates = [.. changed.Select(ToModifiedDataModel)];

        // A mesma serialização da unit of work do EF: (nome completo do tipo, JSON).
        // Montadas uma vez, fora da retentativa, para toda tentativa inserir os mesmos ids de mensagem.
        List<OutboxMessage> outboxMessages = [.. domainEvents.Select(domainEvent => ToOutboxMessage(domainEvent, now))];

        try
        {
            // Em falhas transitórias, repete a unidade inteira (nova conexão, nova transação, todos os
            // INSERTs), nunca um comando dentro de uma transação que já falhou.
            await AdoRetry.ExecuteAsync(SaveOnceAsync, cancellationToken);
        }
        catch (SqlException ex) when (SqlServerErrors.IsUniqueViolation(ex))
        {
            // 2601/2627 (por exemplo, um email duplicado): a transação foi desfeita, então
            // nem o usuário nem sua linha do outbox existem. Traduzida para a exceção da
            // Application, como faz a unit of work do EF; não é transitória, então nunca é repetida.
            throw new UniqueConstraintViolationException(ex.Message, ex);
        }

        // Só depois de um commit bem-sucedido: se a gravação falhou, os agregados mantêm seus
        // eventos e o change set os mantém, então nada se perde antes de a requisição terminar.
        // (A unit of work do EF limpa os eventos antes de salvar.)
        aggregates.ForEach(aggregate => aggregate.ClearDomainEvents());
        changes.ClearAdded();

        // O que agora está no banco vira o original: um segundo
        // SaveChangesAsync só grava o que mudar daqui em diante.
        List<LoadedAggregate> saved = [.. loaded.Select(ToSaved)];
        changes.ReplaceLoaded(saved);

        // Uma tentativa: monta os comandos, abre uma conexão e os executa numa transação.
        async Task SaveOnceAsync(CancellationToken token)
        {
            // Montados a cada tentativa: um SqlParameter não pode ser adicionado a um segundo comando.
            // Cada comando ganha seu próprio prefixo de parâmetro (a0_, a1_, m0_...), para poderem
            // dividir um único comando no modo Batched.
            List<Statement> insertStatements = [.. inserts.Select(InsertDataModel)];
            List<Statement> updateStatements = [.. updates.Select(UpdateDataModel)];
            List<Statement> outboxStatements = [.. outboxMessages.Select(InsertOutboxMessage)];
            List<Statement> statements = [.. insertStatements, .. updateStatements, .. outboxStatements];

            // Conexão do pool, aberta a cada tentativa e devolvida ao pool no fim.
            await using SqlConnection connection = await connections.OpenAsync(token);

            if (mode == AdoWriteMode.Batched)
            {
                await ExecuteBatchedAsync(statements, connection, token);
            }
            else
            {
                await ExecuteCommandPerStatementAsync(statements, connection, token);
            }
        }

        AuditableDataModel ToCreatedDataModel(AggregateRoot aggregate)
        {
            AuditableDataModel dataModel = DataModelMapper.ToDataModel(aggregate);
            dataModel.CreatedAt = now;
            dataModel.CreatedBy = userId;

            return dataModel;
        }

        AuditableDataModel ToModifiedDataModel(LoadedAggregate item)
        {
            AuditableDataModel dataModel = DataModelMapper.ToDataModel(item.Aggregate);
            dataModel.ModifiedAt = now;
            dataModel.ModifiedBy = userId;

            return dataModel;
        }

        static bool HasChanged(LoadedAggregate item)
        {
            AuditableDataModel current = DataModelMapper.ToDataModel(item.Aggregate);
            bool same = current.HasSameValuesAs(item.Original);

            return !same;
        }

        static LoadedAggregate ToSaved(LoadedAggregate item)
        {
            AuditableDataModel current = DataModelMapper.ToDataModel(item.Aggregate);
            LoadedAggregate saved = new(item.Aggregate, current);

            return saved;
        }

        static Statement UpdateDataModel(AuditableDataModel dataModel, int index)
        {
            string prefix = $"u{index}_";

            return Update(dataModel, prefix);
        }

        static Statement InsertDataModel(AuditableDataModel dataModel, int index)
        {
            string prefix = $"a{index}_";

            return Insert(dataModel, prefix);
        }

        static Statement InsertOutboxMessage(OutboxMessage message, int index)
        {
            string prefix = $"m{index}_";

            return Insert(message, prefix);
        }
    }

    /// <summary>
    ///     Uma ida e volta. O XACT_ABORT ON é o que torna isso seguro: qualquer erro (por exemplo,
    ///     uma violação de unicidade) aborta o lote e desfaz a transação.
    ///     Sem ele, um INSERT que falha só encerra aquele comando, e o COMMIT
    ///     gravaria a linha do outbox de um usuário que nunca foi salvo.
    ///     O SQL Server aceita até 2100 parâmetros por comando (cerca de 150 usuários
    ///     com seus eventos), muito mais do que uma unit of work salva hoje.
    /// </summary>
    private static async Task ExecuteBatchedAsync(List<Statement> statements,
                                                  SqlConnection connection,
                                                  CancellationToken cancellationToken)
    {
        StringBuilder sql = new();
        sql.AppendLine("SET XACT_ABORT ON;");
        sql.AppendLine("BEGIN TRANSACTION;");
        statements.ForEach(statement => sql.AppendLine(statement.Sql));
        sql.AppendLine("COMMIT TRANSACTION;");

        string sqlString = sql.ToString();
        SqlParameter[] parameters = [.. statements.SelectMany(statement => statement.Parameters)];

        await using SqlCommand command = new(sqlString, connection);
        command.Parameters.AddRange(parameters);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteCommandPerStatementAsync(List<Statement> statements,
                                                              SqlConnection connection,
                                                              CancellationToken cancellationToken)
    {
        // Descartar uma transação sem commit a desfaz.
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        foreach (Statement statement in statements)
        {
            await using SqlCommand command = new(statement.Sql, connection, transaction);
            command.Parameters.AddRange(statement.Parameters);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // NextAttemptAt = agora: pronta para o OutboxProcessor imediatamente.
    private static OutboxMessage ToOutboxMessage(IDomainEvent domainEvent, DateTime now)
    {
        (string type, string content) = OutboxSerializer.Serialize(domainEvent);

        OutboxMessage message = new()
        {
            Type = type,
            Content = content,
            OccurredAt = now,
            NextAttemptAt = now
        };

        return message;
    }

    // O equivalente ADO.NET do modelo do EF: um caso por data model que pode ser salvo.
    // Falha de forma explícita em vez de pular em silêncio um data model que não conhece.
    private static Statement Insert(AuditableDataModel dataModel, string prefix)
    {
        if (dataModel is UserDataModel user)
        {
            return InsertUser(user, prefix);
        }

        string typeName = dataModel.GetType().Name;
        throw new NotSupportedException($"O provider ADO.NET ainda não sabe inserir '{typeName}'.");
    }

    // Os nomes dos parâmetros levam um prefixo, para vários comandos dividirem um só.
    // As tabelas são qualificadas com o schema (nunca dbo). SqlDbType e tamanhos explícitos,
    // tirados das constantes da entidade, batem com as colunas e mantêm o plano de execução estável.
    private static Statement InsertUser(UserDataModel user, string p)
    {
        string sql = $"""
                      INSERT INTO [{Schemas.Accounts}].[Users] ([Id], [Name], [Surname], [Email], [PasswordHash], [Role], [CreatedAt], [CreatedBy], [ModifiedAt], [ModifiedBy])
                      VALUES (@{p}Id, @{p}Name, @{p}Surname, @{p}Email, @{p}PasswordHash, @{p}Role, @{p}CreatedAt, @{p}CreatedBy, NULL, NULL);
                      """;

        SqlParameter[] parameters =
        [
            Parameter($"@{p}Id", SqlDbType.UniqueIdentifier, user.Id),
            Parameter($"@{p}Name", SqlDbType.NVarChar, user.Name, Name.MaxLength),
            Parameter($"@{p}Surname", SqlDbType.NVarChar, user.Surname, Surname.MaxLength),
            Parameter($"@{p}Email", SqlDbType.NVarChar, user.Email, Email.MaxLength),
            Parameter($"@{p}PasswordHash", SqlDbType.NVarChar, user.PasswordHash, User.PasswordHashMaxLength),
            // Pelo nome, como no mapeamento do EF (HasConversion<string>).
            Parameter($"@{p}Role", SqlDbType.NVarChar, user.Role.ToString(), UserConfiguration.RoleMaxLength),
            // DateTime2 explícito: o mapeamento padrão de DateTime arredondaria para 3,33 ms.
            Parameter($"@{p}CreatedAt", SqlDbType.DateTime2, user.CreatedAt),
            // DBNull, não null: um SqlParameter com Value nulo nem é enviado.
            Parameter($"@{p}CreatedBy", SqlDbType.UniqueIdentifier, (object?)user.CreatedBy ?? DBNull.Value)
        ];

        return new Statement(sql, parameters);
    }

    // O UPDATE de um data model que mudou. Falha de forma explícita para um
    // data model que ainda não tem UPDATE, como o Insert.
    private static Statement Update(AuditableDataModel dataModel, string prefix)
    {
        if (dataModel is UserDataModel user)
        {
            return UpdateUser(user, prefix);
        }

        string typeName = dataModel.GetType().Name;
        throw new NotSupportedException($"O provider ADO.NET ainda não sabe atualizar '{typeName}'.");
    }

    // Todas as colunas de negócio, mais ModifiedAt/ModifiedBy. CreatedAt e
    // CreatedBy nunca mudam depois do insert.
    private static Statement UpdateUser(UserDataModel user, string p)
    {
        string sql = $"""
                      UPDATE [{Schemas.Accounts}].[Users]
                      SET [Name] = @{p}Name, [Surname] = @{p}Surname, [Email] = @{p}Email,
                          [PasswordHash] = @{p}PasswordHash, [Role] = @{p}Role,
                          [ModifiedAt] = @{p}ModifiedAt, [ModifiedBy] = @{p}ModifiedBy
                      WHERE [Id] = @{p}Id;
                      """;

        SqlParameter[] parameters =
        [
            Parameter($"@{p}Id", SqlDbType.UniqueIdentifier, user.Id),
            Parameter($"@{p}Name", SqlDbType.NVarChar, user.Name, Name.MaxLength),
            Parameter($"@{p}Surname", SqlDbType.NVarChar, user.Surname, Surname.MaxLength),
            Parameter($"@{p}Email", SqlDbType.NVarChar, user.Email, Email.MaxLength),
            Parameter($"@{p}PasswordHash", SqlDbType.NVarChar, user.PasswordHash, User.PasswordHashMaxLength),
            Parameter($"@{p}Role", SqlDbType.NVarChar, user.Role.ToString(), UserConfiguration.RoleMaxLength),
            // DateTime2 explícito, como no insert; o valor sempre existe num update.
            Parameter($"@{p}ModifiedAt", SqlDbType.DateTime2, user.ModifiedAt!.Value),
            Parameter($"@{p}ModifiedBy", SqlDbType.UniqueIdentifier, (object?)user.ModifiedBy ?? DBNull.Value)
        ];

        return new Statement(sql, parameters);
    }

    // Uma mensagem nova: sem lease, não processada, sem tentativas (LockedUntil, ProcessedAt e
    // Error ficam NULL). Os tamanhos seguem a OutboxMessageConfiguration: Type é nvarchar(256),
    // Content é nvarchar(max) (tamanho -1).
    private static Statement Insert(OutboxMessage message, string p)
    {
        string sql = $"""
                      INSERT INTO [{Schemas.Messaging}].[OutboxMessages] ([Id], [Type], [Content], [OccurredAt], [NextAttemptAt], [Attempts])
                      VALUES (@{p}Id, @{p}Type, @{p}Content, @{p}OccurredAt, @{p}NextAttemptAt, 0);
                      """;

        SqlParameter[] parameters =
        [
            Parameter($"@{p}Id", SqlDbType.UniqueIdentifier, message.Id),
            Parameter($"@{p}Type", SqlDbType.NVarChar, message.Type, 256),
            Parameter($"@{p}Content", SqlDbType.NVarChar, message.Content, -1),
            Parameter($"@{p}OccurredAt", SqlDbType.DateTime2, message.OccurredAt),
            Parameter($"@{p}NextAttemptAt", SqlDbType.DateTime2, message.NextAttemptAt)
        ];

        return new Statement(sql, parameters);
    }

    private static SqlParameter Parameter(string name, SqlDbType type, object value, int size = 0)
    {
        SqlParameter parameter = new(name, type, size) { Value = value };

        return parameter;
    }

    // Um INSERT e seus parâmetros; o modo de escrita decide como os comandos são enviados.
    private sealed record Statement(string Sql, SqlParameter[] Parameters);
}
