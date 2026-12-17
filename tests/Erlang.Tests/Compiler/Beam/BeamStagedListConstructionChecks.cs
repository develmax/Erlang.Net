using System.Collections;
using System.Numerics;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamStagedListConstructionChecks
{
    internal const string TestName = "compiler/beam/folds-staged-literals-into-independent-cons-arguments";
    private const string Fixture = "beam_staged_list_construction_probe.erl";
    private const string RedundantStaging = "The literal cons still uses a temporary before its independent sibling construction.";
    private const string IncorrectValue = "Folding a staged cons changed a forwarded call argument or result.";

    internal const string Source = """
        -module(beam_staged_list_construction_probe).
        -export([saved/7, discarded/7, blocked/7]).
        -compile({inline, {prepend_nil, 1}}).
        -compile({inline, {prepend_false, 1}}).

        saved(S,word,Ss,Stack,T,Ts,Z) ->
            finish(S,word,Ss,Stack,T,Ts,Z);
        saved(S,Cat,Ss,Stack,T,Ts,Z) ->
            Values = prepend_nil(Stack),
            finish(S,Cat,[85|Ss],Values,T,Ts,Z).

        discarded(_S,Cat,Ss,Stack,T,Ts,Z) ->
            Values = prepend_false(Stack),
            finish(78,Cat,[72|Ss],Values,T,Ts,Z).

        blocked(S,Cat,Ss,Stack,T,Ts,Z) ->
            Values = prepend_nil(Stack),
            finish(S,Cat,[Stack|Ss],Values,T,Ts,Z).

        prepend_nil(Stack) -> [begin [] end | Stack].
        prepend_false(Stack) -> [begin false end | Stack].
        finish(S,Cat,Ss,Stack,_T,_Ts,_Z) -> {S,Cat,Ss,Stack}.
        """;

    internal static byte[] CompileFixture() => CodeGeneration.CompileBeamModule(Source, Fixture);

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_staged_list_construction).
            -export([probe/0, saved/5, discarded/5, kept/5]).

            saved(S,X,Y,Z,T) ->
                V = id(S), finish(V,[X],[Y|T],{Z,S}).
            discarded(S,X,Y,Z,T) ->
                id(S), finish(ok,[X],[Y|T],{Z,T}).
            kept(S,X,Y,Z,T) ->
                L = [X], V = finish(S,L,[Y|T],Z), {V,L}.
            finish(A,B,C,D) -> {A,B,C,D}.
            id(X) -> X.

            probe() ->
                {s,[x],[y,t],{z,s}} = saved(s,x,y,z,[t]),
                {ok,[x],[y|t],{z,t}} = discarded(s,x,y,z,t),
                {{s,[x],[y|t],z},[x]} = kept(s,x,y,z,t),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_staged_list_construction",
            source,
            "5c91f91d536c59fb9247fd1941afae26e71a6b94c150f3abf8ff608bd0ae9a41"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = CompileFixture();
        object code = Code(image);
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        if (!DirectConsPair("saved", "nil", 85)
            || !DirectConsPair("discarded", "atom", 72))
        {
            throw new InvalidOperationException(RedundantStaging);
        }

        var module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        await receiver.InvokeAsync(async context =>
        {
            Term current = Term.A("state");
            Term category = Term.A("category");
            Term states = Term.List(Term.A("old_state"));
            Term values = Term.List(Term.A("old_value"));
            Term[] args = [current, category, states, values, Nil.Value, Nil.Value, Nil.Value];
            Term saved = Term.Tuple(
                current,
                category,
                new Cons(Term.I(85), states),
                new Cons(Nil.Value, values)
            );
            Term discarded = Term.Tuple(
                Term.I(78),
                category,
                new Cons(Term.I(72), states),
                new Cons(Term.A("false"), values)
            );
            Term blocked = Term.Tuple(
                current,
                category,
                new Cons(values, states),
                new Cons(Nil.Value, values)
            );
            if (!saved.Equals(await module.Invoke(context, "saved", args))
                || !discarded.Equals(await module.Invoke(context, "discarded", args))
                || !blocked.Equals(await module.Invoke(context, "blocked", args)))
            {
                throw new InvalidOperationException(IncorrectValue);
            }

            return Nil.Value;
        });

        bool DirectConsPair(string name, string literalKind, int state)
        {
            int info = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo
                && Operands(instruction) is [_, var atom, _] && atoms[Value(atom)] == name
            );
            object[] body = instructions.Skip(info + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
            int first = Array.FindIndex(body, instruction => Opcode(instruction) == PutList);

            return first >= 0 && first + 1 < body.Length && Opcode(body[first + 1]) == PutList
                && Operands(body[first]) is [var literal, var previousValues, var valueResult]
                && (string)Property(literal, "Kind") == literalKind && Register(previousValues, 3) && Register(valueResult, 3)
                && Operands(body[first + 1]) is [var stateLiteral, var previousStates, var stateResult]
                && (string)Property(stateLiteral, "Kind") == "integer" && Value(stateLiteral) == state
                && Register(previousStates, 2) && Register(stateResult, 2);
        }
    }

    private static bool Register(object operand, int number) =>
        (string)Property(operand, "Kind") == "x" && Value(operand) == number;

    private static object[] Operands(object instruction) => Items(instruction, "Operands").ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
