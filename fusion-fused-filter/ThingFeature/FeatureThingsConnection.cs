namespace ThingFeature;

// What `featureThings` returns from this subgraph: only a key. Things adds nodes, edges,
// pageInfo and totalCount to the same type and resolves them from the token.
[EntityKey("token")]
public sealed record FeatureThingsConnection([property: Inaccessible] string Token);
