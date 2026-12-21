using System.Text;

namespace Erlang.Tests;

internal static class ReviewFollowupChecks
{
    internal static async Task ParserHostArguments()
    {
        await using var runtime = new ProcessRuntime();
        string parser = ReviewFollowupNames.ListToInteger;
        Term[] input = [];
        bool suspend = false;
        runtime.Modules.Register(
            ReviewFollowupNames.Handler,
            ProcessErrorHandlerHostNames.Undefined,
            3,
            async (context, _) =>
            {
                if (suspend)
                    await Task.Yield();

                return await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    parser,
                    input
                );
            }
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ProcessErrorHandlerHostNames.ProcessFlag,
                Term.A(ProcessErrorHandlerHostNames.Flag),
                Term.A(ReviewFollowupNames.Handler)
            );
            Term payload = Term.Tuple(Term.A(ReviewFollowupNames.Payload), Term.I(42));
            Term saved = Term.List(
                Term.A(ReviewFollowupNames.MissingModule),
                Term.A(ReviewFollowupNames.MissingFunction),
                Term.List(payload)
            );
            foreach (bool asyncHandler in new[] { false, true })
                foreach (int depth in new[] { ReviewFollowupNames.MinimumDepth, ReviewFollowupNames.ShortDepth, ReviewFollowupNames.FullDepth })
                    foreach (bool binary in new[] { false, true })
                        foreach (bool explicitBase in new[] { false, true })
                            foreach (string text in new[] { ReviewFollowupNames.ShortInvalid, ReviewFollowupNames.LongInvalid })
                            {
                                suspend = asyncHandler;
                                parser = binary ? ReviewFollowupNames.BinaryToInteger : ReviewFollowupNames.ListToInteger;
                                Term value = binary ? new BitString(Encoding.UTF8.GetBytes(text)) : Term.String(text);
                                input = explicitBase ? [value, Term.I(ReviewFollowupNames.DefaultBase)] : [value];
                                await runtime.Modules.Call(
                                    context,
                                    ErlangModuleNames.Module,
                                    ReviewFollowupNames.SystemFlag,
                                    Term.A(ReviewFollowupNames.BacktraceDepth),
                                    Term.I(depth)
                                );
                                bool caught = false;
                                try
                                {
                                    await runtime.Modules.Call(
                                        context,
                                        ReviewFollowupNames.MissingModule,
                                        ReviewFollowupNames.MissingFunction,
                                        payload
                                    );
                                }
                                catch (ErlangException error)
                                {
                                    caught = true;
                                    Require(error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)));
                                    var frames = Cons.Items(error.StackTraceTerm).Cast<TupleTerm>().ToArray();
                                    Require(frames.Length == Math.Min(2, depth));
                                    Require(frames[0].Items[0].Equals(Term.A(ErlangModuleNames.Module))
                                        && frames[0].Items[1].Equals(Term.A(parser))
                                        && frames[0].Items[2].Equals(Cons.From(input)));
                                    if (frames.Length == 1)
                                        continue;
                                    Require(frames[1].Equals(Term.Tuple(
                                        Term.A(ReviewFollowupNames.Handler),
                                        Term.A(ProcessErrorHandlerHostNames.Undefined),
                                        saved,
                                        Nil.Value
                                    )));
                                }
                                Require(caught);
                            }

            return Nil.Value;
        });
    }

    internal static async Task ImportedFlatMaps()
    {
        await using var source = new ProcessRuntime();
        await using var target = new ProcessRuntime();
        await target.InitializeModulesAsync(registry => RuntimeBootstrapDebugSharing425.Register(target, registry));
        string firstName = ReviewFollowupNames.FirstAtom + Guid.NewGuid();
        string secondName = ReviewFollowupNames.SecondAtom + Guid.NewGuid();
        MapTerm imported;
        TupleTerm shared;
        using (source.EnterAtomScope())
        {
            Term first = Term.A(firstName);
            Term second = Term.A(secondName);
            shared = Term.Tuple(Term.I(42));
            imported = new MapTerm([new(first, shared), new(second, shared)]);
        }
        var hostMap = new MapTerm([new(Term.A(firstName), shared), new(Term.A(secondName), shared)]);
        using (target.EnterAtomScope())
        {
            Term.A(secondName);
            Term.A(firstName);
        }
        await using var actor = new RuntimeNodeFoundationHostActor(target);
        await actor.InvokeAsync(async context =>
        {
            foreach (MapTerm current in new[] { imported, hostMap })
            {
                var expected = new MapTerm(current.Entries);
                Require(!DebugSharingAccess.Keys(current).Equals(DebugSharingAccess.Keys(expected)));
                foreach (string flag in new[] { DebugSharingTestNames.FalseAtom, DebugSharingTestNames.TrueAtom })
                {
                    var copied = (MapTerm)await DebugSharingAccess.Call(
                        context,
                        DebugSharingTestNames.Copy,
                        current,
                        Term.A(flag)
                    );
                    Require(copied.Equals(current) && !ReferenceEquals(copied, current));
                    Require(DebugSharingAccess.Keys(copied).Equals(DebugSharingAccess.Keys(expected)));
                    Require(ReferenceEquals(copied.Get(Term.A(firstName)), copied.Get(Term.A(secondName)))
                        && !ReferenceEquals(copied.Get(Term.A(firstName)), shared));
                    var importedGraph = Term.Tuple(current, current, DebugSharingAccess.Keys(current));
                    var importedCopy = (TupleTerm)await DebugSharingAccess.Call(
                        context,
                        DebugSharingTestNames.Copy,
                        importedGraph,
                        Term.A(flag)
                    );
                    Require(importedCopy.Equals(importedGraph)
                        && ReferenceEquals(importedCopy.Items[0], importedCopy.Items[1])
                        && importedCopy.Items[2].Equals(DebugSharingAccess.Keys(current)));
                    Require(!ReferenceEquals(DebugSharingAccess.Keys((MapTerm)importedCopy.Items[0]), importedCopy.Items[2]));
                    var graph = Term.Tuple(copied, DebugSharingAccess.Keys(copied));
                    var again = (TupleTerm)await DebugSharingAccess.Call(
                        context,
                        DebugSharingTestNames.Copy,
                        graph,
                        Term.A(flag)
                    );
                    Require(ReferenceEquals(DebugSharingAccess.Keys((MapTerm)again.Items[0]), again.Items[1]));
                }
            }

            return Nil.Value;
        });
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(ReviewFollowupNames.Failure);
    }
}
