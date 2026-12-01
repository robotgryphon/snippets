namespace ThingFeature;

// ThingFeature's half of the type Things returns from `featureThings`.
public sealed record FeatureThings([property: Inaccessible] string Key);

[ObjectType<FeatureThings>]
public static partial class FeatureThingsNode
{
    // The intersection: of the ids Things matched, the ones this subgraph has a record for,
    // in the order Things produced them. The gateway fills `ids` from FeatureThings.ids
    // (owned by Things) and removes the argument from the client-facing schema.
    public static IEnumerable<Thing> GetNodes([Require] int[] ids)
        => ids.Join(FeatureRepository.All, id => id, thing => thing.Id, (_, thing) => thing);
}
