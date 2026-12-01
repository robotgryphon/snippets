namespace ThingFeature;

// ThingFeature's half of the ThingSet type that Things returns from `thingSet`.
public sealed record ThingSet([property: Inaccessible] string Key);

[ObjectType<ThingSet>]
public static partial class ThingSetNode
{
    // The intersection: of the ids in the set, the ones this subgraph has a record for, in the
    // set's order. It is `featureThings(where: { id: { in: ids } })` with the ids supplied by
    // the gateway: it fills `ids` from ThingSet.ids (owned by Things) and removes the argument
    // from the client-facing schema.
    public static IEnumerable<Thing> GetFeatureThings([Require] int[] ids)
        => ids.Join(FeatureRepository.All, id => id, thing => thing.Id, (_, thing) => thing);
}
