namespace CqrsApiExample.Infrastructure.Persistence;

/// <summary>
///     Papéis de banco criados pelas migrations. A API conecta com um usuário que só é
///     membro de <see cref="Application"/>, nunca como <c>sa</c> ou como dono do banco.
/// </summary>
internal static class DatabaseRoles
{
    /// <summary>
    ///     O que a API em execução pode fazer: ler e gravar linhas nos próprios schemas (<c>Accounts</c>,
    ///     <c>Messaging</c>), e nada mais. Sem DDL, sem <c>dbo</c> (então nem o histórico das
    ///     migrations), sem direitos de servidor. Se um dia a API for enganada e rodar um SQL
    ///     escolhido por um atacante, esse SQL não consegue apagar uma tabela nem ler outro banco.
    /// </summary>
    /// <remarks>
    ///     Criado pela migration <c>AddApplicationRole</c>, para todo ambiente receber as mesmas
    ///     permissões. Depois, cada ambiente adiciona o próprio login a ele (em Development, quem
    ///     faz isso é o <c>DevelopmentDatabaseLogin</c>). Um schema novo precisa de uma migration que
    ///     dê permissão nele a este papel.
    /// </remarks>
    public const string Application = "cqrs_api_app_role";
}
