using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ModularContext.Internal;

namespace ModularContext;

/// <summary>
/// Low-level registration API. Consumers normally call the generated
/// <c>Use{Context}Modules()</c> extension instead of this.
/// </summary>
public static class DbModulesOptionsBuilderExtensions
{
    public static DbContextOptionsBuilder AddDbModules(this DbContextOptionsBuilder optionsBuilder, params IEnumerable<IDbModule> modules)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(modules);

        var existing = optionsBuilder.Options.FindExtension<DbModulesOptionsExtension>();
        var extension = (existing ?? new DbModulesOptionsExtension()).WithModules(modules);

        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension);
        return optionsBuilder;
    }

    public static DbContextOptionsBuilder<TContext> AddDbModules<TContext>(this DbContextOptionsBuilder<TContext> optionsBuilder, params IEnumerable<IDbModule> modules)
        where TContext : DbContext
        => (DbContextOptionsBuilder<TContext>)((DbContextOptionsBuilder)optionsBuilder).AddDbModules(modules);
}
