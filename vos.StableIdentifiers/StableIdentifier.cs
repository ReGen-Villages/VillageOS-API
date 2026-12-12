using System.Security.Cryptography;
using System.Text;

namespace vos.StableIdentifiers;

// The standard name-based identifier (RFC 4122 version 5, from a SHA-1 hash), in canonical byte order, so
// a derivation done anywhere agrees with one done here.
public static class StableIdentifier
{
    public static Guid DeriveVersion5(Guid namespaceIdentifier, string name)
    {
        Span<byte> namespaceBytes = stackalloc byte[16];
        namespaceIdentifier.TryWriteBytes(namespaceBytes, bigEndian: true, out _);

        var nameBytes = Encoding.UTF8.GetBytes(name);
        Span<byte> input = stackalloc byte[16 + nameBytes.Length];
        namespaceBytes.CopyTo(input);
        nameBytes.CopyTo(input[16..]);

        Span<byte> hash = stackalloc byte[20];
        SHA1.HashData(input, hash);

        Span<byte> identifier = hash[..16];
        identifier[6] = (byte)((identifier[6] & 0x0F) | 0x50);
        identifier[8] = (byte)((identifier[8] & 0x3F) | 0x80);
        return new Guid(identifier, bigEndian: true);
    }
}
