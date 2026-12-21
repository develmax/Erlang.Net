using System.Runtime.CompilerServices;

namespace Erlang.Tests;

internal static class GuestStoredFunctionAccess
{
    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(GuestStoredFunctionNames.Failure);
    }

    internal static FunctionTerm Copy(
        object storage,
        ProcessContext context,
        Term table,
        FunctionTerm function
    )
    {
        long slot = EtsFoundationAccess.Store(
            storage,
            context,
            table,
            Term.Tuple(function)
        );

        return BeamStoredFunctionAccess.Read(
            storage,
            context,
            table,
            slot
        );
    }

    internal static void Equal(FunctionTerm source, FunctionTerm copy, Pid owner)
    {
        var options = new EtfEncodingOptions { FunctionOwner = owner };
        Require(source.Equals(copy) && source.GetHashCode() == copy.GetHashCode()
            && ExternalTermFormat.Encode(source, options).SequenceEqual(ExternalTermFormat.Encode(copy, options)));
    }

    internal static void Refused(
        object storage,
        ProcessContext context,
        Term table,
        FunctionTerm function
    )
    {
        var before = EtsFoundationAccess.Snapshot(storage);
        bool refused = false;
        try
        {
            EtsFoundationAccess.Store(
                storage,
                context,
                table,
                Term.Tuple(function)
            );
        }
        catch (NotSupportedException failure) when (failure.Message == EtsFoundationNames.UnsupportedFunction)
        {
            refused = true;
        }
        Require(refused && before.Equals(EtsFoundationAccess.Snapshot(storage)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool Alive(WeakReference<object> value) => value.TryGetTarget(out _);

    internal static void Collected(WeakReference<object> value)
    {
        for (int index = 0; index < BeamStoredFunctionNames.CollectionAttempts && Alive(value); index++)
            EtsFoundationAccess.Collect();
        Require(!Alive(value));
    }
}
