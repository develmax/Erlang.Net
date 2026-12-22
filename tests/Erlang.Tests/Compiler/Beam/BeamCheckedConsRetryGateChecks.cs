using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedConsRetryGateChecks
{
    internal const string TestName = "compiler/beam/bypasses-rejected-state-before-checked-cons-retry";
    private const string WrongPath = "A retry may reuse the positive cons fact only along its owning edges.";
    private const int FunctionInfoLabel = 1;
    private const int EntryLabel = 2;
    private const int RetryLabel = 3;
    private const int RejectLabel = 4;
    private const int LabelCount = 5;
    private const int Arity = 2;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_cons_retry_gate).
            -export([probe/0, retry/2, saved/2, join/3, distinct/2]).

            retry({3,7}, [H]) -> H;
            retry({3,7}, [_|T]) -> T;
            retry(_, S) -> S.
            saved(X, S) -> retry(id(X), S).
            join(X, S, Mode) ->
                V = case Mode of same -> S; other -> id(X); clear -> [] end,
                {retry(X,V),S}.
            distinct({3,7}, [H]) -> H;
            distinct({3,8}, [_|T]) -> T;
            distinct(_, S) -> S.
            id(X) -> X.

            probe() ->
                P = {3,7}, [4] = retry(P,[9,4]), 9 = retry(P,[9]),
                [9] = retry({3,8},[9]), [] = retry(P,[]), invalid = retry(P,invalid),
                [9] = retry(invalid,[9]), 9 = saved(P,[9]), [4] = saved(P,[9,4]),
                {P,[9]} = join(P,[9],other), {9,[9]} = join(P,[9],same),
                {[],[9]} = join(P,[9],clear), [] = distinct({3,8},[9]), 9 = distinct(P,[9]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_cons_retry_gate",
            source,
            "7f42809b29a43479405a335310c502fa4a7dade0741f28a2775ece38750d5411"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] original = Fixture();
        byte[] rewritten = Fixture(shared: true);
        byte[] savedOriginal = Fixture(savedState: true);
        byte[] savedRewritten = Fixture(shared: true, savedState: true);
        var before = BeamModule.Prepare(Image(original[..^1], labels: LabelCount, arity: Arity));
        var after = BeamModule.Prepare(Image(rewritten[..^1], labels: LabelCount, arity: Arity));
        var savedBefore = BeamModule.Prepare(Image(savedOriginal[..^1], labels: LabelCount, arity: Arity));
        var savedAfter = BeamModule.Prepare(Image(savedRewritten[..^1], labels: LabelCount, arity: Arity));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term close = Term.Tuple(Term.I(3), Term.I(7));
            Term other = Term.Tuple(Term.I(3), Term.I(8));
            Term invalid = Term.A("invalid");
            Term head = Term.I(9);
            Term tail = Term.I(4);
            Term singleton = Term.List(head);
            Term pair = Term.List(head, tail);
            var cases = new (Term Input, Term State, Term Expected)[]
            {
                (close, pair, Term.List(tail)),
                (close, singleton, head),
                (other, singleton, singleton),
                (close, Nil.Value, Nil.Value),
                (close, invalid, invalid),
                (invalid, singleton, singleton)
            };
            foreach (var (input, state, expected) in cases)
            {
                Term prior = await before.Invoke(
                    context,
                    BeamOpcodeEdgeNames.Run,
                    input,
                    state
                );
                Term current = await after.Invoke(
                    context,
                    BeamOpcodeEdgeNames.Run,
                    input,
                    state
                );
                Term stackPrior = await savedBefore.Invoke(
                    context,
                    BeamOpcodeEdgeNames.Run,
                    input,
                    state
                );
                Term stackCurrent = await savedAfter.Invoke(
                    context,
                    BeamOpcodeEdgeNames.Run,
                    input,
                    state
                );
                if (!expected.Equals(prior) || !expected.Equals(current)
                    || !expected.Equals(stackPrior) || !expected.Equals(stackCurrent))
                {
                    throw new InvalidOperationException(WrongPath);
                }
            }

            return Nil.Value;
        });
    }

    private static byte[] Fixture(
        bool shared = false,
        bool otherPredecessor = false,
        bool overwriteState = false,
        bool observeSkippedRead = false,
        bool savedState = false
    )
    {
        byte[] additionalEdge = otherPredecessor ? [IsNil, F(RetryLabel), X(0)] : [];
        byte state = savedState ? Y(0) : X(1);
        byte[] frame = savedState ? [Allocate, U(1), U(2), Move, X(1), state] : [];
        byte[] release = savedState ? [Deallocate, U(1)] : [];
        byte[] clobber = overwriteState ? [GetTail, state, state] : [];
        byte[] repeated = shared ? [] : [IsNonemptyList, F(RejectLabel), state];
        byte[] stateResult = observeSkippedRead ? [] : [Move, state, X(0)];
        byte[] comparison = [GetTupleElement, X(0), U(1), X(0), ExactEqualTest, F(RejectLabel), X(0), I(7)];
        byte[] retry = savedState
            ? [.. repeated, GetList, state, X(2), X(3), .. comparison, Move, X(2), X(0)]
            : [.. comparison, .. repeated, GetList, state, X(0), X(3)];

        return
        [
            .. Start(
                FunctionInfoLabel,
                EntryLabel,
                2,
                Arity
            ),
            .. frame,
            IsTuple, F(RejectLabel), X(0), TestArity, F(RejectLabel), X(0), U(2),
            .. additionalEdge,
            IsNonemptyList, F(shared ? RejectLabel : RetryLabel), state, GetList, state, X(2), X(3),
            .. clobber,
            IsNonemptyList, F(RetryLabel), X(3), Move, X(3), X(0), .. release, Return,
            Label, U(RetryLabel),
            .. retry, .. release, Return,
            Label, U(RejectLabel), .. stateResult, .. release, Return, EndCode
        ];
    }
}
