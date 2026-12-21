using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ManagedCollectorsAccess
{
    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(ManagedCollectorsNames.Failure);
    }

    internal static object? Invoke(
        object? owner,
        Type type,
        string name,
        params object?[] arguments
    )
    {
        try
        {
            return type.GetMethod(name, ManagedCollectorsNames.Members)!.Invoke(owner, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }

    internal static object? Field(object owner, string name)
        => owner.GetType().GetField(name, ManagedCollectorsNames.Members)!.GetValue(owner);

    internal static object? Property(object owner, string name)
        => owner.GetType().GetProperty(name, ManagedCollectorsNames.Members)?.GetValue(owner)
            ?? owner.GetType().GetField(name, ManagedCollectorsNames.Members)?.GetValue(owner);

    internal static ErlangFunction Capture(
        ProcessRuntime runtime,
        string module,
        string function,
        int arity
    )
    {
        Type type = typeof(ProcessRuntime).Assembly.GetType(ManagedCollectorsNames.Native, true)!;
        object?[] args = [runtime, module, function, arity, null];
        Require((bool)Invoke(
            null,
            type,
            ManagedCollectorsNames.Capture,
            args
        )!);

        return (ErlangFunction)args[4]!;
    }

    internal static byte[] Resource(string name)
    {
        using Stream stream = typeof(ManagedCollectorsAccess).Assembly.GetManifestResourceStream(
            ManagedCollectorsNames.ResourcePrefix + name) ?? throw new InvalidDataException(ManagedCollectorsNames.Failure);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);

        return memory.ToArray();
    }

    internal static async Task Initialize(ProcessRuntime runtime)
    {
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Resource(ManagedCollectorsNames.Manifest))!;
        Require(hashes.Count == 2);
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            var images = new List<PreparedBeamImage>();
            foreach (string module in new[] { ManagedCollectorsNames.Literal, ManagedCollectorsNames.Trace })
            {
                byte[] bytes = Resource(module + ManagedCollectorsNames.Beam);
                Require(Convert.ToHexString(SHA256.HashData(bytes)) == hashes[module + ManagedCollectorsNames.Beam]);
                images.Add(scope.Prepare(() => registry.PrepareBeam(bytes, new BeamDependencySelection([ManagedCollectorsNames.Erlang, ManagedCollectorsNames.ErtsInternal]))));
            }

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                foreach (PreparedBeamImage image in images)
                {
                    Require(!registry.HasExport(image.Name, ManagedCollectorsNames.Start, 0));
                    Require(image.NativePrimitiveExports.Count == 2);
                    Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                }
            });
        }
        );
    }

    internal static ProcessHandle Spawn(ProcessRuntime runtime, ProcessContext parent, string module)
    {
        object?[] args = [parent, module, ManagedCollectorsNames.Start, Array.Empty<Term>(), null];
        Require((bool)Invoke(
            runtime,
            typeof(ProcessRuntime),
            ManagedCollectorsNames.Spawn,
            args
        )!);

        return (ProcessHandle)args[4]!;
    }

    internal static async Task<ProcessContext> Role(ProcessRuntime runtime, string slotName)
    {
        DateTime deadline = DateTime.UtcNow + ManagedCollectorsNames.Deadline;
        while (true)
        {
            object slot = Field(runtime, slotName)!;
            if (Property(slot, ManagedCollectorsNames.Actor) is ProcessContext actor) return actor;
            Require(DateTime.UtcNow < deadline);
            await Task.Yield();
        }
    }

    internal static object[] Requests(ProcessRuntime runtime)
        => ((System.Collections.IEnumerable)Field(runtime, ManagedCollectorsNames.Requests)!).Cast<object>().ToArray();

    internal static IReadOnlyList<Term> Snapshot(ProcessContext context)
        => (IReadOnlyList<Term>)Invoke(context.Mailbox, typeof(Mailbox), ManagedCollectorsNames.Snapshot)!;

    internal static void Cancel(ProcessContext context)
        => ((CancellationTokenSource)Property(context, ManagedCollectorsNames.Stop)!).Cancel();
}
