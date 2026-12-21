using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Erlang;

internal static unsafe class NifNativeMapValueCallbacks
{
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Get(
        nint env,
        nuint mapHandle,
        nuint keyHandle,
        nuint* output
    )
    {
        try
        {
            var owner = NifNativeCallEnvironment.ResolveTermOwner(mapHandle, env);
            var mapValue = owner.GetValue(mapHandle);
            if (mapValue.StaticTerm is not MapTerm && mapValue.Pending is not NifNativeMapNode)
                return NifNativeMapValueNames.MissingOrNotMap;
            var keyOwner = NifNativeCallEnvironment.ResolveTermOwner(keyHandle, env);
            if (!ReferenceEquals(owner.Runtime, keyOwner.Runtime))
                throw new InvalidOperationException(NifNativeDiagnostics.ForeignRuntime);
            Term key = keyOwner.Get(keyHandle);
            NifNativeTermValue resultValue;
            if (mapValue.StaticTerm is MapTerm map)
            {
                if (!NativeMapMaterialization.TryGet(
                    map,
                    key,
                    owner.Runtime,
                    out var foundValue
                ))
                    return NifNativeMapValueNames.MissingOrNotMap;
                resultValue = new(foundValue!);
            }
            else
            {
                if (!NifNativeMapGraph.TryGet(
                    (NifNativeMapNode)mapValue.Pending!,
                    key,
                    owner.Runtime,
                    out var found
                ))
                    return NifNativeMapValueNames.MissingOrNotMap;
                resultValue = found.Value;
            }
            if (output == null)
                throw new InvalidOperationException(NifNativeMapValueNames.NullOutput);
            nuint result = owner.AddValue(resultValue);
            *output = result;

            return NifNativeMapValueNames.Found;
        }
        catch (Exception failure)
        {
            NifNativeCallbackScope.Fail(failure);

            return NifNativeMapValueNames.HostFailure;
        }
    }
}
