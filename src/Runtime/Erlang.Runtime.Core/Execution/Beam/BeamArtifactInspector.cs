using System.Security.Cryptography;

namespace Erlang;

public static class BeamArtifactInspector
{
    public static BeamArtifactInfo Inspect(ReadOnlyMemory<byte> bytes)
    {
        byte[] owned = bytes.ToArray();
        BeamLinkedCode linked = BeamLinkedCodeReader.ReadUnbound(owned);

        return new(
            linked.Structure.Atoms[1]!,
            linked.OnLoadEntryLabel is not null,
            Convert.ToHexString(SHA256.HashData(owned))
        );
    }
}
