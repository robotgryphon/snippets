using HotChocolate.Data.Filters;

namespace ThingFeature;

[QueryType]
public static partial class ThingQueries
{
    // The things this subgraph has a record for. It knows them by id only, so that is all
    // the filter offers; every other Thing field is added by the gateway from Things.
    [UseFiltering<FeatureThingFilterType>]
    public static IQueryable<Thing> GetFeatureThings()
        => FeatureRepository.All.AsQueryable();

    // Adds this subgraph's fields to a thing another subgraph returned.
    [Lookup, Internal]
    public static Thing? GetThingById(int id)
        => FeatureRepository.All.FirstOrDefault(t => t.Id == id);

    // Gateway-only entry point for a ThingSet that Things returned.
    [Lookup, Internal]
    public static ThingSet? GetThingSetByKey(string key)
        => new(key);
}

public sealed class FeatureThingFilterType : FilterInputType<Thing>
{
    protected override void Configure(IFilterInputTypeDescriptor<Thing> descriptor)
    {
        // Must not keep the default name "ThingFilterInput": Things defines that type. Fusion
        // merges same-named input types by intersection, so `name` would silently disappear
        // from the filter of `things` at the gateway.
        descriptor.Name("FeatureThingFilterInput");
        descriptor.BindFieldsExplicitly();
        descriptor.Field(t => t.Id);
    }
}
