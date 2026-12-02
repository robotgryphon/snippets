using System.ComponentModel;

namespace ModularContext;

/// <summary>
/// Emitted by the generator into each module assembly. Lets a downstream compilation enumerate
/// modules from referenced assemblies purely from metadata. Not intended to be written by hand.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
public sealed class DbModuleManifestAttribute(Type moduleType) : Attribute
{
    public Type ModuleType { get; } = moduleType;
}
