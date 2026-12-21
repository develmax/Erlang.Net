namespace Erlang;

internal sealed record OwnedBinding(
    ErlangFunction Body,
    ModuleCodeImage Image,
    object? SourceOwner,
    OwnedBindingKind Kind
);
