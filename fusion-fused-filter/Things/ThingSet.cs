using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Things;

// The things a filter matched, as ids in order. Neither field is visible to clients.
// `key` lets the gateway find the same object in another subgraph; `ids` is what that
// subgraph asks for through @require.
[EntityKey("key")]
public sealed record ThingSet(
    [property: Inaccessible] string Key,
    [property: Inaccessible] int[] Ids)
{
    public static ThingSet From(IEnumerable<int> ids)
    {
        var array = ids.ToArray();

        // Derived from the content, so two sets only share a key when they hold the same ids.
        var key = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes<int>(array)));

        return new ThingSet(key, array);
    }
}
