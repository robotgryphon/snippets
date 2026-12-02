using System;
using ModularContext.Generators.Support;

namespace ModularContext.Generators.Model;

/// <summary>A [DbModule] class declared in the current compilation.</summary>
internal sealed record ModuleModel(
    string? Namespace,
    string TypeName,
    string FullyQualifiedName,
    string Accessibility,
    string Name,
    string? Schema,
    bool IsPartial,
    EquatableArray<string> DependsOn,
    LocationInfo? Location);

internal enum MemberKind { Entity, Convention, Interceptor }

/// <summary>A type annotated with [ModuleEntity&lt;T&gt;] / [ModuleConvention&lt;T&gt;] / [ModuleInterceptor&lt;T&gt;].</summary>
internal sealed record ModuleMemberModel(
    MemberKind Kind,
    string ModuleFullyQualifiedName,
    string MemberFullyQualifiedName,
    bool AcceptsConventionDependencies);

/// <summary>A DbContext marked [UseDbModules].</summary>
internal sealed record ContextModel(
    string? Namespace,
    string TypeName,
    string FullyQualifiedName,
    string Accessibility,
    EquatableArray<string> AllowList);

/// <summary>Location detached from the syntax tree so it can live in a cached model.</summary>
internal sealed record LocationInfo(string FilePath, Microsoft.CodeAnalysis.Text.TextSpan Span, Microsoft.CodeAnalysis.Text.LinePositionSpan LineSpan)
{
    public Microsoft.CodeAnalysis.Location ToLocation()
        => Microsoft.CodeAnalysis.Location.Create(FilePath, Span, LineSpan);

    public static LocationInfo? From(Microsoft.CodeAnalysis.Location? location)
        => location?.SourceTree is null
            ? null
            : new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
}
