using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using HotChocolate.Types;

namespace HotChocolate.TypeTracing;

/// <summary>
/// Collects the entries recorded by <see cref="TracingTypeInspector"/>. One log can be shared by
/// any number of inspectors (Hot Chocolate creates a new one each time it rebuilds the schema).
/// </summary>
public sealed class TypeTraceLog
{
    private readonly ConcurrentQueue<TypeTraceEntry> _entries = new();
    private readonly ConcurrentDictionary<string, byte> _seen = new();

    public TypeTraceLog(TypeTraceOptions? options = null)
    {
        Options = options ?? new TypeTraceOptions();
    }

    public TypeTraceOptions Options { get; }

    /// <summary>All recorded entries, in the order they were recorded.</summary>
    public IReadOnlyList<TypeTraceEntry> Entries => _entries.ToArray();

    /// <summary>Entries whose CLR type maps to the given GraphQL or CLR type name.</summary>
    public IReadOnlyList<TypeTraceEntry> EntriesFor(string typeName)
        => _entries.Where(e => e.Matches(typeName)).ToArray();

    public void Clear()
    {
        _entries.Clear();
        _seen.Clear();
    }

    internal void Add(TypeTraceEntry entry)
    {
        if (Options.Deduplicate && entry.Origin != TraceOrigin.TracerFailure && !_seen.TryAdd(entry.Key, 0))
        {
            return;
        }

        _entries.Enqueue(entry);
        Options.OnTrace?.Invoke(entry);
    }

    /// <summary>
    /// Prints each schema error with the trace entries for the GraphQL type it names. Pass any
    /// exception; inner and aggregate exceptions are searched for a <see cref="SchemaException"/>.
    /// </summary>
    public string Explain(Exception exception)
    {
        var sb = new StringBuilder();
        var schemaException = FindSchemaException(exception);

        if (schemaException is null)
        {
            sb.AppendLine("No SchemaException found; dumping all trace entries.").AppendLine();
            foreach (var entry in Entries)
            {
                sb.AppendLine(entry.ToString());
            }

            return sb.ToString();
        }

        foreach (var error in schemaException.Errors)
        {
            sb.Append("SCHEMA ERROR: ").AppendLine(error.Message);

            var tso = error.TypeSystemObject;
            var typeName = tso?.Name;
            if (string.IsNullOrEmpty(typeName))
            {
                sb.AppendLine("  (error is not attached to a named type)").AppendLine();
                continue;
            }

            sb.Append("  graphql type : ").AppendLine(typeName);
            sb.Append("  schema type  : ").AppendLine(TypeTraceEntry.PrettyTypeName(tso!.GetType()));

            // InterfaceType<IFoo> / ObjectType<IFoo>: match on the runtime type too, in case a
            // naming convention or [GraphQLName] changed the GraphQL name.
            var runtimeType = GetRuntimeType(tso);
            var hits = _entries
                .Where(e => e.Matches(typeName) || (runtimeType is not null && e.ClrType == runtimeType))
                .ToArray();

            if (hits.Length == 0)
            {
                sb.AppendLine("  No type-inspector hits for this type. It was probably registered")
                  .AppendLine("  explicitly (AddType / AddInterfaceType / SDL / a source-generated")
                  .AppendLine("  module) - or the filter excluded it. Search your startup code for it.");
            }
            else
            {
                sb.Append("  introduced by ").Append(hits.Length).AppendLine(" location(s):").AppendLine();
            }

            foreach (var hit in hits)
            {
                sb.AppendLine(hit.ToString());
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static Type? GetRuntimeType(object typeSystemObject)
    {
        for (var t = typeSystemObject.GetType(); t is not null; t = t.BaseType)
        {
            if (t.IsGenericType && t.GetGenericArguments() is [var arg] &&
                (t.Name.StartsWith("InterfaceType`", StringComparison.Ordinal) ||
                 t.Name.StartsWith("ObjectType`", StringComparison.Ordinal) ||
                 t.Name.StartsWith("InputObjectType`", StringComparison.Ordinal)))
            {
                return arg;
            }
        }

        return null;
    }

    private static SchemaException? FindSchemaException(Exception? ex)
    {
        while (ex is not null)
        {
            switch (ex)
            {
                case SchemaException se:
                    return se;
                case AggregateException ae:
                    return ae.InnerExceptions.Select(FindSchemaException).FirstOrDefault(e => e is not null);
            }

            ex = ex.InnerException;
        }

        return null;
    }
}

/// <summary>Options for <see cref="TypeTraceLog"/> / <see cref="TracingTypeInspector"/>.</summary>
public sealed class TypeTraceOptions
{
    /// <summary>
    /// Decides which CLR types are traced. Default: interfaces outside System.*, Microsoft.*,
    /// HotChocolate.* and GreenDonut.*.
    /// </summary>
    public Func<Type, bool> Filter { get; set; } = IsUserInterface;

    /// <summary>Called for every recorded entry as it happens, e.g. <c>e => Console.WriteLine(e)</c>.</summary>
    public Action<TypeTraceEntry>? OnTrace { get; set; }

    /// <summary>Capture the call stack for each entry. Default: <c>true</c>.</summary>
    public bool CaptureStackTrace { get; set; } = true;

    /// <summary>Drop System.* / Microsoft.* frames from captured stacks. Default: <c>true</c>.</summary>
    public bool HideFrameworkFrames { get; set; } = true;

    /// <summary>Maximum frames kept per stack. Default: 25.</summary>
    public int MaxStackFrames { get; set; } = 25;

    /// <summary>Record only the first hit per (origin, context, type, member). Default: <c>true</c>.</summary>
    public bool Deduplicate { get; set; } = true;

    /// <summary>Only trace interfaces whose CLR name matches one of <paramref name="names"/> (IFoo, Foo or the full name).</summary>
    public TypeTraceOptions OnlyInterfaces(params string[] names)
    {
        Filter = t => IsUserInterface(t) && names.Any(n => TypeTraceEntry.NameMatches(t, n));
        return this;
    }

    public static bool IsUserInterface(Type type)
    {
        if (!type.IsInterface)
        {
            return false;
        }

        var ns = type.Namespace ?? string.Empty;
        return !(ns.StartsWith("System", StringComparison.Ordinal) ||
                 ns.StartsWith("Microsoft", StringComparison.Ordinal) ||
                 ns.StartsWith("HotChocolate", StringComparison.Ordinal) ||
                 ns.StartsWith("GreenDonut", StringComparison.Ordinal));
    }
}

/// <summary>What the type inspector was asked to produce a type reference for.</summary>
public enum TraceOrigin
{
    /// <summary>The return type of a property / method that became a field.</summary>
    MemberReturnType,

    /// <summary>The type of a resolver parameter that became a field argument.</summary>
    ArgumentType,

    /// <summary>A raw CLR type: AddType, Implements&lt;T&gt;, inferred interfaces, generic schema types, ...</summary>
    TypeRef,

    /// <summary>The tracer itself failed; see <see cref="TypeTraceEntry.Error"/>.</summary>
    TracerFailure
}

/// <summary>One recorded hit.</summary>
public sealed record TypeTraceEntry(
    Type? ClrType,
    string ExtendedType,
    TraceOrigin Origin,
    TypeContext Context,
    string? Scope,
    MemberInfo? Member,
    ParameterInfo? Parameter,
    string? StackTrace,
    Exception? Error = null)
{
    internal static TypeTraceEntry Failure(Exception ex)
        => new(null, string.Empty, TraceOrigin.TracerFailure, TypeContext.None, null, null, null, null, ex);

    internal string Key
        => $"{Origin}|{Context}|{ClrType?.FullName}|{Member?.DeclaringType?.FullName}.{Member?.Name}({Parameter?.Name})";

    /// <summary>True if the CLR type matches <paramref name="typeName"/>: CLR name, full name, or name without the leading 'I'.</summary>
    public bool Matches(string typeName) => ClrType is not null && NameMatches(ClrType, typeName);

    internal static bool NameMatches(Type type, string name)
    {
        var simple = type.IsGenericType ? type.Name[..type.Name.IndexOf('`')] : type.Name;
        return string.Equals(simple, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(type.FullName, name, StringComparison.OrdinalIgnoreCase)
            || (type.IsInterface && simple.Length > 1 && simple[0] == 'I' && char.IsUpper(simple[1])
                && string.Equals(simple[1..], name, StringComparison.OrdinalIgnoreCase));
    }

    public override string ToString()
    {
        if (Origin == TraceOrigin.TracerFailure)
        {
            return $"[TypeTrace] tracer failure: {Error}";
        }

        var sb = new StringBuilder();
        sb.Append("[TypeTrace] ").Append(PrettyTypeName(ClrType!))
          .Append("  (").Append(Origin).Append(", context: ").Append(Context);
        if (Scope is not null)
        {
            sb.Append(", scope: ").Append(Scope);
        }

        sb.AppendLine(")");
        sb.Append("    clr type : ").AppendLine(ExtendedType);

        if (Member is not null)
        {
            sb.Append("    source   : ")
              .Append(Member.DeclaringType is null ? "?" : PrettyTypeName(Member.DeclaringType))
              .Append('.').Append(Member.Name)
              .Append(" [").Append(Member.MemberType).Append(']');
            if (Parameter is not null)
            {
                sb.Append(" parameter '").Append(Parameter.Name).Append('\'');
            }

            sb.AppendLine();
        }

        if (!string.IsNullOrEmpty(StackTrace))
        {
            sb.AppendLine("    requested by:").Append(StackTrace);
        }

        return sb.ToString();
    }

    internal static string PrettyTypeName(Type type)
    {
        if (!type.IsGenericType)
        {
            return type.FullName ?? type.Name;
        }

        var name = type.FullName ?? type.Name;
        var tick = name.IndexOf('`');
        if (tick >= 0)
        {
            name = name[..tick];
        }

        return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(PrettyTypeName))}>";
    }
}
