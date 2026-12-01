namespace Things;

// The set of things ThingFeature selected. Things only knows its key; the ids arrive
// through the [Require] argument below.
public sealed record FeatureThings([property: Inaccessible] string Key);

[ObjectType<FeatureThings>]
public static partial class FeatureThingsNode
{
    // Same ThingFilterInput / ThingSortInput / paging as Query.things, restricted to the
    // ids ThingFeature matched. The gateway fills `thingIds` from FeatureThings.thingIds
    // (owned by ThingFeature) and removes the argument from the client-facing schema.
    [UsePaging]
    [UseFiltering]
    [UseSorting]
    public static IQueryable<Thing> GetThings([Require] int[] thingIds)
        => ThingRepository.All.AsQueryable().Where(t => thingIds.Contains(t.Id));
}
