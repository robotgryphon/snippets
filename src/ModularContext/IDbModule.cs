using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ModularContext;

/// <summary>
/// Implemented by the generator on every <see cref="DbModuleAttribute"/> class. Describes what the
/// module contributes; the runtime applies it through EF Core extension points.
/// Hand-written implementations are possible but not the intended path.
/// </summary>
public interface IDbModule
{
    string Name { get; }

    string? Schema { get; }

    IReadOnlyList<Type> DependsOn { get; }

    /// <summary>Entity CLR types from <c>[ModuleEntity&lt;TModule&gt;]</c>.</summary>
    IReadOnlyList<Type> EntityTypes { get; }

    /// <summary>Adds <c>[ModuleConvention&lt;TModule&gt;]</c> conventions to the context's convention set.</summary>
    void ConfigureConventions(ConventionSet conventionSet, ProviderConventionSetBuilderDependencies dependencies);

    /// <summary>
    /// Registers services into EF Core's <em>internal</em> service provider
    /// (e.g. <c>[ModuleInterceptor&lt;TModule&gt;]</c> interceptors as <c>IInterceptor</c>).
    /// </summary>
    void ConfigureServices(IServiceCollection efServices);
}
