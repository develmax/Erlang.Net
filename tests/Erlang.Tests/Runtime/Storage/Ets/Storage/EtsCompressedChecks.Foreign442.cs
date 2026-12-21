using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static partial class EtsCompressedChecks
{
    internal static async Task ForeignOwners442()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        Install(runtime);
        PreparedBeamImage image = BeamStoredFunctionAccess.Publish(foreign);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        ProcessContext context = await other.Ready;
        FunctionTerm function = await other.InvokeAsync(async caller => (FunctionTerm)await foreign.Modules.Call(
            caller,
            image.Name,
            BeamClosureHostNames.Make,
            Term.I(BeamClosureHostNames.Capture)
        ));
        ResourceReferenceTerm resource = foreign.ReferenceResources.CreateBinary(BeamStoredFunctionNames.Bytes);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsCompressedTestNames.Kinds[0]);
        MethodInfo capture = typeof(ProcessRuntime).Assembly.GetType(EtsCompressedTestNames.StoredType, true)!
            .GetMethod(EtsCompressedTestNames.Capture, Members)!;
        foreach (Term invalid in new Term[] { context.Self, resource, function })
        {
            await actor.Invoke(caller =>
            {
                var before = EtsFoundationAccess.Snapshot(storage);
                bool refused = false;
                try
                {
                    object? captured = capture.Invoke(
                        null,
                        [Field(storage, EtsCompressedTestNames.Accounting), runtime,
                        Term.Tuple(Term.Tuple(caller.Self, invalid), Term.I(EtsCompressedTestNames.KeyField)),
                        CancellationToken.None, true, (long)EtsCompressedTestNames.KeyField]
                    );
                    if (captured is not null) EtsFoundationAccess.Invoke(captured, EtsCodecCancellationNames.Release);
                }
                catch (TargetInvocationException error) when (error.InnerException is ArgumentException or NotSupportedException)
                {
                    refused = true;
                }
                Require(refused && before.Equals(EtsFoundationAccess.Snapshot(storage)));

                return true;
            });
        }
        await actor.InvokeAsync(async caller => await Call(
            runtime,
            caller,
            EtsCompressedTestNames.Delete,
            table
        ));
        EtsFoundationAccess.Empty(storage);
    }
}
