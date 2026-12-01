using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace ThingFeature;

// The feature-side half of the filter: the ids of the things that matched here.
// Neither field is visible to clients. `key` gives the gateway something to look the
// same object up by in Things; `thingIds` is what Things asks for via @require.
[EntityKey("key")]
public sealed record FeatureThings(
    [property: Inaccessible] string Key,
    [property: Inaccessible] int[] ThingIds)
{
    public static FeatureThings From(IEnumerable<int> thingIds)
    {
        var ids = thingIds.Order().ToArray();

        // Derived from the content, so two results only share a key when they hold the same ids.
        var key = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes<int>(ids)));

        return new FeatureThings(key, ids);
    }
}
