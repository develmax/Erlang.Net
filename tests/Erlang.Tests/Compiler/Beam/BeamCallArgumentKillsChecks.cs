using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCallArgumentKillsChecks
{
    internal const string TestName = "compiler/beam/keeps-independent-x0-copy-after-dead-stack-slots";
    private const string Fixture = "beam_call_argument_kills_probe.erl";
    private const string WrongIndependentOrder = "An independent X0 copy was placed before a dead stack slot was cleared.";
    private const string WrongDependentOrder = "Clearing a stack slot moved before its last read.";

    private const string Source = """
        -module(beam_call_argument_kills_probe).
        -export([independent/1, dependent/1]).
        independent(Options) ->
            case lists:member(netload, Options) of
                true -> netload;
                false ->
                    case lists:member(load, Options) of
                        true -> load;
                        _ -> noload
                    end
            end.

        dependent(Options) ->
            case lists:member(netload, Options) of
                true -> netload;
                false ->
                    case lists:member(Options, [[portable], [debug]]) of
                        true -> selected;
                        _ -> noload
                    end
            end.
        """;

    private const string WrongResult = "Closed results and branch-specific lifetimes must govern projections, tail calls, and checked receives.";

    private static void VerifyResultLifetimes()
    {
        const string source = """
            -module(local_result).
            -export([lookup/0, extract/1, check/1, reduce/2, wait/2, request/1, from_list/1, paths/0, gather/2, inspect/3]).
            lookup() ->
                {yes,X}=probe:lookup(),
                case probe:get(key) of "" -> X; D -> X++"/"++D end.
            extract(Q) ->
                case probe:query(Q) of
                    {yes,{entry,_,Value,_}} -> {found,Value};
                    _ -> {missing,Q}
                end.
            paths() ->
                Extra=case probe:get(key) of {yes,[[H]]} -> [H]; _ -> [] end,
                case probe:read(["p"]++Extra++[probe:base()],"data") of
                    {yes,V,_} -> V; Err -> Err
                end.
            request(Arg) ->
                case probe:input() of {fail,E} -> exit({fail,E}); X -> further(X,Arg) end.
            further(X,A) -> {X,A}.
            check(X) when is_atom(X) ->
                case catch probe:run({key,X},message,{value,node()},limit) of
                    {done,yes} -> up;
                    _ -> probe:clear(X), down
                end.
            reduce([],_) -> [];
            reduce([X|Xs],S) ->
                case lists:member(X,S) of
                    true -> [X|reduce(Xs,S)];
                    false -> case check(X) of up -> [X]; down -> reduce(Xs,S) end
                end.
            wait(A,Seen) ->
                receive
                    {update,X} ->
                        case lists:member(X,Seen) of true -> wait(A,Seen); false -> wait([X|A],Seen) end
                after 15 -> done=probe:finish(no), A
                end.
            from_list(A) -> prefix(atom_to_list(A)).
            prefix([58|_]) -> [];
            prefix([]) -> [];
            prefix([H|T]) -> [H|prefix(T)].
            gather([],_) -> [];
            gather([H|T],Arg) ->
                case one(H,Arg) of missing -> gather(T,Arg); V -> [V|gather(T,Arg)] end.
            one(H,A) -> case probe:one(H,A) of yes -> [H]; _ -> missing end.
            inspect([],_,_) -> [];
            inspect([{K,_}|Rest],S,A) ->
                V=list_to_atom(K++"/"++probe:more(S)),
                probe:log(A,first,[V]),
                R=check(V),
                probe:log(A,last,[R]),
                case R of up -> [V|inspect(Rest,S,A)]; down -> inspect(Rest,S,A) end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "local_result.erl"));
        if (!Body("lookup").Any(item => Opcode(item) == Swap)
            || Body("extract").Any(item => Opcode(item) == GetTupleElement && (string)Property(Items(item, "Operands").Last(), "Kind") == "y")
            || Body("paths").Count(item => Opcode(item) == Return) != 2
            || Body("request").Any(item => Opcode(item) == PutTuple)
            || !Body("check").Any(item => Opcode(item) == AllocateHeap)
            || !Body("wait").Any(item => Opcode(item) == TrimFrame)
            || Body("reduce").Any(item => Opcode(item) == CaseEnd)
            || Body("inspect").Any(item => Opcode(item) == CaseEnd)
            || !Body("gather").Any(item => Opcode(item) == TrimFrame)
            || !Body("prefix").Any(item => Opcode(item) == GetList && Value(Items(item, "Operands").Last()) == 0))
        {
            throw new InvalidOperationException(WrongResult);
        }

        code = Code(CodeGeneration.CompileBeamModule(source.Replace("-> up;", "-> other;", StringComparison.Ordinal), "local_result.erl"));
        if (!Body("reduce").Any(item => Opcode(item) == CaseEnd) || !Body("inspect").Any(item => Opcode(item) == CaseEnd))
        {
            throw new InvalidOperationException(WrongResult);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    internal static Task Run()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] instructions = Items(code, "Instructions").Where(instruction => Opcode(instruction) != Line).ToArray();

        var (independentFirst, independentSecond) = ReadSecondCallSetup("independent");
        if (Opcode(independentFirst) != InitYRegisters || Opcode(independentSecond) != Move
            || !CopiesToX0(independentSecond, "atom"))
        {
            throw new InvalidOperationException(WrongIndependentOrder);
        }

        var (dependentFirst, dependentSecond) = ReadSecondCallSetup("dependent");
        if (Opcode(dependentFirst) != Move || Opcode(dependentSecond) != InitYRegisters
            || !CopiesToX0(dependentFirst, "y")
            || !Items(dependentSecond, "Operands").Skip(1).Any(operand =>
                (string)Property(operand, "Kind") == "y"
                && Value(operand) == Value(Items(dependentFirst, "Operands").First())))
        {
            throw new InvalidOperationException(WrongDependentOrder);
        }

        CheckLiteralAfterListRootKill();
        VerifyResultLifetimes();

        return Task.CompletedTask;

        (object First, object Second) ReadSecondCallSetup(string name)
        {
            int start = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)Value(Items(instruction, "Operands").ElementAt(1))] == name
            );
            int first = Array.FindIndex(instructions, start + 1, instruction => Opcode(instruction) == ExternalCall);
            int second = Array.FindIndex(instructions, first + 1, instruction => Opcode(instruction) == ExternalCall);

            return (instructions[second - 2], instructions[second - 1]);
        }
    }

    private static void CheckLiteralAfterListRootKill()
    {
        var compiler = new BeamModuleCompiler("beam_list_argument_root_order");
        _ = Call(compiler, "Intern", "format");
        byte[] prefix =
        [
            .. Start(
                1,
                2,
                1,
                1
            ),
            Allocate, U(2), U(1),
            Move, X(0), Y(0),
            InitYRegisters, ExtendedListOperand, U(1), Y(1),
            TestHeap, U(2), U(0),
            PutList, Y(0), A(0), X(1)
        ];
        byte[] literal = [Move, A(2), X(0)];
        byte[] killsHead = [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] killsAnother = [InitYRegisters, ExtendedListOperand, U(1), Y(1)];
        byte[] suffix = [Line, U(0), ExternalCall, U(2), U(0), Return, EndCode];
        byte[] input = [.. prefix, .. literal, .. killsHead, .. suffix];
        byte[] expected = [.. prefix, .. killsHead, .. literal, .. suffix];
        byte[] unrelated = [.. prefix, .. literal, .. killsAnother, .. suffix];
        if (Rewrite(input) is not { } result || !result.SequenceEqual(expected)
            || Rewrite(unrelated) is not null)
        {
            throw new InvalidOperationException(WrongIndependentOrder);
        }

        byte[]? Rewrite(ReadOnlyMemory<byte> body) => (byte[]?)Call(
            compiler,
            "OrderCallArgumentAfterKills",
            body,
            3,
            true
        );
    }

    private static bool CopiesToX0(object instruction, string kind)
    {
        object[] operands = Items(instruction, "Operands").ToArray();

        return operands.Length == 2 && (string)Property(operands[0], "Kind") == kind
            && (string)Property(operands[1], "Kind") == "x" && Value(operands[1]) == BigInteger.Zero;
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");
}
