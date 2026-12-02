using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ModularContext.Internal;

/// <summary>
/// Carries the module set on <c>DbContextOptions</c> and wires it into EF's internal service provider.
/// </summary>
public sealed class DbModulesOptionsExtension : IDbContextOptionsExtension
{
    private DbContextOptionsExtensionInfo? _info;

    public DbModulesOptionsExtension() : this([]) { }

    private DbModulesOptionsExtension(IReadOnlyList<IDbModule> modules) => Modules = modules;

    public IReadOnlyList<IDbModule> Modules { get; }

    public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    public DbModulesOptionsExtension WithModules(IEnumerable<IDbModule> modules)
    {
        var merged = Modules.ToList();
        foreach (var module in modules)
        {
            if (!merged.Any(m => m.GetType() == module.GetType()))
                merged.Add(module);
        }

        return new DbModulesOptionsExtension(merged);
    }

    public void ApplyServices(IServiceCollection services)
    {
        new EntityFrameworkServicesBuilder(services)
            .TryAdd<IConventionSetPlugin, ModuleConventionSetPlugin>();

        foreach (var module in Modules)
            module.ConfigureServices(services);
    }

    public void Validate(IDbContextOptions options)
    {
        // TODO: verify DependsOn is satisfied and order modules topologically.
    }

    private sealed class ExtensionInfo(DbModulesOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        private new DbModulesOptionsExtension Extension => (DbModulesOptionsExtension)base.Extension;

        public override bool IsDatabaseProvider => false;

        public override string LogFragment
            => $"Modules=[{string.Join(", ", Extension.Modules.Select(m => m.Name))}] ";

        // The module set changes the internal service provider (conventions, interceptors),
        // so it must participate in EF's provider cache key.
        public override int GetServiceProviderHashCode()
        {
            var hash = new HashCode();
            foreach (var module in Extension.Modules)
                hash.Add(module.GetType());
            return hash.ToHashCode();
        }

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ExtensionInfo o
               && o.Extension.Modules.Select(m => m.GetType())
                   .SequenceEqual(Extension.Modules.Select(m => m.GetType()));

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
            foreach (var module in Extension.Modules)
                debugInfo[$"ModularContext:Module:{module.Name}"] = module.GetType().FullName ?? module.Name;
        }
    }
}
