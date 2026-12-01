using HotChocolate.Types.Pagination;

namespace Things;

// Things' half of the type ThingFeature returns from `featureThings`: ThingFeature contributes
// only the key (token), Things contributes everything a client can select.
public sealed class FeatureThingsConnection(string token, Connection<Thing> page)
{
    [Inaccessible]
    public string Token => token;

    public IReadOnlyList<FeatureThingsEdge>? Edges
        => [.. page.Edges.Select(e => new FeatureThingsEdge(e.Cursor, e.Node))];

    public IReadOnlyList<Thing>? Nodes
        => [.. page.Edges.Select(e => e.Node)];

    public ConnectionPageInfo PageInfo => page.Info;

    public int TotalCount => page.TotalCount;
}

public sealed record FeatureThingsEdge(string Cursor, Thing Node);
