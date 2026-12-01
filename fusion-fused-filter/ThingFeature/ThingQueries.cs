namespace ThingFeature;

[QueryType]
public static partial class ThingQueries
{
    // Adds this subgraph's fields to a thing another subgraph returned.
    [Lookup, Internal]
    public static Thing? GetThingById(int id)
        => FeatureRepository.All.FirstOrDefault(t => t.Id == id);

    // Gateway-only entry point for the object Things returns from `featureThings`.
    [Lookup, Internal]
    public static FeatureThings? GetFeatureThingsByKey(string key)
        => new(key);
}
