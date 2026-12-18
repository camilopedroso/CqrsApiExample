using CqrsApiExample.Domain.Common.Results;
using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CqrsApiExample.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    // O maior nome de papel, com folga; o provider ADO.NET usa este tamanho no parâmetro.
    internal const int RoleMaxLength = 20;

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", Schemas.Accounts);

        // Os ids são Guid v7, ordenados pelo tempo no .NET mas não no SQL Server, que ordena
        // uniqueidentifier pelos últimos bytes. Uma chave clusterizada neles dividiria páginas a cada
        // insert, então a chave é não clusterizada e as linhas são clusterizadas pela data de criação
        // (que também é a ordem da listagem).
        builder.HasKey(u => u.Id).IsClustered(false);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.HasIndex(u => u.CreatedAt).IsClustered();

        builder.Property(u => u.Name)
               .HasMaxLength(User.NameMaxLength)
               .IsRequired();

        builder.Property(u => u.Surname)
               .HasMaxLength(User.SurnameMaxLength)
               .IsRequired();

        // Por quê: Email é um value object, e a coluna continua sendo um
        // nvarchar(256) comum (o schema não muda).
        // Para que serve: o converter grava email.Value e, na leitura,
        // remonta o Email a partir do texto.
        // O que acontece se uma consulta usar u.Email.Value: o EF não a
        // traduz; compare o Email inteiro (u.Email == email).
        builder.Property(u => u.Email)
               .HasConversion(email => email.Value, value => ToEmail(value))
               .HasMaxLength(Email.MaxLength)
               .IsRequired();

        builder.HasIndex(u => u.Email).IsUnique();

        // A string autodescritiva do hasher, nunca a própria senha.
        builder.Property(u => u.PasswordHash)
               .HasMaxLength(User.PasswordHashMaxLength)
               .IsRequired();

        // Gravado pelo nome ("Member", "Admin"), não pelo número, para a tabela ser legível sozinha e
        // reordenar o enum não mudar em silêncio o papel de ninguém.
        builder.Property(u => u.Role)
               .HasConversion<string>()
               .HasMaxLength(RoleMaxLength)
               .IsRequired();
    }

    // Remonta o Email de um valor lido do banco. O que está gravado já
    // passou por Email.Create, então a validação aqui sempre passa.
    private static Email ToEmail(string value)
    {
        Result<Email> result = Email.Create(value);
        Email email = result.Value;
        return email;
    }
}
