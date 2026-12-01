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

    // The same filter as `things`, but the matching ids are handed to ThingFeature instead of
    // being returned as things. ThingFeature resolves FeatureThings.nodes from those ids.
    [UseFiltering<FilterInputType<Thing>>]
    public static FeatureThings GetFeatureThings(IFilterContext filter)
    {
        var things = GetThings();

        if (filter.AsPredicate<Thing>() is { } where)
        {
            things = things.Where(where);
        }

        return FeatureThings.From(things.Select(t => t.Id));
    }
}
