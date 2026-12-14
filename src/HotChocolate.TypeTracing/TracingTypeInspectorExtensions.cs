using HotChocolate;
using HotChocolate.Execution.Configuration;
using HotChocolate.TypeTracing;
using HotChocolate.Types.Descriptors;

// ReSharper disable once CheckNamespace
namespace Microsoft.Extensions.DependencyInjection;

public static class TracingTypeInspectorExtensions
{
    /// <summary>
    /// Replaces Hot Chocolate's <see cref="ITypeInspector"/> with a <see cref="TracingTypeInspector"/>
    /// that writes to <paramref name="log"/>.
    /// <para>
    /// Why not <c>.AddConvention&lt;ITypeInspector&gt;(...)</c>? In 16.7.x
    /// <c>RequestExecutorManager.CreateSchemaAsync</c> creates the <c>DescriptorContext</c>,
    /// which resolves the type inspector right away, before it runs the <c>ConfigureSchema</c>
    /// hooks that <c>AddConvention</c> uses. So that convention is registered too late and
    /// silently ignored. Schema-services hooks run earlier, so the convention is added there.
    /// </para>
    /// </summary>
    public static IRequestExecutorBuilder AddTypeTracing(
        this IRequestExecutorBuilder builder,
        TypeTraceLog log)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(log);

        builder.Services.Configure<RequestExecutorSetup>(
            builder.Name,
            setup => setup.OnConfigureSchemaServicesHooks.Add(
                (context, _) => context.SchemaBuilder.AddConvention<ITypeInspector>(
                    // A fresh inspector each build: a convention instance can only be initialized once.
                    _ => new TracingTypeInspector(log))));

        return builder;
    }

    /// <summary>
    /// Same as <see cref="AddTypeTracing(IRequestExecutorBuilder, TypeTraceLog)"/>, but by default
    /// writes every hit to the console as it happens.
    /// </summary>
    public static IRequestExecutorBuilder AddTypeTracing(
        this IRequestExecutorBuilder builder,
        Action<TypeTraceOptions>? configure = null)
    {
        var options = new TypeTraceOptions { OnTrace = e => Console.WriteLine(e) };
        configure?.Invoke(options);
        return builder.AddTypeTracing(new TypeTraceLog(options));
    }
}
