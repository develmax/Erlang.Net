using System.Numerics;

namespace Erlang;

internal sealed partial class HamtBitmapTerm
{
    internal IOwnedTermSequence? OwnedStorage517 => Children as IOwnedTermSequence;

    internal HamtBitmapTerm(
        object domain,
        object ownership,
        ushort bitmap,
        IOwnedTermSequence children
    )
    {
        if (children.Count == 0 || children.Count != BitOperations.PopCount((uint)bitmap))
            throw new ArgumentException(HamtTermNames.InvalidBitmap);
        Domain = domain;
        Ownership = ownership;
        Bitmap = bitmap;
        Children = children;
    }
}
