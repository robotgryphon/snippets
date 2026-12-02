using Xunit;

namespace ModularContext.Generators.Tests;

public sealed class DbModuleGeneratorTests
{
    private const string Module = """
        using ModularContext;
        namespace Demo;

        [DbModule("Demo", Schema = "demo")]
        public sealed partial class DemoModule;

        [ModuleEntity<DemoModule>]
        public sealed class Widget { public int Id { get; set; } }
        """;

    [Fact]
    public void Module_implements_IDbModule_and_emits_manifest()
    {
        var run = GeneratorHarness.Run(Module);

        Assert.Empty(run.CompileErrors);
        var source = run.Source("Demo.DemoModule.DbModule.g.cs");
        Assert.Contains("[assembly: global::ModularContext.DbModuleManifestAttribute(typeof(global::Demo.DemoModule))]", source);
        Assert.Contains("typeof(global::Demo.Widget)", source);
    }

    [Fact]
    public void UseDbModules_context_gets_single_extension()
    {
        const string context = """
            using Microsoft.EntityFrameworkCore;
            using ModularContext;
            namespace Demo;

            [UseDbModules]
            public sealed class AppContext(DbContextOptions<AppContext> options) : DbContext(options);

            public static class Usage
            {
                public static DbContextOptionsBuilder<AppContext> Configure(DbContextOptionsBuilder<AppContext> b)
                    => b.UseAppContextModules();
            }
            """;

        var run = GeneratorHarness.Run(Module, context);

        Assert.Empty(run.CompileErrors);
        Assert.Contains("global::Demo.DemoModule.Instance", run.Source("Demo.AppContext.DbModules.g.cs"));
    }

    [Fact]
    public void Non_partial_module_reports_MCX0001()
    {
        var run = GeneratorHarness.Run("""
            using ModularContext;
            [DbModule("Broken")]
            public sealed class BrokenModule;
            """);

        Assert.Contains(run.GeneratorDiagnostics, d => d.Id == "MCX0001");
    }

    // TODO: referenced-assembly manifest discovery (two-compilation test).
    // TODO: conventions with/without ProviderConventionSetBuilderDependencies ctor.
    // TODO: interceptor registration; incremental caching (tracking names).
}
