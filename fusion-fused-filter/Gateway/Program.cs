var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddHttpClient("fusion");

builder
    .AddGraphQLGateway()
    .AddFileSystemConfiguration("./gateway.far")
    // Send the header `Fusion-Operation-Plan: 1` to get the plan back in `extensions`.
    .ModifyRequestOptions(o => o.AllowOperationPlanRequests = true);

var app = builder.Build();

app.MapGraphQL();

app.Run();
