using System.Reflection;

namespace Erlang.Tests;

internal static class NativeRuntimeFactory
{
    internal static ProcessRuntime Create(bool owned)
    {
        var options = new ProcessRuntimeOptions { DirtyIoSchedulerCount = DirtyIoConcurrencyNames.ProfileIoWorkers };
        var property = typeof(ProcessRuntimeOptions).GetProperty(
            OwnedGuestNames.PrivateOption,
            BindingFlags.Instance | BindingFlags.NonPublic
        ) ?? throw new InvalidOperationException(OwnedGuestNames.FactoryFailure);
        property.SetValue(options, owned);

        return new ProcessRuntime(options);
    }
}
