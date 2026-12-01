using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Things;

// What `featureThings` returns from this subgraph: the ids its filter matched, in order.
// Neither field is visible to clients. `key` lets the gateway find the same object in
// ThingFeature; `ids` is what ThingFeature asks for through @require.
[EntityKey("key")]
public sealed record FeatureThings(
    [property: Inaccessible] string Key,
    [property: Inaccessible] int[] Ids)
{
    public static FeatureThings From(IEnumerable<int> ids)
    {
        var array = ids.ToArray();

        // Derived from the content, so two results only share a key when they hold the same ids.
        var key = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes<int>(array)));

        return new FeatureThings(key, array);
    }
}
