namespace Things;

[QueryType]
public static partial class ThingQueries
{
    [Lookup]
    public static Thing? GetThingById(int id)
        => ThingRepository.All.FirstOrDefault(t => t.Id == id);

    // Things is the only subgraph that defines ThingFilterInput / ThingSortInput.
    [UsePaging]
    [UseFiltering]
    [UseSorting]
    public static IQueryable<Thing> GetThings()
        => ThingRepository.All.AsQueryable();

    // Gateway-only entry point. It lets the gateway continue a `featureThings { ... }`
    // selection in this subgraph; clients never see it.
    [Lookup, Internal]
    public static FeatureThings? GetFeatureThingsByKey(string key)
        => new(key);
}
