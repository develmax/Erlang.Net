using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Erlang;

internal static unsafe class NifNativeMapMutationCallbacks
{
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Put(
        nint env,
        nuint map,
        nuint key,
        nuint value,
        nuint* output
    )
        => Change(
            env,
            map,
            key,
            value,
            output,
            NifNativeMapMutationKind.Put
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Update(
        nint env,
        nuint map,
        nuint key,
        nuint value,
        nuint* output
    )
        => Change(
            env,
            map,
            key,
            value,
            output,
            NifNativeMapMutationKind.Update
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Remove(
        nint env,
        nuint map,
        nuint key,
        nuint* output
    )
        => Change(
            env,
            map,
            key,
            default,
            output,
            NifNativeMapMutationKind.Remove
        );

    private static int Change(
        nint env,
        nuint map,
        nuint key,
        nuint value,
        nuint* output,
        NifNativeMapMutationKind kind
    )
    {
        try
        {
            var source = NifNativeCallEnvironment.ResolveTermOwner(map, env);
            NifNativeTermValue original = source.GetValue(map);
            if (!NifNativeMapGraph.TryNode(original, source.Runtime, out var node))
                return NifNativeMapFamilyNames.Missing;
            var destination = NifNativeCallEnvironment.Resolve(env);
            if (!ReferenceEquals(source, destination))
                throw new InvalidOperationException(NifNativeMapFamilyNames.DestinationOwner);
            var keyOwner = NifNativeCallEnvironment.ResolveTermOwner(key, env);
            RequireRuntime(destination, keyOwner);
            NifNativeTermValue keyValue = keyOwner.GetValue(key);
            NifNativeTermValue replacement = default;
            if (kind != NifNativeMapMutationKind.Remove)
            {
                var valueOwner = NifNativeCallEnvironment.ResolveTermOwner(value, env);
                RequireRuntime(destination, valueOwner);
                replacement = valueOwner.GetValue(value);
            }
            var changed = NifNativeMapGraph.Change(
                node,
                keyValue,
                replacement,
                kind,
                destination.Runtime,
                out bool found
            );
            if (kind == NifNativeMapMutationKind.Update && !found)
            {
                if (node.Root is not null)
                {
                    RequireOutput(output);
                    *output = NifNativeMapFamilyNames.NonValue;
                }

                return NifNativeMapFamilyNames.Missing;
            }
            RequireOutput(output);
            if (ReferenceEquals(changed, node))
            {
                *output = map;

                return NifNativeMapFamilyNames.Found;
            }
            nuint handle = destination.AddValue(new(changed));
            *output = handle;

            return NifNativeMapFamilyNames.Found;
        }
        catch (Exception failure)
        {
            NifNativeCallbackScope.Fail(failure);

            return NifNativeMapFamilyNames.Missing;
        }
    }

    internal static void RequireRuntime(NifNativeCallEnvironment owner, NifNativeCallEnvironment argument)
    {
        if (!ReferenceEquals(owner.Runtime, argument.Runtime))
            throw new InvalidOperationException(NifNativeDiagnostics.ForeignRuntime);
    }

    internal static void RequireOutput(nuint* output)
    {
        if (output == null)
            throw new ArgumentException(NifNativeMapFamilyNames.NullOutput);
    }
}
