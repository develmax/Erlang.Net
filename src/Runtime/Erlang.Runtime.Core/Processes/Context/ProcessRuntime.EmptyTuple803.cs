namespace Erlang;

public sealed partial class ProcessRuntime
{
    private RuntimeEmptyTupleDomain? emptyTuple803;
    internal RuntimeEmptyTupleDomain EmptyTupleDomain803 => emptyTuple803
        ?? throw new InvalidOperationException(RuntimeEmptyTupleNames.InvalidOwner);

    internal Task CloseEmptyTuple803() => emptyTuple803?.Close803() ?? Task.CompletedTask;

    internal bool IsEmptyTuple803(Term value)
        => value is TupleTerm { OwnedStorage506: RuntimeEmptyTupleStorage storage }
            && ReferenceEquals(storage.Domain803, emptyTuple803) && storage.Domain803.IsCanonical803(value);
}
