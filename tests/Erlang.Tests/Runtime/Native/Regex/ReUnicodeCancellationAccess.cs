using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static class ReUnicodeCancellationAccess
{
    internal static RuntimeRegexEngine411 Engine(ProcessRuntime runtime)
        => (RuntimeRegexEngine411)Field(runtime, ReUnicodeCancellationNames.Engine);

    internal static long Work(ProcessContext context)
        => (long)typeof(ProcessContext).GetProperty(ReUnicodeCancellationNames.Reductions,
            ReUnicodeCancellationNames.Members)!.GetValue(context)!;

    internal static bool HasOriginalLease(ProcessContext context, object owner)
    {
        lock (Field(context, ReUnicodeCancellationNames.CodeGate))
        {
            var entries = (Dictionary<ModuleCodeImage, int>)Field(context, ReUnicodeCancellationNames.ActiveCode);

            return entries.Any(pair => pair.Value > 0 && ReferenceEquals(
                owner,
                typeof(ModuleCodeImage).GetProperty(ReUnicodeCancellationNames.ExecutionOwner,
                    ReUnicodeCancellationNames.Members)!.GetValue(pair.Key)
            ));
        }
    }

    private static object Field(object value, string name)
        => value.GetType().GetField(name, ReUnicodeCancellationNames.Members)!.GetValue(value)!;
}
