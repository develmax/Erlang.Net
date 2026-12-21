using System.Collections;
using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class CollectorHibernateAccess
{
    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(CollectorHibernateNames.Failure);
    }

    internal static object? Field(object value, string name) => ManagedCollectorsAccess.Field(value, name);

    internal static object? Member(object value, string name) => ManagedCollectorsAccess.Property(value, name);

    internal static async Task Initialize(ProcessRuntime runtime)
    {
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(
            ManagedCollectorsAccess.Resource(ManagedCollectorsNames.Manifest))!;
        Require(hashes.Count == 2);
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            async (registry, scope) =>
        {
            await runtime.InitializeModulesAsync(_ =>
            {
                RuntimeBootstrapFileSystem.Register(runtime, registry);
            });
            var images = new List<PreparedBeamImage>();
            foreach (string module in new[] { ManagedCollectorsNames.Literal, ManagedCollectorsNames.Trace })
            {
                byte[] bytes = ManagedCollectorsAccess.Resource(module + StandardBootOriginalNames.Beam);
                Require(Convert.ToHexString(SHA256.HashData(bytes)) == hashes[module + StandardBootOriginalNames.Beam]);
                PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(bytes, new BeamDependencySelection([ManagedCollectorsNames.Erlang, CollectorHibernateNames.Erts])));
                Require(image.Name == module && image.NativePrimitiveExports.Count == 2);
                images.Add(image);
            }

            return _ =>
            {
                Require(registry.PublishPreparedBeam(images.ToArray()).Status == BeamPublicationStatus.Published);
            };
        }
        );
    }

    internal static CollectorHibernateState? Capture(ProcessRuntime runtime, string module, string slotName)
    {
        object? owner = runtime.Modules.SourceOwner(module, ManagedCollectorsNames.Start, 0);
        lock (Field(runtime, CollectorHibernateNames.Gate)!)
        {
            object slot = Field(runtime, slotName)!;
            if (Member(slot, ManagedCollectorsNames.Actor) is not ProcessContext context
                || Member(slot, ManagedCollectorsNames.Source) is not PreparedBeamImage source
                || !ReferenceEquals(source, owner) || !ReferenceEquals(context.Runtime, runtime)) return null;
            object execution = Member(source, CollectorHibernateNames.ExecutionIdentity)!;
            var image = (ModuleCodeImage)Member(execution, CollectorHibernateNames.Image)!;

            return new(
                module,
                slot,
                context,
                source,
                image
            );
        }
    }

    internal static bool Lease(CollectorHibernateState state)
    {
        lock (Field(state.Context, CollectorHibernateNames.CodeGate)!)
            return ((IDictionary)Field(state.Context, CollectorHibernateNames.ActiveCode)!).Contains(state.Image);
    }

    internal static bool Alive(ProcessRuntime runtime, CollectorHibernateState state)
    {
        lock (Field(runtime, CollectorHibernateNames.Gate)!)
        {
            var done = (TaskCompletionSource<Term>)Member(state.Context, CollectorHibernateNames.Done)!;
            bool system = (bool)ManagedCollectorsAccess.Invoke(
                runtime,
                typeof(ProcessRuntime),
                CollectorHibernateNames.System,
                state.Context.Self
            )!;

            return !done.Task.IsCompleted && system
                && ReferenceEquals(Member(state.Slot, ManagedCollectorsNames.Actor), state.Context)
                && ReferenceEquals(Member(state.Slot, ManagedCollectorsNames.Source), state.Source);
        }
    }

    internal static bool Waiting(CollectorHibernateState state)
        => (bool)Field(state.Context, CollectorHibernateNames.Waiting)!;

    internal static async Task Until(Func<bool> condition, TimeSpan deadline)
    {
        DateTime end = DateTime.UtcNow + deadline;
        while (!condition())
        {
            Require(DateTime.UtcNow < end);
            await Task.Delay(CollectorHibernateNames.PollInterval);
        }
    }

    internal static void Phase(string output, string phase, object detail)
    {
        string value = JsonSerializer.Serialize(new { Phase = phase, Detail = detail });
        File.WriteAllText(Path.Combine(output, CollectorHibernateNames.Phase), value);
        File.WriteAllText(Path.Combine(output, CollectorHibernateNames.JournalPrefix + phase + CollectorHibernateNames.Json), value);
    }
}
