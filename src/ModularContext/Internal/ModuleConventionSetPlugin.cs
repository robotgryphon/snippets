using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;

namespace ModularContext.Internal;

/// <summary>
/// Replaces <c>OnModelCreating</c> hooks: every module's entities and conventions are applied
/// through EF's convention pipeline instead of the consumer's <c>ModelBuilder</c>.
/// </summary>
public sealed class ModuleConventionSetPlugin(
    IDbContextOptions options,
    ProviderConventionSetBuilderDependencies dependencies) : IConventionSetPlugin
{
    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        var modules = options.FindExtension<DbModulesOptionsExtension>()?.Modules ?? [];
        if (modules.Count == 0)
            return conventionSet;

        conventionSet.Add(new ModuleEntityConvention(modules));

        foreach (var module in modules)
            module.ConfigureConventions(conventionSet, dependencies);

        return conventionSet;
    }
}
