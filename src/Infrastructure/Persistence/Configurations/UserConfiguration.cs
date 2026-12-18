using CqrsApiExample.Domain.UserAggregate;
using CqrsApiExample.Domain.UserAggregate.ValueObjects;
using CqrsApiExample.Infrastructure.Persistence.DataModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CqrsApiExample.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<UserDataModel>
{
    // O maior nome de papel, com folga; o provider ADO.NET usa este tamanho no parâmetro.
    internal const int RoleMaxLength = 20;

    public void Configure(EntityTypeBuilder<UserDataModel> builder)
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

        // O tamanho vem do value object Email; o data model guarda o texto.
        builder.Property(u => u.Email)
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
}
