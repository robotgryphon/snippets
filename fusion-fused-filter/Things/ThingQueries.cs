namespace Things;

[QueryType]
public static partial class ThingQueries
{
    [UseFiltering]
    public static IQueryable<Thing> GetThings()
        => ThingRepository.All.AsQueryable();

    // Adds this subgraph's fields to a thing another subgraph returned.
    [Lookup, Internal]
    public static Thing? GetThingById(int id)
        => ThingRepository.All.FirstOrDefault(t => t.Id == id);
}
