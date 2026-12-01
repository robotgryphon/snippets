using HotChocolate.Data.Filters;

namespace ThingFeature;

[QueryType]
public static partial class ThingQueries
{
    [Lookup, Internal]
    public static Thing? GetThingById(int id)
        => FeatureRepository.All.FirstOrDefault(t => t.Id == id);

    // The feature filter is evaluated here, next to the feature data. The result is not a
    // list of things but the set of matching ids; Things turns it into things (and applies
    // its own filter, sorting and paging) through FeatureThings.things.
    [UseFiltering<FeatureThingFilterType>]
    public static FeatureThings GetFeatureThings(IFilterContext filter)
    {
        var query = FeatureRepository.All.AsQueryable();

        if (filter.AsPredicate<Thing>() is { } predicate)
        {
            query = query.Where(predicate);
        }

        return FeatureThings.From(query.Select(t => t.Id));
    }
}

public sealed class FeatureThingFilterType : FilterInputType<Thing>
{
    protected override void Configure(IFilterInputTypeDescriptor<Thing> descriptor)
    {
        // Must not be the default "ThingFilterInput": Things owns that name. Fusion merges
        // same-named input types by intersection, so two different ThingFilterInput types
        // would silently lose every field they do not both define.
        descriptor.Name("FeatureThingFilterInput");
        descriptor.BindFieldsExplicitly();
        descriptor.Field(t => t.FeatureLevel).Name("level");
        descriptor.Field(t => t.FeatureEnabled).Name("enabled");
    }
}
