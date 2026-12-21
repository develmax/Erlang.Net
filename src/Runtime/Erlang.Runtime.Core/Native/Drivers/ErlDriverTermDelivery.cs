namespace Erlang;

internal sealed record ErlDriverTermDelivery(
    ulong RecipientActor,
    byte[] RecipientEtf,
    byte[] MessageEtf,
    bool UndefinedSender,
    ErlDriverOwnTermBinding[]? OwnBindings455 = null
);
