using Gateway;

// compose.sh: writes the schema extension that puts the filter fields of Things on featureThings.
if (args is ["fuse-filter", var thingsSchema, var featureSchema, var extension])
{
    File.WriteAllText(extension, FusedFilter.CreateSchemaExtension(File.ReadAllText(thingsSchema), File.ReadAllText(featureSchema)));
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Things is reached through the default client. ThingFeature has its own ("clientName" in
// ThingFeature/schema-settings.json), and that is where the fused filter is resolved.
builder.Services.AddHttpClient("fusion");
builder.Services.AddTransient<FusedFilterHandler>();
builder.Services.AddHttpClient("thing-feature").AddHttpMessageHandler<FusedFilterHandler>();

builder
    .AddGraphQLGateway()
    .AddFileSystemConfiguration("./gateway.far")
    // Send the header `Fusion-Operation-Plan: 1` to get the plan back in `extensions`.
    .ModifyRequestOptions(o => o.AllowOperationPlanRequests = true);

var app = builder.Build();

app.MapGraphQL();

app.Run();
