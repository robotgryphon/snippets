var builder = WebApplication.CreateBuilder(args);

builder
    .AddGraphQL("Things")
    .AddTypes()
    .AddFiltering()
    .AddSorting();

var app = builder.Build();

app.MapGraphQL();

app.RunWithGraphQLCommands(args);
