using CqrsApiExample.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CqrsApiExample.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages", Schemas.Messaging);

        // Chave Guid v7: não clusterizada, linhas clusterizadas pelo tempo (veja UserConfiguration).
        builder.HasKey(message => message.Id).IsClustered(false);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.HasIndex(message => message.OccurredAt).IsClustered();

        builder.Property(message => message.Type).HasMaxLength(256).IsRequired();
        builder.Property(message => message.Content).IsRequired();

        // Mantém barata a consulta do polling: só as mensagens ainda pendentes entram no índice.
        builder.HasIndex(message => message.NextAttemptAt)
               .HasFilter("[ProcessedAt] IS NULL")
               .HasDatabaseName("IX_OutboxMessages_Pending");
    }
}

internal sealed class OutboxMessageConsumerConfiguration : IEntityTypeConfiguration<OutboxMessageConsumer>
{
    public void Configure(EntityTypeBuilder<OutboxMessageConsumer> builder)
    {
        builder.ToTable("OutboxMessageConsumers", Schemas.Messaging);

        builder.HasKey(consumer => new { consumer.MessageId, consumer.HandlerName });
        builder.Property(consumer => consumer.HandlerName).HasMaxLength(256);

        builder.HasOne<OutboxMessage>()
               .WithMany()
               .HasForeignKey(consumer => consumer.MessageId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
