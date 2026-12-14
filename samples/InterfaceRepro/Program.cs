using HotChocolate.Execution;
using HotChocolate.TypeTracing;
using Microsoft.Extensions.DependencyInjection;

// 1. Create a log you can read after the build fails.
var log = new TypeTraceLog(new TypeTraceOptions
{
    // Optional: narrow to the interface named in the error.
    // Filter = t => t.Name == "IMarker",
    // Optional: live output while the schema builds.
    // OnTrace = e => Console.WriteLine(e),
});

var services = new ServiceCollection();
services
    .AddGraphQL()
    .AddTypeTracing(log)            // 2. swap in the tracing type inspector
    .AddQueryType<Query>();

try
{
    // 3. Force the schema build. In ASP.NET Core:
    //    await app.Services.GetRequestExecutorAsync();  (before app.Run())
    await services.BuildServiceProvider().GetRequestExecutorAsync();
    Console.WriteLine("Schema built fine.");
}
catch (Exception ex)
{
    // 4. Map each schema error back to the member / call stack that introduced the type.
    Console.WriteLine(log.Explain(ex));
}

// ---------------------------------------------------------------------------------------------

public interface IMarker;                     // no members -> "Interface `IMarker` has no fields declared."

public sealed class Widget : IMarker
{
    public string Name => "w";
}

public sealed class Query
{
    public Widget GetWidget() => new();

    public Holder GetHolder() => new();
}

public sealed class Holder
{
    // The hidden culprit: returning a CLR interface makes HC infer a GraphQL interface type.
    public IEnumerable<IMarker> Things => [];
}
