using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static class OwnedGuestRuntimeFactory
{
    internal static ProcessRuntime Create(bool enabled = true, RuntimeNativeMetadataImage? nativeMetadata = null)
    {
        var options = new ProcessRuntimeOptions { NativeMetadataImage = nativeMetadata };
        var property = typeof(ProcessRuntimeOptions).GetProperty(
            OwnedGuestNames.PrivateOption,
            BindingFlags.Instance | BindingFlags.NonPublic
        ) ?? throw new InvalidOperationException(OwnedGuestNames.FactoryFailure);
        property.SetValue(options, enabled);

        return new ProcessRuntime(options);
    }
}
