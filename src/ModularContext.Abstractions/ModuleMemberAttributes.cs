namespace ModularContext;

/// <summary>
/// Adds the annotated entity type to the model of any context using <typeparamref name="TModule"/>.
/// Replaces hand-written <c>modelBuilder.Entity&lt;T&gt;()</c> / <c>DbSet&lt;T&gt;</c> wiring.
/// Per-entity configuration should still use EF's own <c>[EntityTypeConfiguration]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ModuleEntityAttribute<TModule> : Attribute
    where TModule : class;

/// <summary>
/// Registers the annotated EF Core model convention (any <c>IConvention</c> implementation) with
/// contexts using <typeparamref name="TModule"/>, via an <c>IConventionSetPlugin</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ModuleConventionAttribute<TModule> : Attribute
    where TModule : class;

/// <summary>
/// Registers the annotated EF Core interceptor (any <c>IInterceptor</c> implementation) in the
/// context's internal service provider for contexts using <typeparamref name="TModule"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ModuleInterceptorAttribute<TModule> : Attribute
    where TModule : class;
