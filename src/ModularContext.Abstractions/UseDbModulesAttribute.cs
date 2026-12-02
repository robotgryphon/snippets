namespace ModularContext;

/// <summary>
/// Opt-in marker for a consuming <c>DbContext</c>. The generator emits a single extension,
/// <c>Use{Context}Modules(this DbContextOptionsBuilder&lt;TContext&gt;)</c>, that registers every
/// module visible to the compilation (local + referenced assemblies). The context itself needs no
/// <c>OnModelCreating</c> wiring and does not need to be <c>partial</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class UseDbModulesAttribute : Attribute
{
    /// <summary>
    /// Optional allow-list. When empty, all discovered modules are included.
    /// </summary>
    public Type[] Modules { get; init; } = [];
}
