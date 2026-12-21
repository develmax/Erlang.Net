using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Erlang;

internal static unsafe class NifNativeMapIteratorCallbacks
{
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Create(
        nint env,
        nuint map,
        NifNativeMapIterator* iterator,
        int entry
    )
    {
        try
        {
            var owner = NifNativeCallEnvironment.ResolveTermOwner(map, env);
            if (!owner.TryMapIteratorEntries504(owner.GetValue(map), out var entries))
                return NifNativeMapIteratorNames.NotPositioned;
            if (entry is not (NifNativeMapIteratorNames.First or NifNativeMapIteratorNames.Last))
                return NifNativeMapIteratorNames.NotPositioned;
            if (iterator == null)
                throw new InvalidOperationException(NifNativeMapIteratorNames.NullIterator);
            var state = new NifNativeMapIteratorState(map, entries);
            nuint identity = owner.AddMapIterator504(state);
            *iterator = new NifNativeMapIterator
            {
                Map = map,
                Size = (nuint)entries.Count,
                Index = entry == NifNativeMapIteratorNames.First ? 1 : (nuint)entries.Count,
                State = identity
            };

            return NifNativeMapIteratorNames.Success;
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMapIteratorNames.HostFailure;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void Destroy(nint env, NifNativeMapIterator* iterator)
    {
        try
        {
            var (owner, _) = Resolve(env, iterator);
            owner.RemoveMapIterator504(iterator->State, iterator->Map);
            iterator->State = 0;
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int IsHead(nint env, NifNativeMapIterator* iterator)
    {
        try
        {
            _ = Resolve(env, iterator);

            return Flag(iterator->Size == 0 || iterator->Index == 0);
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMapIteratorNames.HostFailure;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int IsTail(nint env, NifNativeMapIterator* iterator)
    {
        try
        {
            _ = Resolve(env, iterator);

            return Flag(iterator->Size == 0 || iterator->Index > iterator->Size);
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMapIteratorNames.HostFailure;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Next(nint env, NifNativeMapIterator* iterator)
    {
        try
        {
            _ = Resolve(env, iterator);
            if (iterator->Index <= iterator->Size)
                iterator->Index++;

            return Flag(iterator->Index <= iterator->Size);
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMapIteratorNames.HostFailure;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Previous(nint env, NifNativeMapIterator* iterator)
    {
        try
        {
            _ = Resolve(env, iterator);
            if (iterator->Index > 0)
                iterator->Index--;

            return Flag(iterator->Index > 0);
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMapIteratorNames.HostFailure;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int GetPair(
        nint env,
        NifNativeMapIterator* iterator,
        nuint* key,
        nuint* value
    )
    {
        try
        {
            var (owner, state) = Resolve(env, iterator);
            if (iterator->Index == 0 || iterator->Index > iterator->Size)
                return NifNativeMapIteratorNames.NotPositioned;
            if (key == null || value == null)
                throw new InvalidOperationException(NifNativeMapIteratorNames.NullOutput);
            var pair = state.Pair(owner, checked((int)iterator->Index - 1));
            *key = pair.Key;
            *value = pair.Value;

            return NifNativeMapIteratorNames.Success;
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMapIteratorNames.HostFailure;
        }
    }

    private static (NifNativeCallEnvironment Owner, NifNativeMapIteratorState State) Resolve(
        nint env,
        NifNativeMapIterator* iterator
    )
    {
        if (iterator == null)
            throw new InvalidOperationException(NifNativeMapIteratorNames.NullIterator);
        var owner = NifNativeCallEnvironment.ResolveTermOwner(iterator->Map, env);
        var state = owner.GetMapIterator504(iterator->State, iterator->Map);
        if (iterator->Size != (nuint)state.Entries.Count || iterator->Index > iterator->Size + 1)
            throw new InvalidOperationException(NifNativeMapIteratorNames.InvalidState);

        return (owner, state);
    }

    private static int Flag(bool value)
        => value ? NifNativeMapIteratorNames.Success : NifNativeMapIteratorNames.NotPositioned;
}
