using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Erlang;

internal static unsafe class NifNativeMapArraysCallbacks
{
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Create(
        nint env,
        nuint* keys,
        nuint* values,
        nuint count,
        nuint* output
    )
    {
        try
        {
            var owner = NifNativeCallEnvironment.Resolve(env);
            NifNativeMapMutationCallbacks.RequireOutput(output);
            if (count > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(count), NifNativeMapFamilyNames.ArraySize);
            if (count != 0 && (keys == null || values == null))
                throw new ArgumentException(NifNativeMapFamilyNames.NullArray);
            var entries = new KeyValuePair<NifNativeTermValue, NifNativeTermValue>[(int)count];
            var seen = new HashSet<Term>();
            bool duplicate = false;
            for (int index = 0; index < entries.Length; index++)
            {
                var keyOwner = NifNativeCallEnvironment.ResolveTermOwner(keys[index], env);
                var valueOwner = NifNativeCallEnvironment.ResolveTermOwner(values[index], env);
                NifNativeMapMutationCallbacks.RequireRuntime(owner, keyOwner);
                NifNativeMapMutationCallbacks.RequireRuntime(owner, valueOwner);
                NifNativeTermValue key = keyOwner.GetValue(keys[index]);
                entries[index] = new(key, valueOwner.GetValue(values[index]));
                duplicate |= !seen.Add(NifNativeTermGraph.Resolve(key));
            }
            if (duplicate)
            {
                *output = NifNativeMapFamilyNames.NonValue;

                return NifNativeMapFamilyNames.Missing;
            }
            nuint result = owner.AddValue(NifNativeMapGraph.Create(entries, owner.Runtime));
            *output = result;

            return NifNativeMapFamilyNames.Found;
        }
        catch (Exception failure)
        {
            NifNativeCallbackScope.Fail(failure);

            return NifNativeMapFamilyNames.Missing;
        }
    }
}
