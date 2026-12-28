using System.Numerics;

namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // erl_arith.c:1141-1169,1218-1244. div and rem produce both values
    // together. A boxed remainder fixes the boundary after the original
    // quotient reservation, regardless of which result reaches the caller.
    internal (Integer? Quotient, Integer? Remainder) CreateIntegerDivision(
        BigInteger left,
        BigInteger right,
        bool keepQuotient,
        bool keepRemainder
    )
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        BigInteger quotient = BigInteger.DivRem(left, right, out BigInteger remainder);
        bool qBox = !IsSmallInteger559(quotient);
        bool rBox = !IsSmallInteger559(remainder);
        if (!qBox && !rBox)
            return (keepQuotient ? new Integer(quotient) : null, keepRemainder ? new Integer(remainder) : null);

        int qWords = qBox ? IntegerDigits(quotient) + BoxedIntegerNames.HeaderWords : 0;
        int rWords = rBox ? IntegerDigits(remainder) + BoxedIntegerNames.HeaderWords : 0;
        int boundary = rBox ? IntegerDigits(left) - IntegerDigits(right) + 1 + BoxedIntegerNames.HeaderWords : qWords;
        int unused = boundary - qWords;
        if (unused < 0)
            throw new InvalidOperationException(nameof(boundary));
        EnsureInitialCapacity();
        var fragment = ReserveBifStorage(boundary + rWords, 0, fragmentOnly: true)
            ?? throw new ErlangException(ErlangErrorReasons.SystemLimit);
        ProcessTermSequence? q = null, pad = null, r = null;
        try
        {
            if (qBox) q = Allocate(quotient);
            if (unused > 0)
            {
                // OTP fills the hole with a positive bignum header. It has
                // actual cells and no term root, so the next sweep reclaims it.
                int digits = unused - BoxedIntegerNames.HeaderWords;
                pad = AllocateEncoded526(
                    [],
                    [BoxedIntegerNames.Header(digits, false)],
                    new nuint[digits],
                    fragment: fragment
                );
            }
            if (rBox) r = Allocate(remainder);

            // Either result can be dead in a single-output instruction.
            // Keep its physical layout without a spare managed wrapper.
            return (
                !keepQuotient ? null : q is null ? new Integer(quotient) : new Integer(q),
                !keepRemainder ? null : r is null ? new Integer(remainder) : new Integer(r)
            );
        }
        catch
        {
            if (r is not null) ReleaseRegisteredHeader526(r);
            if (pad is not null) ReleaseRegisteredHeader526(pad);
            if (q is not null) ReleaseRegisteredHeader526(q);
            RefreshFragmentStorage();
            throw;
        }

        ProcessTermSequence Allocate(BigInteger value)
        {
            var digits = IntegerPayload(value);

            return AllocateEncoded526(
                [],
                [BoxedIntegerNames.Header(digits.Length, value.Sign < 0)],
                digits,
                fragment: fragment
            );
        }
    }
}
