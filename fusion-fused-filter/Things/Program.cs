var builder = WebApplication.CreateBuilder(args);

builder
    .AddGraphQL("Things")
    .AddTypes()
    .AddFiltering();

var app = builder.Build();

app.MapGraphQL();

app.RunWithGraphQLCommands(args);
