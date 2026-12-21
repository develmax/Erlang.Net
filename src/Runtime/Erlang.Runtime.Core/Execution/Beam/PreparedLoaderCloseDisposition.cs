namespace Erlang;

// Privileged close metadata, not a new image/term acquisition capability.
// Native image reads remain authoritative through the real payload handle.
internal sealed record PreparedLoaderCloseDisposition(
    PreparedLoaderOwner Owner807,
    PreparedBeamImage Image807,
    Task CodeClose807,
    bool Consumed807
);
