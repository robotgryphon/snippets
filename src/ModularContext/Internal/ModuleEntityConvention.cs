using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace ModularContext.Internal;

/// <summary>
/// Adds each module's entity types to the model at initialization, so the consumer needs neither
/// <c>DbSet&lt;T&gt;</c> properties nor <c>modelBuilder.Entity&lt;T&gt;()</c> calls.
/// </summary>
public sealed class ModuleEntityConvention(IReadOnlyList<IDbModule> modules) : IModelInitializedConvention
{
    public void ProcessModelInitialized(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var module in modules)
        {
            foreach (var entityType in module.EntityTypes)
            {
                modelBuilder.Entity(entityType, fromDataAnnotation: true);
                // TODO: apply module.Schema as the default schema for these entity types
                // (relational-only; likely a separate IEntityTypeAddedConvention in a .Relational package).
            }
        }
    }
}
