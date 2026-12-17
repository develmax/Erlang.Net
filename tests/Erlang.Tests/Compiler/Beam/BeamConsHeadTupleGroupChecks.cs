using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamCallConstructionProbe;

namespace Erlang.Tests;

internal static class BeamConsHeadTupleGroupChecks
{
    internal const string TestName = "compiler/beam/partitions-distinct-literal-cons-head-tags-before-owned-frames";
    private const string WrongDispatch = "Expected one checked cons and shared arity and tag decisions before the matched branch frame.";
    private const string WrongBehavior = "The tuple-head decision changed a nested match, guard, source priority, or rejected value.";
    private const string Source = """
        -module(cons_head_tuple_group).
        -export([step/2, one_arity/2, repeated/2, guarded_head/2, aliased_payload/2, known_boolean/1, open_boolean/2, two_effects/1]).

        step([{alpha, {value,N}} | Tail], Key) when is_integer(N) -> {erlang:put(Key,N), Tail};
        step([{beta=Tag,N} | Tail], _) -> {Tag,N,Tail};
        step([{long,N,M} | Tail], _) -> {N,M,Tail};
        step([Head | Tail], _) -> {fallback,Head,Tail};
        step([], _) -> empty.

        one_arity([{alpha,N} | Tail], Key) -> {erlang:put(Key,N), Tail};
        one_arity([{beta,N} | Tail], _) -> {beta,N,Tail};
        one_arity([Head | Tail], _) -> {fallback,Head,Tail};
        one_arity([], _) -> empty.

        repeated([{alpha,{value,N}} | Tail], _) when is_integer(N) -> {checked,N,Tail};
        repeated([{alpha,Value} | Tail], _) -> {second,Value,Tail};
        repeated([{beta,Value} | Tail], _) -> {beta,Value,Tail};
        repeated([Head | Tail], _) -> {fallback,Head,Tail};
        repeated([], _) -> empty.

        guarded_head([{alpha,[N]} | Tail], true) -> {alpha,N,Tail};
        guarded_head([{beta,[]} | Tail], _) -> {beta,Tail};
        guarded_head([_ | Tail], _) -> {fallback,Tail};
        guarded_head([], _) -> empty.

        aliased_payload([{alpha,Keep=[N]} | Tail], true) -> {alpha,Keep,N,Tail};
        aliased_payload([{beta,[]} | Tail], _) -> {beta,Tail};
        aliased_payload([_ | Tail], _) -> {fallback,Tail};
        aliased_payload([], _) -> empty.

        known_boolean(Keys) -> closed_boolean([{alpha,[5]}], lists:keymember(key, 1, Keys)).
        closed_boolean([{alpha,[N]} | Tail], false) -> {alpha,N,Tail};
        closed_boolean([{beta,[]} | Tail], _) -> {beta,Tail};
        closed_boolean([_ | Tail], _) -> {fallback,Tail};
        closed_boolean([], _) -> empty.

        open_boolean([{alpha,[N]} | Tail], false) -> {alpha,N,Tail};
        open_boolean([{beta,[]} | Tail], _) -> {beta,Tail};
        open_boolean([_ | Tail], _) -> {fallback,Tail};
        open_boolean([], _) -> empty.
        two_effects(Flags) -> walk(Flags, lists:keymember(detached,1,Flags), undefined).
        walk([{alpha,[Name]} | Tail], Flag, _) -> walk(Tail,Flag,{list_to_atom(Name),start,[]});
        walk([{beta,[]} | Tail], false, _) -> walk(Tail,false,eof);
        walk([{gamma,[Name]} | Tail], Flag, _) -> walk(Tail,Flag,{node,list_to_atom(Name)});
        walk([_ | Tail],Flag,Value) -> walk(Tail,Flag,Value);
        walk([],_,Value) -> Value.
        """;

    internal static async Task Run()
    {
        byte[] binary = BeamCompilerOracle.CompileAndCompare(Source, "cons_head_tuple_group.erl");
        var code = new BeamCallConstructionProbe(binary);
        CheckDispatch(code.Body("step"), mixedArity: true);
        CheckDispatch(code.Body("one_arity"), mixedArity: false);
        object[] guarded = WithoutLines(code.Body("guarded_head")).Where(instruction => Opcode(instruction) != Label).ToArray();
        if (guarded.Length < 6 || Opcode(guarded[4]) != GetTupleElement || Opcode(guarded[5]) != GetTupleElement
            || !IsX(Operand(guarded[5], 0), 2) || !IsX(Operand(guarded[5], 2), 2)
            || guarded.Count(instruction => Opcode(instruction) == SelectValue) != 1)
        {
            throw new InvalidOperationException(WrongDispatch);
        }

        if (!code.Body("repeated").Any(instruction => Opcode(instruction) == SelectValue))
        {
            throw new InvalidOperationException(WrongDispatch);
        }

        if (!code.Body("closed_boolean").Any(instruction => Opcode(instruction) == ExactNotEqualTest)
            || code.Body("open_boolean").Any(instruction => Opcode(instruction) == ExactNotEqualTest))
        {
            throw new InvalidOperationException("Only a Boolean argument can match false by rejecting true.");
        }

        object[] effects = WithoutLines(code.Body("walk")).ToArray();
        int[] effectFrames = Enumerable.Range(0, effects.Length)
            .Where(index => Opcode(effects[index]) == Allocate).ToArray();
        if (effectFrames.Length != 2 || effectFrames.Any(frame =>
            !IsMove(effects[frame + 1], 0, 0) || !IsMove(effects[frame + 2], 1, 1)))
        {
            throw new InvalidOperationException("Both owned call arms must use the reserved pattern identity order.");
        }

        var image = BeamModule.Prepare(binary);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Atom tail = Term.A("improper_tail");
            Atom key = Term.A("cons_head_tuple_group_key");
            Term checkedValue = Term.Tuple(Term.A("value"), Term.I(5));
            Term guardFailure = Term.Tuple(Term.A("value"), Term.A("not_integer"));
            Term badGuardHead = Term.Tuple(Term.A("alpha"), guardFailure);
            Term wrongNestedHead = Term.Tuple(Term.A("alpha"), Term.Tuple(Term.A("other"), Term.I(5)));
            Term matchingHead = Term.Tuple(Term.A("alpha"), checkedValue);
            Term betaHead = Term.Tuple(Term.A("beta"), Term.I(7));
            Term longHead = Term.Tuple(Term.A("long"), Term.I(4), Term.I(6));

            await Expect("step", new Cons(matchingHead, tail), Term.Tuple(Term.A("undefined"), tail));
            await Expect("step", new Cons(badGuardHead, tail), Term.Tuple(Term.A("fallback"), badGuardHead, tail));
            await Expect("step", new Cons(wrongNestedHead, tail), Term.Tuple(Term.A("fallback"), wrongNestedHead, tail));
            await Expect("step", new Cons(betaHead, tail), Term.Tuple(Term.A("beta"), Term.I(7), tail));
            await Expect("step", new Cons(longHead, tail), Term.Tuple(Term.I(4), Term.I(6), tail));
            await Expect("step", Nil.Value, Term.A("empty"));
            await Expect("one_arity", new Cons(betaHead, tail), Term.Tuple(Term.A("beta"), Term.I(7), tail));
            await Expect("repeated", new Cons(badGuardHead, tail), Term.Tuple(Term.A("second"), guardFailure, tail));
            Term guardedHead = new Cons(Term.Tuple(Term.A("alpha"), Term.List(Term.I(5))), tail);
            await Expect("guarded_head", guardedHead, Term.Tuple(Term.A("fallback"), tail));
            await Expect("open_boolean", guardedHead, Term.Tuple(Term.A("fallback"), tail));
            if (!Term.Tuple(Term.A("alpha"), Term.I(5), tail)
                .Equals(await image.Invoke(
                    context,
                    "guarded_head",
                    guardedHead,
                    Term.A("true")
                ))
                || !Term.Tuple(
                    Term.A("alpha"),
                    Term.List(Term.I(5)),
                    Term.I(5),
                    tail
                )
                    .Equals(await image.Invoke(
                        context,
                        "aliased_payload",
                        guardedHead,
                        Term.A("true")
                    )))
            {
                throw new InvalidOperationException(WrongBehavior);
            }

            if (!Term.Tuple(Term.A("alpha"), Term.I(5), Nil.Value)
                    .Equals(await image.Invoke(context, "known_boolean", Nil.Value))
                || !Term.Tuple(Term.A("fallback"), Nil.Value)
                    .Equals(await image.Invoke(context, "known_boolean", Term.List(Term.Tuple(Term.A("key"), Term.I(1))))))
            {
                throw new InvalidOperationException(WrongBehavior);
            }

            Term alpha = Term.Tuple(Term.A("alpha"), Term.List(Term.String("first")));
            Term gamma = Term.Tuple(Term.A("gamma"), Term.List(Term.String("second")));
            Term beta = Term.Tuple(Term.A("beta"), Nil.Value);
            Term detached = Term.Tuple(Term.A("detached"), Nil.Value);
            if (!Term.Tuple(Term.A("first"), Term.A("start"), Nil.Value)
                    .Equals(await image.Invoke(context, "two_effects", Term.List(alpha, detached, beta)))
                || !Term.Tuple(Term.A("node"), Term.A("second"))
                    .Equals(await image.Invoke(context, "two_effects", Term.List(alpha, gamma)))
                || !Term.A("eof").Equals(await image.Invoke(context, "two_effects", Term.List(alpha, beta))))
            {
                throw new InvalidOperationException(WrongBehavior);
            }

            try
            {
                await image.Invoke(
                    context,
                    "step",
                    tail,
                    key
                );
                throw new InvalidOperationException(WrongBehavior);
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A("function_clause")))
            {
            }

            return Nil.Value;

            async Task Expect(string name, Term input, Term expected)
            {
                if (!(await image.Invoke(
                    context,
                    name,
                    input,
                    key
                )).Equals(expected))
                {
                    throw new InvalidOperationException(WrongBehavior);
                }
            }
        });
    }

    private static bool IsMove(object instruction, int source, int target) =>
        Opcode(instruction) == Move && IsX(Operand(instruction, 0), source) && Kind(Operand(instruction, 1)) == "y" && Value(Operand(instruction, 1)) == target;

    private static void CheckDispatch(IEnumerable<object> instructions, bool mixedArity)
    {
        object[] body = WithoutLines(instructions).Where(instruction => Opcode(instruction) != Label).ToArray();
        int shape = Array.FindIndex(body, instruction => Opcode(instruction) == IsTuple);
        int arity = Array.FindIndex(body, instruction =>
            Opcode(instruction) == (mixedArity ? SelectTupleArity : TestArity));
        int tags = Array.FindIndex(body, instruction => Opcode(instruction) == SelectValue);
        int frame = Array.FindIndex(body, instruction => Opcode(instruction) is Allocate or AllocateHeap);
        if (body.Length < 3 || Opcode(body[0]) != IsNonemptyList || Opcode(body[1]) != GetList || shape != 2
            || !IsX(Operand(body[1], 0), 0) || !IsX(Operand(body[1], 1), 2) || !IsX(Operand(body[1], 2), 0)
            || arity != shape + 1 || tags <= arity || frame <= tags)
        {
            throw new InvalidOperationException(WrongDispatch);
        }
    }
}
