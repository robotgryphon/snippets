var builder = WebApplication.CreateBuilder(args);

builder
    .AddGraphQL("ThingFeature")
    .AddTypes();

var app = builder.Build();

app.MapGraphQL();

app.RunWithGraphQLCommands(args);
