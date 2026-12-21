using Erlang;

namespace Erlang.Tests;

internal static class DistributionOriginalChecks
{
    internal static async Task CorePortable()
    {
        await CoreMode(DistributionOriginalNames.OrdinaryMode);
        await CoreMode(DistributionOriginalNames.FixedMode);
    }

    internal static async Task ConnectedPortable()
    {
        await ConnectedMode(DistributionOriginalNames.MinMode, Term.I(1));
        await ConnectedMode(DistributionOriginalNames.MaxMode, new Integer(uint.MaxValue));
    }

    private static async Task CoreMode(string mode)
    {
        var suite = new LibraryDependencyOriginalSuite(
            DistributionOriginalNames.CorePrefix + mode,
            DistributionOriginalNames.CoreObserver,
            [DistributionOriginalNames.CoreObserver, DistributionOriginalNames.CoreSubject],
            [],
            DistributionOriginalNames.CoreRows,
            3
        );
        await using ProcessRuntime runtime = await LibraryDependencyOriginalHostChecks.StartRetainedSuite(suite);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            if (mode == DistributionOriginalNames.FixedMode)
                _ = await runtime.Modules.Call(context, suite.Observer, DistributionOriginalNames.InitializeFixed);
            Term actualValues = await runtime.Modules.Call(context, suite.Observer, DistributionOriginalNames.Run);
            Term actualProfiles = await runtime.Modules.Call(context, suite.Observer, DistributionOriginalNames.Stacks);
            // Retain complete actual files before any comparison can fail.
            DistributionOriginalAccess.Retain(
                suite.Prefix,
                actualValues,
                actualProfiles,
                DistributionOriginalNames.CorePortableRows,
                DistributionOriginalNames.CoreRaw.Length
            );
            Term originalValues = DistributionOriginalAccess.Read(suite.Prefix + LibraryDependencyOriginalNames.ValueSuffix);
            Term originalProfiles = DistributionOriginalAccess.Read(suite.Prefix + LibraryDependencyOriginalNames.StackSuffix);
            DistributionOriginalAccess.CompletePortableRows(
                originalValues,
                actualValues,
                suite.Rows,
                DistributionOriginalNames.CorePortable,
                DistributionOriginalNames.CoreRaw
            );
            DistributionOriginalAccess.CompleteProfiles(
                originalProfiles,
                actualProfiles,
                suite.Rows,
                DistributionOriginalNames.CorePortable,
                DistributionOriginalNames.CoreRaw
            );

            return true;
        }).WaitAsync(DistributionOriginalNames.Deadline);
    }

    private static async Task ConnectedMode(string mode, Term creation)
    {
        var suite = new LibraryDependencyOriginalSuite(
            DistributionOriginalNames.ConnectedPrefix + mode,
            DistributionOriginalNames.ConnectedObserver,
            [DistributionOriginalNames.ConnectedObserver],
            [],
            DistributionOriginalNames.ConnectedRows,
            3
        );
        await using ProcessRuntime runtime = await LibraryDependencyOriginalHostChecks.StartRetainedSuite(suite);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            _ = await runtime.Modules.Call(
                context,
                suite.Observer,
                DistributionOriginalNames.Initialize,
                creation
            );
            Term actualValues = await runtime.Modules.Call(context, suite.Observer, DistributionOriginalNames.Run);
            Term actualProfiles = await runtime.Modules.Call(context, suite.Observer, DistributionOriginalNames.Stacks);
            DistributionOriginalAccess.Retain(
                suite.Prefix,
                actualValues,
                actualProfiles,
                DistributionOriginalNames.ConnectedPortableRows,
                1
            );
            Term originalValues = DistributionOriginalAccess.Read(suite.Prefix + LibraryDependencyOriginalNames.ValueSuffix);
            Term originalProfiles = DistributionOriginalAccess.Read(suite.Prefix + LibraryDependencyOriginalNames.StackSuffix);
            string[] raw = [DistributionOriginalNames.ConnectedRaw];
            DistributionOriginalAccess.CompletePortableRows(
                originalValues,
                actualValues,
                suite.Rows,
                DistributionOriginalNames.ConnectedPortable,
                raw
            );
            ValidateRawProtocol(originalValues);
            ValidateRawProtocol(actualValues);
            DistributionOriginalAccess.CompleteProfiles(
                originalProfiles,
                actualProfiles,
                suite.Rows,
                DistributionOriginalNames.ConnectedPortable,
                raw,
                ValidateRawProtocol
            );

            return true;
        }).WaitAsync(DistributionOriginalNames.Deadline);
    }

    private static void ValidateRawProtocol(Term rows)
    {
        Term row = DistributionOriginalAccess.Rows(rows, DistributionOriginalNames.ConnectedRows)[DistributionOriginalNames.ConnectedRaw];
        TupleTerm outcome = DistributionOriginalAccess.Tuple(DistributionOriginalAccess.Tuple(row, 2).Items[1], 2);
        DistributionOriginalAccess.Require(outcome.Items[0].Equals(DistributionOriginalAtoms.Returned));
        TupleTerm protocol = DistributionOriginalAccess.Tuple(outcome.Items[1], 3);
        DistributionOriginalAccess.Require(protocol.Items[0].Equals(DistributionOriginalAtoms.Protocol) && protocol.Items[1].Equals(DistributionOriginalAtoms.True));
        TupleTerm caught = DistributionOriginalAccess.Tuple(protocol.Items[2], 4);
        DistributionOriginalAccess.Require(caught.Items[0].Equals(DistributionOriginalAtoms.Caught) && caught.Items[1].Equals(DistributionOriginalAtoms.Error) && caught.Items[2].Equals(DistributionOriginalAtoms.BadArgument));
        Term[] frames = DistributionOriginalAccess.Proper(caught.Items[3]);
        DistributionOriginalAccess.Require(frames.Length > 0);
        TupleTerm first = DistributionOriginalAccess.Tuple(frames[0], 4);
        DistributionOriginalAccess.Require(first.Items[0].Equals(DistributionOriginalAtoms.NativeModule) && first.Items[1].Equals(DistributionOriginalAtoms.NativeAbort));
        Term[] arguments = DistributionOriginalAccess.Proper(first.Items[2]);
        DistributionOriginalAccess.Require(arguments.Length == 2 && arguments[0].Equals(DistributionOriginalAtoms.WrongNode));
        TupleTerm handle = DistributionOriginalAccess.Tuple(arguments[1], 2);
        DistributionOriginalAccess.Require(handle.Items[0] is Integer && handle.Items[1] is ReferenceTerm);
        DistributionOriginalAccess.Require(first.Items[3].Equals(DistributionOriginalAtoms.NativeInfo));
        // The source's own predicate proves its frame arguments refer to its same-VM handle.
        // The complete caught error and every frame remain in the retained files, without cross-VM handle equality.
    }

    internal static async Task CreationReuse()
    {
        var suite = new LibraryDependencyOriginalSuite(
            DistributionOriginalNames.ReuseProbe,
            DistributionOriginalNames.ConnectedObserver,
            [DistributionOriginalNames.ConnectedObserver],
            [],
            0,
            0
        );
        await using ProcessRuntime runtime = await LibraryDependencyOriginalHostChecks.StartRetainedSuite(suite);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            _ = await runtime.Modules.Call(
                context,
                suite.Observer,
                DistributionOriginalNames.Initialize,
                Term.I(1)
            );
            Term actual = await runtime.Modules.Call(context, suite.Observer, DistributionOriginalNames.ReuseProbe);
            DistributionOriginalAccess.RetainProbe(Term.Tuple(DistributionOriginalAtoms.ProbeReturned, actual));
            TupleTerm original = DistributionOriginalAccess.Tuple(DistributionOriginalAccess.Read(DistributionOriginalNames.ProbeResource), 2);
            DistributionOriginalAccess.Require(original.Items[0].Equals(DistributionOriginalAtoms.ProbeReturned));
            TupleTerm expectedBody = DistributionOriginalAccess.Tuple(original.Items[1], 4);
            TupleTerm actualBody = DistributionOriginalAccess.Tuple(actual, 4);
            for (int index = 0; index < 3; index++)
                DistributionOriginalAccess.Require(expectedBody.Items[index].Equals(actualBody.Items[index]));
            DistributionOriginalAccess.Require(actualBody.Items[2].Equals(DistributionOriginalAtoms.Noname));
            TupleTerm originalHandle = DistributionOriginalAccess.Tuple(expectedBody.Items[3], 2);
            DistributionOriginalAccess.Require(originalHandle.Items[0] is Integer && originalHandle.Items[1] is ReferenceTerm);
            TupleTerm actualHandle = DistributionOriginalAccess.Tuple(actualBody.Items[3], 2);
            DistributionOriginalAccess.Require(actualHandle.Items[0] is Integer && actualHandle.Items[1] is ReferenceTerm);
            using DistributionPendingLease owned = runtime.DistributionPending.Acquire(actualHandle);
            DistributionOriginalAccess.Require(owned.Snapshot().RemoteNode.Equals(DistributionOriginalAtoms.Noname));
            DistributionOriginalAccess.Require(owned.Snapshot().State == DistributionPendingState.Idle);
            DistributionOriginalAccess.Require((await runtime.Modules.Call(context, DistributionOriginalNames.NativeModule, DistributionOriginalNames.NativeCreation)).Equals(actualBody.Items[1]));

            return true;
        }).WaitAsync(DistributionOriginalNames.Deadline);
    }
}
