using System.Buffers.Text;
using System.IO.Compression;
using System.Text;
using HotChocolate.Language;

namespace Things.Contracts;

// Arguments for Things' `things` field (where, order, first, after, last, before), packed into
// one opaque string so the gateway can carry them from another subgraph to Things as an entity key.
// Unpacked, a token is a GraphQL object literal, for example:
//   { where: { name: { startsWith: "A" }, and: [{ id: { in: [1, 3, 5] } }] }, first: 5 }
public static class ThingsArguments
{
    public static string Pack(ObjectValueNode arguments)
    {
        using var buffer = new MemoryStream();

        using (var brotli = new BrotliStream(buffer, CompressionLevel.Fastest))
        {
            brotli.Write(Encoding.UTF8.GetBytes(arguments.ToString(indented: false)));
        }

        return Base64Url.EncodeToString(buffer.ToArray());
    }

    public static ObjectValueNode Unpack(string token)
    {
        using var brotli = new BrotliStream(
            new MemoryStream(Base64Url.DecodeFromChars(token)),
            CompressionMode.Decompress);
        using var text = new MemoryStream();
        brotli.CopyTo(text);

        return Utf8GraphQLParser.Syntax.ParseObjectLiteral(text.ToArray());
    }
}
