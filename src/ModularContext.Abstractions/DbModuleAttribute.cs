namespace ModularContext;

/// <summary>
/// Declares a database module. Apply to a <c>partial</c> class; the generator implements
/// <c>IDbModule</c> on it and emits an assembly-level <see cref="DbModuleManifestAttribute"/>
/// so consuming projects can discover it without reflection.
/// </summary>
/// <example>
/// <code>
/// [DbModule("Auditing", Schema = "audit")]
/// public sealed partial class AuditingModule;
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class DbModuleAttribute(string name) : Attribute
{
    /// <summary>Stable module name; used for diagnostics, debug info and service-provider caching.</summary>
    public string Name { get; } = name;

    /// <summary>Optional default schema for entities owned by this module.</summary>
    public string? Schema { get; init; }

    /// <summary>Modules that must be present (and applied first) for this module to work.</summary>
    public Type[] DependsOn { get; init; } = [];
}
