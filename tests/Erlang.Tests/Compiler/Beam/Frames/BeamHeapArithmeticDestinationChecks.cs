using System.Numerics;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamHeapArithmeticDestinationChecks
{
    internal const string TestName = "compiler/beam/forwards-arithmetic-destination-through-a-cons-heap-check";
    private const string WrongResult = "Arithmetic forwarding changed the constructed list or the badarith reason.";
    private const int LabelCount = 4;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_heap_arithmetic_destination).
            -export([probe/0, add/2, observed/2, arithmetic/2, wrapped/2]).

            add(N,T) -> [N+1|T].
            observed(N,T) -> V = N+1, {[V|T],N,V}.
            arithmetic(N,T) -> [N+N|T].
            wrapped(N,T) -> {[N+1|T]}.

            probe() ->
                N = 1 bsl 90, I = N+1, D = N+N, [I,tail] = add(N,[tail]),
                {[I,tail],N,I} = observed(N,[tail]), [D,tail] = arithmetic(N,[tail]),
                {[I,tail]} = wrapped(N,[tail]), {'EXIT',{badarith,_}} = (catch add(bad,[])),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_heap_arithmetic_destination",
            source,
            "d7e342786cce3f4d99e231435965f8ca5d53303ab7801ff8e5ae9e45b8b9cc56"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        const int plus = 0;
        byte[] before = Fixture(plus);
        byte[] after = Fixture(plus, forwarded: true);
        byte[] wrapped = Fixture(plus, wrapsCons: true);
        byte[] wrappedAfter = Fixture(plus, forwarded: true, wrapsCons: true);
        BeamModule baseline = Prepare(before);
        BeamModule improved = Prepare(after);
        BeamModule wrappedBaseline = Prepare(wrapped);
        BeamModule wrappedImproved = Prepare(wrappedAfter);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            BigInteger large = BigInteger.One << 90;
            Term tail = Term.A("tail");
            Term list = Term.List(tail);
            Term wanted = Term.List(new Integer(large + 1), tail);

            var images = new (BeamModule Module, Term Result)[]
            {
                (baseline, wanted),
                (improved, wanted),
                (wrappedBaseline, Term.Tuple(wanted)),
                (wrappedImproved, Term.Tuple(wanted))
            };
            foreach (var (module, result) in images)
            {
                if (!result.Equals(await module.Invoke(
                    context,
                    BeamOpcodeEdgeNames.Run,
                    new Integer(large),
                    list
                )))
                {
                    throw new InvalidOperationException(WrongResult);
                }

                try
                {
                    _ = await module.Invoke(
                        context,
                        BeamOpcodeEdgeNames.Run,
                        tail,
                        list
                    );
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.A("badarith")))
                {
                    continue;
                }

                throw new InvalidOperationException(WrongResult);
            }

            return Nil.Value;
        });
    }

    private static BeamModule Prepare(byte[] code) => BeamModule.Prepare(Image(
        code[..^1],
        labels: LabelCount,
        arity: 2,
        importFunction: ErlangOperators.Plus,
        importArity: 2
    ));

    private static byte[] Fixture(
        int import,
        bool forwarded = false,
        int arithmeticLive = 2,
        int heapLive = 3,
        bool readsX0 = false,
        int failure = 0,
        bool wrapsCons = false,
        bool tupleReadsX0 = false
    )
    {
        byte[] copy = forwarded ? [] : [Move, X(0), X(2)];
        byte[] rejected = failure == 0 ? [] : [Label, U(failure), Move, X(1), X(0), Return];
        byte[] tuple = wrapsCons ? [PutTuple, X(0), ExtendedListOperand, U(1), X(tupleReadsX0 ? 0 : 2)] : [];

        return
        [
            .. Start(
                1,
                2,
                2,
                2
            ),
            GcBifTwo, F(failure), U(arithmeticLive), U(import), X(0), I(1), X(forwarded ? 2 : 0),
            .. copy,
            TestHeap, U(wrapsCons ? 4 : 2), U(heapLive),
            PutList, X(2), X(readsX0 ? 0 : 1), X(wrapsCons ? 2 : 0),
            .. tuple, Return,
            .. rejected,
            EndCode
        ];
    }
}
