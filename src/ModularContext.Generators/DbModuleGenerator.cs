using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ModularContext.Generators.Emit;
using ModularContext.Generators.Model;
using ModularContext.Generators.Support;

namespace ModularContext.Generators;

/// <summary>
/// Pipelines:
/// <list type="number">
/// <item>[DbModule] classes + their [ModuleEntity/Convention/Interceptor&lt;T&gt;] members
///   → <c>partial class T : IDbModule</c> and an assembly-level <c>[DbModuleManifest]</c>.</item>
/// <item>[UseDbModules] contexts + local modules + manifests from referenced assemblies
///   → one <c>Use{Context}Modules()</c> options-builder extension per context.</item>
/// </list>
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class DbModuleGenerator : IIncrementalGenerator
{
    private static readonly SymbolDisplayFormat Fqn = SymbolDisplayFormat.FullyQualifiedFormat;

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var modules = context.SyntaxProvider.ForAttributeWithMetadataName(
                WellKnown.DbModuleAttribute,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (ctx, ct) => ParseModule(ctx, ct))
            .WithTrackingName("Modules");

        var members = Members(context, WellKnown.ModuleEntityAttribute, MemberKind.Entity)
            .Collect()
            .Combine(Members(context, WellKnown.ModuleConventionAttribute, MemberKind.Convention).Collect())
            .Combine(Members(context, WellKnown.ModuleInterceptorAttribute, MemberKind.Interceptor).Collect())
            .Select(static (t, _) => t.Left.Left.AddRange(t.Left.Right).AddRange(t.Right).ToEquatableArray())
            .WithTrackingName("Members");

        var contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
                WellKnown.UseDbModulesAttribute,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (ctx, _) => ParseContext(ctx))
            .WithTrackingName("Contexts");

        // TODO: this re-runs on every compilation change; consider narrowing to MetadataReferencesProvider.
        var referencedModules = context.CompilationProvider
            .Select(static (c, ct) => ReadReferencedManifests(c, ct))
            .WithTrackingName("ReferencedModules");

        context.RegisterSourceOutput(modules.Combine(members), static (spc, pair) =>
        {
            var (module, allMembers) = pair;
            if (!module.IsPartial)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.ModuleMustBePartial, module.Location?.ToLocation(), module.TypeName));
                return;
            }

            var own = allMembers.Where(m => m.ModuleFullyQualifiedName == module.FullyQualifiedName).ToImmutableArray();
            spc.AddSource($"{Hint(module.FullyQualifiedName)}.DbModule.g.cs", ModuleEmitter.Emit(module, own));
        });

        // TODO: report MCX0002 for members whose module type isn't a [DbModule].

        var discovery = modules.Collect().Combine(referencedModules);
        context.RegisterSourceOutput(contexts.Combine(discovery), static (spc, pair) =>
        {
            var (ctx, (local, referenced)) = pair;
            var all = local.Where(m => m.IsPartial).Select(m => m.FullyQualifiedName)
                .Concat(referenced)
                .Distinct()
                .Where(m => ctx.AllowList.Length == 0 || ctx.AllowList.Items.Contains(m))
                .ToImmutableArray();

            spc.AddSource($"{Hint(ctx.FullyQualifiedName)}.DbModules.g.cs", ContextExtensionEmitter.Emit(ctx, all));
        });
    }

    private static IncrementalValuesProvider<ModuleMemberModel> Members(
        IncrementalGeneratorInitializationContext context, string metadataName, MemberKind kind)
        => context.SyntaxProvider.ForAttributeWithMetadataName(
                metadataName,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: (ctx, _) => ParseMembers(ctx, kind))
            .SelectMany(static (m, _) => m);

    // ---- parse ----

    private static ModuleModel ParseModule(GeneratorAttributeSyntaxContext ctx, CancellationToken ct)
    {
        var type = (INamedTypeSymbol)ctx.TargetSymbol;
        var node = (ClassDeclarationSyntax)ctx.TargetNode;
        var attribute = ctx.Attributes[0];

        var name = attribute.ConstructorArguments.FirstOrDefault().Value as string ?? type.Name;
        string? schema = null;
        var dependsOn = ImmutableArray<string>.Empty;

        foreach (var named in attribute.NamedArguments)
        {
            ct.ThrowIfCancellationRequested();
            switch (named.Key)
            {
                case "Schema":
                    schema = named.Value.Value as string;
                    break;
                case "DependsOn" when !named.Value.IsNull:
                    dependsOn = named.Value.Values
                        .Select(v => (v.Value as ITypeSymbol)?.ToDisplayString(Fqn))
                        .Where(v => v is not null)
                        .Select(v => v!)
                        .ToImmutableArray();
                    break;
            }
        }

        return new ModuleModel(
            Namespace: NamespaceOf(type),
            TypeName: type.Name,
            FullyQualifiedName: type.ToDisplayString(Fqn),
            Accessibility: AccessibilityKeyword(type.DeclaredAccessibility),
            Name: name,
            Schema: schema,
            IsPartial: node.Modifiers.Any(SyntaxKind.PartialKeyword),
            DependsOn: dependsOn.ToEquatableArray(),
            Location: LocationInfo.From(node.Identifier.GetLocation()));
    }

    private static ImmutableArray<ModuleMemberModel> ParseMembers(GeneratorAttributeSyntaxContext ctx, MemberKind kind)
    {
        var type = (INamedTypeSymbol)ctx.TargetSymbol;
        var builder = ImmutableArray.CreateBuilder<ModuleMemberModel>(ctx.Attributes.Length);

        foreach (var attribute in ctx.Attributes)
        {
            if (attribute.AttributeClass is not { TypeArguments.Length: 1 } attributeClass)
                continue;

            var moduleType = attributeClass.TypeArguments[0];

            var acceptsDeps = kind == MemberKind.Convention && type.InstanceConstructors.Any(c =>
                c.Parameters.Length == 1 &&
                c.Parameters[0].Type.ToDisplayString() ==
                "Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure.ProviderConventionSetBuilderDependencies");

            builder.Add(new ModuleMemberModel(kind, moduleType.ToDisplayString(Fqn), type.ToDisplayString(Fqn), acceptsDeps));
        }

        return builder.ToImmutable();
    }

    private static ContextModel ParseContext(GeneratorAttributeSyntaxContext ctx)
    {
        var type = (INamedTypeSymbol)ctx.TargetSymbol;
        var allow = ctx.Attributes[0].NamedArguments
            .Where(a => a.Key == "Modules" && !a.Value.IsNull)
            .SelectMany(a => a.Value.Values)
            .Select(v => (v.Value as ITypeSymbol)?.ToDisplayString(Fqn))
            .Where(v => v is not null)
            .Select(v => v!);

        // TODO: diagnostic when the target does not derive from DbContext.
        return new ContextModel(
            NamespaceOf(type), type.Name, type.ToDisplayString(Fqn),
            AccessibilityKeyword(type.DeclaredAccessibility), allow.ToEquatableArray());
    }

    private static EquatableArray<string> ReadReferencedManifests(Compilation compilation, CancellationToken ct)
    {
        var result = new List<string>();
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var attribute in assembly.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() == WellKnown.DbModuleManifestAttribute &&
                    attribute.ConstructorArguments.FirstOrDefault().Value is ITypeSymbol module)
                {
                    result.Add(module.ToDisplayString(Fqn));
                }
            }
        }

        return result.ToEquatableArray();
    }

    // ---- helpers ----

    private static string? NamespaceOf(ISymbol symbol)
        => symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString();

    private static string AccessibilityKeyword(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        _ => "internal",
    };

    private static string Hint(string fullyQualifiedName)
        => fullyQualifiedName.Replace(WellKnown.FullyQualifiedFormatPrefix, string.Empty).Replace('<', '_').Replace('>', '_');
}
