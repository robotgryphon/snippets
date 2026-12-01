using System.Buffers;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using HotChocolate.Execution;
using HotChocolate.Language;
using HotChocolate.Transport.Formatters;
using static Gateway.FusedFilter;

namespace Gateway;

/// <summary>
/// Sits on the HTTP client the gateway uses for ThingFeature. When a request for
/// `featureThings` filters on something ThingFeature does not have, the gateway first runs
/// `things(where: ...) { id }` with that filter and ThingFeature is sent
/// `where: { id: { in: [...] } }` instead. What ThingFeature returns is the intersection.
/// </summary>
public sealed class FusedFilterHandler(IRequestExecutorProvider executors) : DelegatingHandler
{
    private const string ThingsQuery = $"query($where: {ThingsFilter}) {{ {ThingsField}(where: $where) {{ {Key} }} }}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is { Headers.ContentType.MediaType: "application/json" } content)
        {
            var body = await content.ReadAsStringAsync(cancellationToken);

            // Everything else the gateway asks ThingFeature (the thingById lookups) is left alone.
            if (body.Contains(FeatureField) && JsonNode.Parse(body) is JsonObject operation)
            {
                try
                {
                    if (await FuseAsync(operation, cancellationToken))
                    {
                        request.Content = new StringContent(operation.ToJsonString(), Encoding.UTF8, "application/json");
                    }
                }
                catch (ThingsFailedException failure)
                {
                    // Things could not evaluate the filter: featureThings fails with its errors.
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        RequestMessage = request,
                        Content = new StringContent(failure.Response.ToJsonString(), Encoding.UTF8, "application/graphql-response+json")
                    };
                }
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private async Task<bool> FuseAsync(JsonObject request, CancellationToken cancellationToken)
    {
        if (request["query"] is not JsonValue query || request["variables"] is JsonArray)
        {
            return false;
        }

        var document = Utf8GraphQLParser.Parse(query.GetValue<string>());

        if (document.Definitions.OfType<OperationDefinitionNode>().FirstOrDefault() is not { Operation: OperationType.Query } operation)
        {
            return false;
        }

        var variables = request["variables"] as JsonObject ?? [];
        var values = VariableValues(operation, variables);
        var selections = operation.SelectionSet.Selections.ToArray();
        var added = new List<VariableDefinitionNode>();

        for (var i = 0; i < selections.Length; i++)
        {
            if (selections[i] is not FieldNode { Name.Value: FeatureField } field
                || field.Arguments.FirstOrDefault(a => a.Name.Value == "where") is not { } where
                || ToJson(where.Value, values) is not { } filter)
            {
                continue;
            }

            // A filter on the key alone is ThingFeature's own. Any other is evaluated by Things,
            // and ThingFeature is asked for the things with those ids.
            if (!IsOwn(filter))
            {
                var ids = await ThingIdsAsync(filter, field.Alias?.Value ?? FeatureField, cancellationToken);
                filter = new JsonObject { [Key] = new JsonObject { ["in"] = ids } };
            }

            // It travels as a variable, so the operation text does not change with the ids.
            var name = $"__fused_{i}";
            variables[name] = filter;
            added.Add(new VariableDefinitionNode(null, new VariableNode(name), null, new NamedTypeNode(FeatureFilter), null, []));
            selections[i] = field.WithArguments([.. field.Arguments.Select(a => a == where ? a.WithValue(new VariableNode(name)) : a)]);
        }

        if (added.Count == 0)
        {
            return false;
        }

        // Variables only the replaced filters used have to go: declared but unused is invalid.
        var fused = operation.WithSelectionSet(operation.SelectionSet.WithSelections(selections));
        var used = document.Definitions.Select(d => d == operation ? fused : d).SelectMany(VariablesIn).ToHashSet();

        foreach (var unused in operation.VariableDefinitions.Select(d => d.Variable.Name.Value).Where(n => !used.Contains(n)))
        {
            variables.Remove(unused);
        }

        fused = fused.WithVariableDefinitions(
            [.. operation.VariableDefinitions.Where(d => used.Contains(d.Variable.Name.Value)), .. added]);

        request["query"] = document.WithDefinitions([.. document.Definitions.Select(d => d == operation ? fused : d)]).ToString(indented: false);

        if (variables.Parent is null)
        {
            request["variables"] = variables;
        }

        return true;
    }

    // Asks the gateway itself, so the filter runs exactly like a client's `things` query.
    private async Task<JsonArray> ThingIdsAsync(JsonNode filter, string responseName, CancellationToken cancellationToken)
    {
        var executor = await executors.GetExecutorAsync(cancellationToken: cancellationToken);

        using var request = OperationRequestBuilder.New()
            .SetDocument(ThingsQuery)
            .SetVariableValues(new JsonObject { ["where"] = filter }.ToJsonString())
            .Build();

        await using var result = await executor.ExecuteAsync(request, cancellationToken);

        var buffer = new ArrayBufferWriter<byte>();
        JsonResultFormatter.Default.Format(result.ExpectOperationResult(), buffer);
        var response = JsonNode.Parse(buffer.WrittenSpan)!;

        if (response["errors"] is JsonArray { Count: > 0 } errors)
        {
            // They are about `things` in another document; here they belong to featureThings.
            foreach (var error in errors.OfType<JsonObject>())
            {
                error["path"] = new JsonArray(responseName);
                error.Remove("locations");
            }

            throw new ThingsFailedException(new JsonObject { ["errors"] = errors.DeepClone(), ["data"] = null });
        }

        return [.. response["data"]![ThingsField]!.AsArray().Select(thing => thing![Key]!.DeepClone())];
    }

    // True when ThingFeature can evaluate the filter itself: it is about the key only.
    private static bool IsOwn(JsonNode filter)
        => filter is JsonObject fields && fields.All(field => field.Key is "and" or "or"
            ? field.Value is JsonArray items && items.All(item => item is not null && IsOwn(item))
            : field.Key == Key);

    // What each variable of the operation holds: the value sent, else its default.
    private static Dictionary<string, JsonNode?> VariableValues(OperationDefinitionNode operation, JsonObject variables)
    {
        var values = new Dictionary<string, JsonNode?>();

        foreach (var definition in operation.VariableDefinitions)
        {
            var name = definition.Variable.Name.Value;

            if (variables.TryGetPropertyValue(name, out var value))
            {
                values[name] = value;
            }
            else if (definition.DefaultValue is { } defaultValue)
            {
                values[name] = ToJson(defaultValue, values);
            }
        }

        return values;
    }

    // A filter literal as the JSON a variable would carry, with its own variables filled in.
    private static JsonNode? ToJson(IValueNode value, Dictionary<string, JsonNode?> variables) => value switch
    {
        VariableNode variable => variables.GetValueOrDefault(variable.Name.Value)?.DeepClone(),
        ObjectValueNode fields => new JsonObject(fields.Fields
            // An input field that is given a variable without a value counts as not given.
            .Where(f => f.Value is not VariableNode v || variables.ContainsKey(v.Name.Value))
            .Select(f => KeyValuePair.Create(f.Name.Value, ToJson(f.Value, variables)))),
        ListValueNode list => new JsonArray([.. list.Items.Select(item => ToJson(item, variables))]),
        StringValueNode text => JsonValue.Create(text.Value),
        EnumValueNode name => JsonValue.Create(name.Value),
        NullValueNode => null,
        _ => JsonNode.Parse(value.ToString())   // Int, Float and Boolean are written as in JSON
    };

    private static IEnumerable<string> VariablesIn(ISyntaxNode node) => node switch
    {
        VariableDefinitionNode => [],   // a declaration, not a use
        VariableNode variable => [variable.Name.Value],
        _ => node.GetNodes().SelectMany(VariablesIn)
    };

    private sealed class ThingsFailedException(JsonObject response) : Exception
    {
        public JsonObject Response => response;
    }
}
