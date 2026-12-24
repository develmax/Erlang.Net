using System.Numerics;
using System.Reflection;

namespace Erlang.Tests;

internal static class SpawnResourceChecks
{
    private static Term Option(string name, Term value) => Term.Tuple(Term.A(name), value);

    private static IEnumerable<Term[]> InvalidCases()
    {
        foreach (string name in new[] { SpawnResourceValidationNames.MinimumHeap, SpawnResourceValidationNames.MinimumBinaryHeap, SpawnResourceValidationNames.MaximumHeap })
        {
            yield return [Option(name, Term.I(-1))];
            yield return [Option(name, Term.A(SpawnResourceValidationNames.Bad))];
            yield return [Option(name, new Integer(BigInteger.One << 70))];
            yield return [Option(name, Term.I(-1)), Option(name, Term.I(0))];
        }
        yield return [Option(SpawnResourceValidationNames.MaximumHeap, new MapTerm([]))];
        yield return [Option(
            SpawnResourceValidationNames.MaximumHeap,
            new MapTerm(new Dictionary<Term, Term>
        {
            [Term.A(SpawnResourceValidationNames.Size)] = Term.I(0),
            [Term.A(SpawnResourceValidationNames.Kill)] = Term.I(1)
        })
        )];
        yield return [Option(SpawnResourceValidationNames.MinimumHeap, Term.I(234)), Option(SpawnResourceValidationNames.MaximumHeap, Term.I(233))];
    }

    private static object Analyze(Term[] options, ulong? actualDefault = null)
    {
        var type = typeof(ProcessRuntime).Assembly.GetType(SpawnResourceValidationNames.ValidatorType, true)!;

        return type.GetMethod(SpawnResourceValidationNames.Analyze, BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [options, 64, actualDefault])!;
    }

    private static bool Flag(object result, string name)
        => (bool)result.GetType().GetProperty(name)!.GetValue(result)!;

    private static void Check(bool value)
    {
        if (!value)
            throw new InvalidOperationException(SpawnResourceValidationNames.Failure);
    }

    internal static Task Validation()
    {
        foreach (Term[] options in InvalidCases())
            Check(Flag(Analyze(options), SpawnResourceValidationNames.Invalid));
        object lowerDefault = Analyze([Option(SpawnResourceValidationNames.MaximumHeap, Term.I(200))], 233);
        Check(Flag(lowerDefault, SpawnResourceValidationNames.Invalid));
        object unboundDefault = Analyze([Option(SpawnResourceValidationNames.MaximumHeap, Term.I(200))]);
        Check(!Flag(unboundDefault, SpawnResourceValidationNames.Invalid));
        Check(Flag(unboundDefault, SpawnResourceValidationNames.PendingDefault));
        object valid = Analyze([Option(
            SpawnResourceValidationNames.MaximumHeap,
            new MapTerm(new Dictionary<Term, Term>
        {
            [Term.A(SpawnResourceValidationNames.Size)] = Term.I(0),
            [Term.A(SpawnResourceValidationNames.Kill)] = Term.A(ErlangBooleanAtoms.False),
            [Term.A(SpawnResourceValidationNames.Bad)] = Term.I(-9)
        })
        )]);
        Check(!Flag(valid, SpawnResourceValidationNames.Invalid));
        Check(Flag(valid, SpawnResourceValidationNames.HasResource));

        return Task.CompletedTask;
    }

    internal static async Task InternalErrors()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ErlangFunction body = InternalSpawnRequestHostAccess.Body(runtime);
        await actor.InvokeAsync(async context =>
        {
            foreach (Term[] options in InvalidCases())
            {
                var reference = (ReferenceTerm)await body(context, InternalSpawnRequestHostAccess.Arguments(Cons.From(options)));
                Term reply = await InternalSpawnRequestHostAccess.ErrorReply(context, reference);
                Check(reply.Equals(Term.Tuple(
                    Term.A(InternalSpawnRequestHostNames.Reply),
                    reference,
                    Term.A(InternalSpawnRequestHostNames.Error),
                    Term.A(InternalSpawnRequestHostNames.BadOptions)
                )));
            }
            Term validHeap = Option(SpawnResourceValidationNames.MinimumHeap, Term.I(233));
            Term invalidReply = Option(ProcessSpawnRequestNames.Reply, Term.A(SpawnResourceValidationNames.Bad));
            Term defaultTag = Term.A(InternalSpawnRequestHostNames.Reply);
            Term customTag = Term.A(SpawnResourceValidationNames.MixedTag);
            Term tagged = Option(ProcessSpawnRequestNames.ReplyTag, customTag);
            foreach ((Term[] mixed, Term expectedTag) in new[]
            {
                (new[] { validHeap, invalidReply }, defaultTag),
                (new[] { invalidReply, validHeap }, defaultTag),
                (new[] { invalidReply, validHeap, tagged }, customTag),
                (new[] { tagged, validHeap, invalidReply }, customTag)
            })
            {
                var reference = (ReferenceTerm)await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ProcessSpawnRequestNames.Function,
                    Term.A(ErlangModuleNames.Module),
                    Term.A(ErlangModuleNames.Self),
                    Nil.Value,
                    Cons.From(mixed)
                );
                Term reply = await InternalSpawnRequestHostAccess.ErrorReply(context, reference);
                Check(reply.Equals(Term.Tuple(
                    expectedTag,
                    reference,
                    Term.A(InternalSpawnRequestHostNames.Error),
                    Term.A(InternalSpawnRequestHostNames.BadOptions)
                )));
            }
            var heapOption = Term.Tuple(Term.A(InternalSpawnRequestHostNames.MinimumHeap), Term.I(0));
            var accepted = (ReferenceTerm)await body(context, InternalSpawnRequestHostAccess.Arguments(Term.List(heapOption)));
            Term success = await InternalSpawnRequestHostAccess.ErrorReply(context, accepted);
            InternalSpawnRequestHostAccess.Require(success is TupleTerm
            {
                Items: [Atom { Name: InternalSpawnRequestHostNames.Reply }, _, Atom { Name: InternalSpawnRequestHostNames.Ok }, Pid]
            });

            return true;
        });
    }

    internal static async Task PublicMetadata()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            foreach (Term[] options in InvalidCases())
            {
                bool caught = false;
                try
                {
                    await runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        ProcessSpawnOptionNames.Function,
                        Term.A(InternalSpawnRequestHostNames.TargetModule),
                        Term.A(InternalSpawnRequestHostNames.Target),
                        Nil.Value,
                        Cons.From(options)
                    );
                }
                catch (ErlangException error)
                {
                    caught = true;
                    Check(error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)));
                    Check(error.ExplicitStackTrace);
                    Check(error.StackTraceTerm is Cons);
                    var top = (TupleTerm)((Cons)error.StackTraceTerm).Head;
                    Check(top.Items[0].Equals(Term.A(ErlangModuleNames.Module)));
                    Check(top.Items[1].Equals(Term.A(ProcessSpawnOptionNames.Function)));
                    Check(top.Items[2].Equals(Term.List(
                        Term.A(InternalSpawnRequestHostNames.TargetModule),
                        Term.A(InternalSpawnRequestHostNames.Target),
                        Nil.Value,
                        Cons.From(options)
                    )));
                    bool badOptionCause = Cons.Items(top.Items[3]).Any(item =>
                        item is TupleTerm { Items: [Atom { Name: SpawnResourceValidationNames.ErrorInfo }, MapTerm fields] }
                        && fields.TryGet(Term.A(ProcessSpawnOptionNames.Cause), out Term? cause)
                        && cause!.Equals(Term.A(ProcessSpawnOptionNames.BadOption)));
                    Check(badOptionCause);
                }
                Check(caught);
            }

            return true;
        });
    }
}
