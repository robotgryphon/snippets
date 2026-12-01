var builder = WebApplication.CreateBuilder(args);

builder
    .AddGraphQL("ThingFeature")
    .AddTypes()
    .AddFiltering()
    .AddSorting();

var app = builder.Build();

app.MapGraphQL();

app.RunWithGraphQLCommands(args);
