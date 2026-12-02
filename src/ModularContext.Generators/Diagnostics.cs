using Microsoft.CodeAnalysis;

namespace ModularContext.Generators;

internal static class Diagnostics
{
    private const string Category = "ModularContext";

    public static readonly DiagnosticDescriptor ModuleMustBePartial = new(
        "MCX0001", "Module type must be partial",
        "'{0}' is marked [DbModule] but is not declared partial",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MemberTargetsNonModule = new(
        "MCX0002", "Module member targets a non-module type",
        "'{0}' is assigned to '{1}', which is not marked [DbModule]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    // TODO: MCX0003 convention type does not implement IConvention
    // TODO: MCX0004 interceptor type does not implement IInterceptor
    // TODO: MCX0005 module dependency cycle
}
