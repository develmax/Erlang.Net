namespace Erlang.Tests;

internal sealed record NativeResourcePendingImage(
    object Image,
    object Bindings,
    object Reservation,
    object Provider,
    NativeResourceImageOwner Owner
);
