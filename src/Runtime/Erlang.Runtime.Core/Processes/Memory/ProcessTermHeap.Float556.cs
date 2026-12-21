namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // This guard is exact literal-instance provenance, never double equality.
    // For a FloatTerm the existing CWT lookup performs no registry callback.
    internal bool IsLiteralFloat556(Term value)
        => value is FloatTerm && runtime.IsSharingLiteral425(value);

    internal FloatTerm CreateFloat556(double value, ProcessTermConstruction construction)
    {
        if (!double.IsFinite(value))
            throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        ProcessTermSequence payload = AllocateEncoded526(
            [],
            [BoxedFloatNames.Header],
            NativeWordLayout.Encode64(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)))
        );
        try
        {
            var result = new FloatTerm(payload);
            construction.Publish(result);

            return result;
        }
        catch
        {
            ReleaseRegisteredHeader526(payload);
            throw;
        }
    }

    internal double ReadFloat556(ProcessTermSequence payload)
    {
        if (LiteralDomain800 is { IsSealed800: true } domain)
        {
            using var reader = domain.EnterRead800(payload);

            return ReadLiteralFloatCore800(payload);
        }
        lock (Gate) return ReadLiteralFloatCore800(payload);
    }

    private double ReadLiteralFloatCore800(ProcessTermSequence payload)
    {
        if (!ReferenceEquals(payload.Owner, this)
            || !blocks.TryGetValue(payload.Identity, out var active)
            || !ReferenceEquals(active, payload))
            throw new ObjectDisposedException(nameof(ProcessTermSequence));
        if (payload.Count != 0 || payload.HeaderWords526 != BoxedFloatNames.HeaderWords
            || payload.RawPayloadWords556 != BoxedFloatNames.PayloadWords
            || payload.Slab.Cells.ReadHeader526(payload.AllocationOffset526) != BoxedFloatNames.Header)
            throw new InvalidOperationException(CellStorageNames.InvalidHeader);
        nuint bits = payload.Slab.Cells.ReadNumeric556(
            checked(payload.AllocationOffset526 + BoxedFloatNames.HeaderWords)
        );

        nuint high = NativeWordLayout.DoubleWords == 2
            ? payload.Slab.Cells.ReadNumeric556(payload.AllocationOffset526 + BoxedFloatNames.HeaderWords + 1) : 0;

        return BitConverter.Int64BitsToDouble(unchecked((long)NativeWordLayout.Decode64(bits, high)));
    }
}
