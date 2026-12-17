using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Tests;

internal static class BeamEntryListKindOrderChecks
{
    internal const string TestName = "compiler/beam/orders-nonempty-list-before-empty-at-entry";
    private const string WrongListFallback = "The list fallback must refine only an unchanged input after its own nil failure.";
    private const byte One = 0x10;
    private const byte Two = 0x20;
    private const byte Three = 0x30;
    private const byte X0 = 0x03;
    private const byte FunctionFailure = 0x15;
    private const byte SecondArm = 0x35;
    private const byte Module = 0x12;
    private const byte Function = 0x22;
    private const byte Empty = 0x32;
    private const byte Nonempty = 0x42;

    internal static async Task Run()
    {
        const string source = """
            -module(beam_entry_list_kind_order).
            -export([probe/0, kind/1, changed/2, refine/1]).

            kind([]) -> empty;
            kind([_|_]) -> nonempty.
            changed([], _) -> empty;
            changed(X, [H|T]) -> {X,H,T};
            changed(X,Y) -> {other,X,Y}.
            refine(X) when is_list(X) -> case X of [] -> empty; [H|T] -> {H,T} end;
            refine(X) -> {other,X}.

            probe() ->
                empty = kind([]), nonempty = kind([x]), nonempty = kind([value|tail]),
                {'EXIT',{function_clause,_}} = (catch kind(invalid)),
                empty = changed([],x), {x,a,t} = changed(x,[a|t]), {other,x,[]} = changed(x,[]),
                empty = refine([]), {a,[b]} = refine([a,b]), {other,atom} = refine(atom),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_entry_list_kind_order",
            source,
            "43e23de5932d394dac7ed75aee2a88718856b299378f836f2751c46a43f7c919"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] entry = [Label, One, FunctionInfo, Module, Function, One, Label, Two];
        byte[] nil = [IsNil, SecondArm, X0, Move, Empty, X0, Return];
        byte[] cons = [FunctionFailure, X0, Move, Nonempty, X0, Return];
        byte[] tail = [Label, Three, IsList, .. cons, EndCode];
        byte[] source = [.. entry, .. nil, .. tail];
        byte[] expected = [.. entry, .. nil, Label, Three, IsNonemptyList, .. cons, EndCode];
        var before = BeamModule.Prepare(BeamOpcodeEdgeBytes.Image(source[..^1], labels: 4));
        var after = BeamModule.Prepare(BeamOpcodeEdgeBytes.Image(expected[..^1], labels: 4));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term value = Term.A("value");
            Term proper = Term.List(value);
            Term improper = new Cons(value, Term.A("tail"));
            Term empty = Term.A(BeamOpcodeEdgeNames.Middle);
            Term nonempty = Term.A(BeamOpcodeEdgeNames.Leaf);
            foreach (BeamModule image in new[] { before, after })
            {
                foreach (var (input, result) in new (Term, Term)[] { (Nil.Value, empty), (proper, nonempty), (improper, nonempty) })
                {
                    if (!result.Equals(await image.Invoke(
                        context,
                        BeamOpcodeEdgeNames.Run,
                        input
                    )))
                    {
                        throw new InvalidOperationException(WrongListFallback);
                    }
                }
            }

            return Nil.Value;
        });
    }
}
