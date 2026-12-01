using HotChocolate.Data.Filters;

namespace Things;

[QueryType]
public static partial class ThingQueries
{
    [Lookup]
    public static Thing? GetThingById(int id)
        => ThingRepository.All.FirstOrDefault(t => t.Id == id);

    [UseFiltering]
    public static IQueryable<Thing> GetThings()
        => ThingRepository.All.AsQueryable();

    // The same filter as `things`, returned as a set of ids rather than a list of things, so
    // that another subgraph can continue from it (ThingFeature adds ThingSet.featureThings).
    [UseFiltering<FilterInputType<Thing>>]
    public static ThingSet GetThingSet(IFilterContext filter)
    {
        var things = GetThings();

        if (filter.AsPredicate<Thing>() is { } where)
        {
            things = things.Where(where);
        }

        return ThingSet.From(things.Select(t => t.Id));
    }
}
