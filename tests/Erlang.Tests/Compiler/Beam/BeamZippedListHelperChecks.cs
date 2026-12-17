using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamZippedListHelperChecks
{
    internal const string TestName = "compiler/beam/lifts-a-terminal-two-list-zip-with-an-ordered-mapper";
    private const string Module = "beam_zipped_list_helper";
    private const string Helper = "-zip/2-zlc$^0/2-0-";
    private const string TupleHelper = "-tuple_rows/2-zlc$^0/2-0-";
    private const string FilteredHelper = "-filtered/2-zlc$^0/2-0-";
    private const string WrongLayout = "Expected the zipped helper to retain only the mapped head across recursion.";
    private const string WrongValue = "The zipped helper changed the result, mapper order, or failing suffixes.";
    private const string Source = """
        -module(beam_zipped_list_helper).
        -export([zip/2, filtered/2, tuple_rows/2]).
        zip(Left, Right) ->
            [map_pair(A, B) || A <- Left && B <- Right].
        filtered(Left, Right) ->
            [map_pair(A, B) || A <- Left && B <- Right, A =/= B].
        tuple_rows(Left, Right) ->
            Rows = [{Tag, Id, After - Before} ||
                {Tag, Id, Before} <- Left && {Tag, Id, After} <- Right],
            {rows, Rows}.
        map_pair(fail, Value) ->
            erlang:error({mapper, Value});
        map_pair(Left, Right) ->
            {Left, Right}.
        """;

    internal static async Task Run()
    {
        byte[] image = BeamCompilerOracle.CompileAndCompare(Source, Module + ".erl");
        BeamModule module = BeamModule.Prepare(image);
        RequireLayout(Code(image));
        VerifyTupleFold();

        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term one = Term.I(1);
            Term two = Term.I(2);
            Term three = Term.I(3);
            Term four = Term.I(4);
            Term fail = Term.A("fail");
            Term improper = Term.A("improper");
            if (!Term.List(Term.Tuple(one, three), Term.Tuple(two, four)).Equals(
                    await module.Invoke(
                        context,
                        "zip",
                        Term.List(one, two),
                        Term.List(three, four)
                    ))
                || !Nil.Value.Equals(await module.Invoke(
                    context,
                    "zip",
                    Nil.Value,
                    Nil.Value
                ))
                || !Term.List(Term.Tuple(two, three)).Equals(
                    await module.Invoke(
                        context,
                        "filtered",
                        Term.List(one, two),
                        Term.List(one, three)
                    )))
            {
                throw new InvalidOperationException(WrongValue);
            }

            await RequireFailure(Term.Tuple(Term.A("mapper"), three), Term.List(fail, two), Term.List(three));
            await RequireFailure(
                Term.Tuple(Term.A(ComprehensionErrorReasons.BadGenerators), Term.Tuple(improper, Term.List(four))),
                new Cons(one, improper),
                Term.List(three, four)
            );
            await RequireFailure(
                Term.Tuple(Term.A(ComprehensionErrorReasons.BadGenerators), Term.Tuple(Term.List(two), Nil.Value)),
                Term.List(one, two),
                Term.List(three)
            );

            Term tag = Term.A("tag");
            Term other = Term.A("other");
            Term left = Term.List(Term.Tuple(tag, one, one), Term.Tuple(tag, two, one), improper);
            Term right = Term.List(Term.Tuple(tag, one, three), Term.Tuple(other, two, four), Term.Tuple(tag, three, four));
            if (!Term.Tuple(Term.A("rows"), Term.List(Term.Tuple(tag, one, two))).Equals(
                    await module.Invoke(
                        context,
                        "tuple_rows",
                        left,
                        right
                    )))
            {
                throw new InvalidOperationException(WrongValue);
            }

            Term badTail = Term.Tuple(Term.A(ComprehensionErrorReasons.BadGenerators), Term.Tuple(improper, Nil.Value));
            await RequireFailure(
                badTail,
                new Cons(Term.Tuple(tag, one, one), improper),
                Term.List(Term.Tuple(tag, one, three)),
                function: "tuple_rows"
            );
            await RequireFailure(
                Term.A("badarith"),
                Term.List(Term.Tuple(tag, one, improper)),
                Term.List(Term.Tuple(tag, one, three), Term.Tuple(tag, two, four)),
                function: "tuple_rows"
            );

            return Nil.Value;

            async Task RequireFailure(
                Term reason,
                Term left,
                Term right,
                string function = "zip"
            )
            {
                try
                {
                    await module.Invoke(
                        context,
                        function,
                        left,
                        right
                    );
                }
                catch (ErlangException error) when (error.Reason.Equals(reason))
                {
                    return;
                }

                throw new InvalidOperationException(WrongValue);
            }
        });
    }

    private const string WrongJoin = "Tuple dispatch must preserve both inputs until guards pass and convert mixed numeric inputs before multiplication.";

    private static void VerifyTupleFold()
    {
        const string sample = """
            -module(fold_probe).
            -export([run/1, run/2]).
            run(N) when is_integer(N), N > 2 ->
                _=probe:set(active,on),
                A=read(),
                receive after N*5 -> done end,
                B=read(),
                _=probe:set(active,off),
                run(A,B);
            run({Kind,_}=First) when Kind =:= a; Kind =:= b ->
                run(First,probe:read(Kind)).
            read() -> probe:read().
            run({K,L},{K,R}) ->
                Rows=[{T,I,X-U,Y-V} || {T,I,U,V} <- L && {T,I,X,Y} <- R],
                {Out,{M,D,N}}=lists:foldl(fun({Tag,Id,X,Y},{Tail,Sum}) ->
                    F=ratio(X,Y),
                    {[{Tag,Id,F,render(F)}|Tail],add(Tag,X,Y,Sum)}
                end, {[],{1,1,0}}, Rows),
                Total=ratio(M,D),
                Desc=lists:reverse(Out),
                Final=case probe:lookup(count) of
                    unset -> Desc;
                    C ->
                        Scaled=Total*(N/C),
                        [{scaled,Scaled,render(Scaled)}|Desc]
                end,
                [{top,Total,render(Total)}|Final];
            run({a,_}=A,{b,B}) -> run(A,{a,filter(B)});
            run({b,A},{a,_}=B) -> run({a,filter(A)},B).
            filter(L) -> probe:filter(L).
            add(T,X,Y,S) -> probe:add(T,X,Y,S).
            ratio(X,Y) -> if Y == 0 -> 0.0; true -> X/Y end.
            render(X) -> probe:render(X).
            """;
        object code = Code(BeamCompilerOracle.CompileAndCompare(sample, "fold_probe.erl"));
        var timed = Body(code, "run", 1);
        var joined = Body(code, "run", 2);
        var inner = Body(code, "-run/2-fun-1-", 2);
        int wait = Array.FindIndex(timed, instruction => Opcode(instruction) == WaitTimeout);
        if (wait < 0 || Values(timed[wait])[1] != 1
            || !timed.Where(item => Opcode(item) == Allocate).Select(item => Values(item)[0]).SequenceEqual([2, 1])
            || !joined.Where(item => Opcode(item) == Allocate).Select(item => Values(item)[0]).SequenceEqual([3, 1, 1])
            || joined.Count(item => Opcode(item) == FloatMultiply) != 1
            || joined.Count(item => Opcode(item) == FloatConvert) != 2
            || inner.TakeWhile(item => Opcode(item) != TrimFrame).Any(item => Opcode(item) == PutTuple)
            || Values(inner.Single(item => Opcode(item) == TrimFrame)) is not [1, 5])
        {
            throw new InvalidOperationException(WrongJoin);
        }

        string integerFallback = sample.Replace("-> 0.0", "-> 0", StringComparison.Ordinal);
        object unproven = Code(BeamCompilerOracle.CompileAndCompare(integerFallback, "fold_probe.erl"));
        // N/C produces a float on success. With the integer fallback the other
        // operand needs fconv, while the operation itself is still fmul.
        var numeric = Body(unproven, "run", 2);
        if (numeric.Count(item => Opcode(item) == FloatMultiply) != 1
            || numeric.Count(item => Opcode(item) == FloatConvert) != 3)
        {
            throw new InvalidOperationException(WrongJoin);
        }

        static object[] Body(object code, string name, int arity)
        {
            object function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name
                && (int)Property(item, "Arity") == arity);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(start).Take(end - start).ToArray();
        }
    }

    private static void RequireLayout(object code)
    {
        object[] functions = Items(code, "Functions").ToArray();
        object helper = functions.Single(function => (string)Property(function, "Name") == Helper);
        object owner = functions.Single(function => (string)Property(function, "Name") == "zip");
        object mapper = functions.Single(function => (string)Property(function, "Name") == "map_pair");
        int entry = (int)Property(helper, "EntryLabel");
        int mapperEntry = (int)Property(mapper, "EntryLabel");
        object[] body = Body(helper);
        object? tupleHelper = functions.SingleOrDefault(function => (string)Property(function, "Name") == TupleHelper);
        object[] ownerBody = Body(owner);

        object[] computed = tupleHelper is null ? [] : Body(tupleHelper);
        int operation = Array.FindIndex(computed, instruction => Opcode(instruction) == GcBifTwo);
        int frame = Array.FindIndex(computed, instruction => Opcode(instruction) == Allocate);
        int recurse = Array.FindIndex(computed, instruction => Opcode(instruction) == LocalCall);
        int constructor = Array.FindIndex(computed, instruction => Opcode(instruction) == PutTuple);
        if (operation < 0 || frame <= operation || recurse <= frame || constructor <= recurse
            || Values(computed[frame]) is not [3, 9]
            || functions.Count(function => (string)Property(function, "Name") == FilteredHelper) != 1
            || ownerBody.Select(Opcode).ToArray() is not [TailLocalCall]
            || Values(ownerBody[0]) is not [2, var jump] || jump != entry
            || body.Select(Opcode).ToArray() is not [
                IsNonemptyList, GetList, IsNonemptyList, Allocate, Move, GetList, Move,
                LocalCall, Swap, Move, TrimFrame, LocalCall, TestHeap, PutList, Deallocate, Return,
                IsNil, IsNil, Move, Return, TestHeap, PutTuple, PutTuple, TailExternalCall
            ]
            || Values(body[3]) is not [2, 4]
            || Values(body[7]) is not [2, var map] || map != mapperEntry
            || Values(body[10]) is not [1, 1]
            || Values(body[11]) is not [2, var recur] || recur != entry
            || Values(body[12]) is not [2, 1]
            || Values(body[20]) is not [6, 2])
        {
            throw new InvalidOperationException(WrongLayout);
        }

        object[] Body(object function)
        {
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first)
                .Where(instruction => Opcode(instruction) is not (Label or Line or FunctionInfo))
                .ToArray();
        }
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static int[] Values(object instruction) =>
        Items(instruction, "Operands").Select(operand => (int)(BigInteger)Property(operand, "Value")).ToArray();

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
