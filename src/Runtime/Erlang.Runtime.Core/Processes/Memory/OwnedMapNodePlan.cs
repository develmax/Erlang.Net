namespace Erlang;

internal sealed record OwnedMapNodePlan(
    int Row,
    int[] Children,
    ushort Bitmap,
    bool Collision,
    bool Head
);
