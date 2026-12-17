using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamNestedEntryConsCarrierChecks
{
    internal const string TestName = "compiler/beam/retains-matched-entry-cons-through-an-ordinary-call";
    private const string WrongLayout = "Expected the matched field to feed the call without reconstructing its cons.";
    private const string WrongValue = "Unexpected list or guard behavior from the retained field.";
    private const string Source = """
        -module(nested_entry_cons_carrier).
        -export([keep/1, live_tail/1, matched_case/1, rebuilt_case/1, seed/2]).

        keep({Label, [Head | Tail]}) when is_tuple(Head) ->
            {lists:reverse(Label), lists:reverse([Head | Tail])};
        keep({Label, Value}) ->
            {Label, Value}.

        live_tail({Label, [Head | Tail]}) when is_tuple(Head) ->
            {lists:reverse(Label), lists:reverse([Head | Tail]), Tail};
        live_tail({Label, Value}) ->
            {Label, Value}.

        matched_case(Key) ->
            Value = case erlang:get(Key) of
                {ok, [[Head]]} -> [Head];
                _ -> []
            end,
            erlang:put(Key, Value),
            Value.

        rebuilt_case(Key) ->
            Value = case erlang:get(Key) of
                {ok, [[Head]]} -> [{changed, Head}];
                _ -> []
            end,
            erlang:put(Key, Value),
            Value.

        seed(Key, Input) ->
            erlang:put(Key, Input).
        """;

    internal static async Task Run()
    {
        byte[] bytes = BeamCompilerOracle.CompileAndCompare(Source, "nested_entry_cons_carrier.erl");
        byte[] opcodes = ((IEnumerable)Property(Code(bytes), "Instructions")).Cast<object>()
            .Select(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode")).ToArray();
        int[] entries = Enumerable.Range(0, opcodes.Length).Where(index => opcodes[index] == FunctionInfo).ToArray();
        if (entries.Length < 5)
        {
            throw new InvalidOperationException(WrongLayout);
        }

        byte[] kept = opcodes[entries[0]..entries[1]];
        byte[] retainedTail = opcodes[entries[1]..entries[2]];
        byte[] matchedCase = opcodes[entries[2]..entries[3]];
        byte[] rebuiltCase = opcodes[entries[3]..entries[4]];
        if (!kept.Contains(GetHead) || kept.Contains(PutList) || retainedTail.Contains(PutList)
            || !matchedCase.Contains(GetTail) || matchedCase.Contains(PutList) || !rebuiltCase.Contains(PutList))
        {
            throw new InvalidOperationException(WrongLayout);
        }

        var image = BeamModule.Prepare(bytes, new BeamDependencySelection(["lists"]));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term label = Term.List(Term.I(107), Term.I(101), Term.I(121));
            Term reversedLabel = Term.List(Term.I(121), Term.I(101), Term.I(107));
            Term first = Term.Tuple(Term.A("head"), Term.I(11));
            Term second = Term.A("rest");
            Term tail = Term.List(second);
            Term reversed = Term.List(second, first);
            Term original = Term.Tuple(label, Term.List(first, second));
            Term guardFailure = Term.Tuple(label, Term.List(second, first));
            if (!Term.Tuple(reversedLabel, reversed).Equals(await image.Invoke(context, "keep", original))
                || !Term.Tuple(reversedLabel, reversed, tail).Equals(await image.Invoke(context, "live_tail", original))
                || !guardFailure.Equals(await image.Invoke(context, "keep", guardFailure)))
            {
                throw new InvalidOperationException(WrongValue);
            }

            Term key = Term.A("case_value");
            Term matched = Term.List(first);
            Term tagged = Term.Tuple(Term.A("ok"), Term.List(matched));
            await image.Invoke(
                context,
                "seed",
                key,
                tagged
            );
            if (!matched.Equals(await image.Invoke(context, "matched_case", key)))
            {
                throw new InvalidOperationException(WrongValue);
            }

            await image.Invoke(
                context,
                "seed",
                key,
                tagged
            );
            if (!Term.List(Term.Tuple(Term.A("changed"), first)).Equals(await image.Invoke(context, "rebuilt_case", key)))
            {
                throw new InvalidOperationException(WrongValue);
            }

            await image.Invoke(
                context,
                "seed",
                key,
                Term.Tuple(Term.A("ok"), Term.List(Term.List(first, second)))
            );
            if (!Nil.Value.Equals(await image.Invoke(context, "matched_case", key)))
            {
                throw new InvalidOperationException(WrongValue);
            }

            return Nil.Value;
        });
    }
}
