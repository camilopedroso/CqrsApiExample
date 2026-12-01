using CqrsApiExample.Application.Common.Interfaces.Authentication;
using CqrsApiExample.Domain.Common.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CqrsApiExample.Infrastructure.Persistence.Interceptors;

/// <summary>
///     Preenche os campos de auditoria (<see cref="Entity.CreatedAt"/>/<see cref="Entity.CreatedBy"/> nas
///     entidades novas, <see cref="Entity.ModifiedAt"/>/<see cref="Entity.ModifiedBy"/> nas alteradas)
///     logo antes de as alterações serem salvas, para nem o domínio nem os handlers lidarem com auditoria.
/// </summary>
/// <remarks>
///     Um singleton compartilhado por todos os <see cref="ApplicationDbContext"/>. Isso funciona porque
///     o <see cref="ICurrentUser"/> é lido na hora de salvar, e a implementação dele na API já sabe
///     qual é a requisição (lê o <c>HttpContext</c> do ambiente), então a mesma instância dá a cada
///     requisição o seu próprio usuário. Fora de uma requisição o usuário é anônimo e os campos "by"
///     ficam nulos. A <c>AdoUnitOfWork</c> preenche os mesmos campos no provider ADO.NET.
/// </remarks>
internal sealed class AuditableEntityInterceptor(TimeProvider timeProvider, ICurrentUser currentUser) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData,
                                                          InterceptionResult<int> result)
    {
        UpdateAuditFields(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
                                                                          InterceptionResult<int> result,
                                                                          CancellationToken cancellationToken = default)
    {
        UpdateAuditFields(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void UpdateAuditFields(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Lidos uma vez, para todas as entidades desta gravação terem o mesmo instante e o mesmo usuário.
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        Guid? userId = currentUser.Id;

        foreach (var entry in context.ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(e => e.CreatedAt).CurrentValue = now;
                entry.Property(e => e.CreatedBy).CurrentValue = userId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(e => e.ModifiedAt).CurrentValue = now;
                entry.Property(e => e.ModifiedBy).CurrentValue = userId;
            }
        }
    }
}
