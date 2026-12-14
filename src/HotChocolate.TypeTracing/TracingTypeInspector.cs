using System.Diagnostics;
using System.Reflection;
using System.Text;
using HotChocolate.Internal;
using HotChocolate.Types;
using HotChocolate.Types.Descriptors;

namespace HotChocolate.TypeTracing;

/// <summary>
/// A <see cref="DefaultTypeInspector"/> that behaves exactly like the default one, but records
/// every time a CLR type matching <see cref="TypeTraceOptions.Filter"/> (by default: any
/// non-framework CLR <c>interface</c>) is turned into a GraphQL type reference, together with
/// the member / parameter that caused it and the call stack that asked for it.
/// <para>
/// Use it to answer "where does this interface come from?" when Hot Chocolate fails with
/// <c>Interface `Foo` has no fields declared.</c>
/// </para>
/// <para>
/// In 16.x only some <see cref="DefaultTypeInspector"/> members are virtual. <c>GetReturnTypeRef</c>
/// is overridden; <c>GetArgumentTypeRef</c> and <c>GetTypeRef</c> are intercepted by re-implementing
/// <see cref="ITypeInspector"/> (Hot Chocolate calls them through the interface, so the
/// <c>new</c> methods below are the ones that run).
/// </para>
/// <para>
/// A convention instance can only be initialized once, so create a new inspector per schema
/// build and share one <see cref="TypeTraceLog"/> between them. Register it with
/// <c>AddTypeTracing(...)</c>; <c>AddConvention&lt;ITypeInspector&gt;</c> does not work in 16.7.x
/// (see README).
/// </para>
/// </summary>
public class TracingTypeInspector : DefaultTypeInspector, ITypeInspector
{
    private readonly TypeTraceLog _log;

    public TracingTypeInspector(TypeTraceLog log, bool ignoreRequiredAttribute = false)
        : base(ignoreRequiredAttribute)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public TypeTraceLog Log => _log;

    // Members (properties / methods) -> field types.
    public override TypeReference GetReturnTypeRef(
        MemberInfo member,
        TypeContext context = TypeContext.None,
        string? scope = null,
        bool ignoreAttributes = false)
    {
        var result = base.GetReturnTypeRef(member, context, scope, ignoreAttributes);
        Inspect(result, TraceOrigin.MemberReturnType, context, member, parameter: null);
        return result;
    }

    // Resolver / method parameters -> argument types.
    public new TypeReference GetArgumentTypeRef(
        ParameterInfo parameter,
        string? scope = null,
        bool ignoreAttributes = false)
    {
        var result = base.GetArgumentTypeRef(parameter, scope, ignoreAttributes);
        Inspect(result, TraceOrigin.ArgumentType, TypeContext.Input, parameter.Member, parameter);
        return result;
    }

    // Raw CLR types -> type references: AddType(typeof(X)), Implements<T>(), interfaces
    // inferred from a runtime type, union members, generic schema types, ...
    public new ExtendedTypeReference GetTypeRef(
        Type type,
        TypeContext context = TypeContext.None,
        string? scope = null)
    {
        var result = base.GetTypeRef(type, context, scope);
        Inspect(result, TraceOrigin.TypeRef, context, member: null, parameter: null);
        return result;
    }

    private void Inspect(
        TypeReference reference,
        TraceOrigin origin,
        TypeContext context,
        MemberInfo? member,
        ParameterInfo? parameter)
    {
        var options = _log.Options;

        try
        {
            // Syntax / factory references (e.g. [GraphQLType("...")]) have no CLR type to trace.
            if (reference is not ExtendedTypeReference extended)
            {
                return;
            }

            var match = FindMatch(extended.Type, options.Filter);
            if (match is null)
            {
                return;
            }

            var entry = new TypeTraceEntry(
                match,
                extended.Type.ToString() ?? match.Name,
                origin,
                context,
                extended.Scope,
                member,
                parameter,
                options.CaptureStackTrace ? CaptureStack(options) : null);

            _log.Add(entry);
        }
        catch (Exception ex)
        {
            // Never let diagnostics break schema construction.
            _log.Add(TypeTraceEntry.Failure(ex));
        }
    }

    /// <summary>
    /// Walks the extended type (lists, nullables, Task&lt;T&gt;, and schema type generics like
    /// <c>InterfaceType&lt;T&gt;</c> / <c>ObjectType&lt;T&gt;</c>) and returns the first CLR type
    /// the filter accepts.
    /// </summary>
    private static Type? FindMatch(IExtendedType type, Func<Type, bool> filter)
    {
        var visited = new HashSet<IExtendedType>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<IExtendedType>();
        stack.Push(type);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!visited.Add(current))
            {
                continue;
            }

            if (filter(current.Type))
            {
                return current.Type;
            }

            if (current.ElementType is { } element)
            {
                stack.Push(element);
            }

            foreach (var argument in current.TypeArguments)
            {
                stack.Push(argument);
            }
        }

        return null;
    }

    private static string CaptureStack(TypeTraceOptions options)
    {
        var frames = new StackTrace(skipFrames: 3, fNeedFileInfo: true).GetFrames();
        var sb = new StringBuilder();
        var written = 0;

        foreach (var frame in frames)
        {
            var method = frame.GetMethod();
            var declaring = method?.DeclaringType;
            if (method is null || declaring == typeof(TracingTypeInspector))
            {
                continue;
            }

            var ns = declaring?.Namespace ?? string.Empty;
            if (options.HideFrameworkFrames &&
                (ns.StartsWith("System", StringComparison.Ordinal) ||
                 ns.StartsWith("Microsoft", StringComparison.Ordinal)))
            {
                continue;
            }

            sb.Append("      at ")
              .Append(declaring is null ? "?" : TypeTraceEntry.PrettyTypeName(declaring))
              .Append('.')
              .Append(method.Name);

            if (frame.GetFileName() is { } file)
            {
                sb.Append(" in ").Append(file).Append(':').Append(frame.GetFileLineNumber());
            }

            sb.AppendLine();

            if (++written >= options.MaxStackFrames)
            {
                sb.AppendLine("      ...");
                break;
            }
        }

        return sb.ToString();
    }
}
