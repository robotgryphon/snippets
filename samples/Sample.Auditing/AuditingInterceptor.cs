using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ModularContext;

namespace Sample.Auditing;

/// <summary>Records an <see cref="AuditEntry"/> for every added/modified/deleted entity.</summary>
[ModuleInterceptor<AuditingModule>]
public sealed class AuditingInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Audit(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Audit(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Audit(DbContext? context)
    {
        if (context is null)
            return;

        var entries = context.ChangeTracker.Entries()
            .Where(e => e.Entity is not AuditEntry && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => new AuditEntry
            {
                EntityType = e.Metadata.ClrType.Name,
                State = e.State.ToString(),
                At = DateTimeOffset.UtcNow,
            })
            .ToList();

        context.Set<AuditEntry>().AddRange(entries);
    }
}
