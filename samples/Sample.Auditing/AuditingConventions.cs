using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using ModularContext;

namespace Sample.Auditing;

/// <summary>
/// Example model convention contributed by a module. Annotates every entity in the model;
/// stands in for what used to be a ModelBuilder hook.
/// </summary>
[ModuleConvention<AuditingModule>]
public sealed class AuditedAnnotationConvention : IModelFinalizingConvention
{
    public const string Annotation = "Sample:Audited";

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (entityType.ClrType != typeof(AuditEntry))
                entityType.SetAnnotation(Annotation, true);
        }
    }
}
