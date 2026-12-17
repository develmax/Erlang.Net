namespace Erlang.Tests;

internal static class BeamProperListEntryChecks
{
    internal const string TestName = "compiler/beam/inherits-proper-list-entry-facts-through-recursion";

    internal static async Task Run()
    {
        const string original = """
            -module(proper_list_scc_probe).
            -export([parse/1, open/2, escape/1, remote/0, flatten/1, foreign/1, list_result/1, difference/2]).
            parse(Tokens) -> step(Tokens, []).
            step([{push, V} | Rest], Stack) -> step(Rest, [V | Stack]);
            step([pop | Rest], Stack) -> step(Rest, pop(known, Stack));
            step([], Stack) -> Stack.
            pop(_, Stack) -> [_ | Tail] = Stack, Tail.
            open(Tokens, Stack) -> open_step(Tokens, Stack).
            open_step([pop | Rest], Stack) -> open_step(Rest, open_pop(known, Stack));
            open_step([], Stack) -> Stack.
            open_pop(_, Stack) -> [_ | Tail] = Stack, Tail.
            escape(call) -> escaped(known, []);
            escape(reference) -> fun escaped/2.
            escaped(_, Stack) -> [_ | Tail] = Stack, Tail.
            remote() -> remote_pop(known, other:tl([value])).
            remote_pop(_, Stack) -> [_ | Tail] = Stack, Tail.
            flatten(Nested) -> flattened(known, lists:flatten(Nested)).
            flattened(_, Stack) -> [_ | Tail] = Stack, Tail.
            foreign(Nested) -> foreign_list(known, other:flatten(Nested)).
            foreign_list(_, Stack) -> [_ | Tail] = Stack, Tail.
            list_result(Items) -> completion(known, [X || X <- Items]).
            completion(_, Stack) -> [_ | Tail] = Stack, Tail.
            difference(L, R) -> remaining(known, lists:subtract(L, R)).
            remaining(_, Stack) -> [_ | Tail] = Stack, Tail.
            """;
        const string file = "proper_list_scc_probe.erl";
        BeamCompilerOracle.CompileAndCompare(original, file);

        const string source = """
            -module(beam_proper_list_entry).
            -export([probe/0, parse/1, open/2, escape/1, remote/0, flatten/1, foreign/1, list_result/1, difference/2]).

            parse(Tokens) -> step(Tokens, []).
            step([{push, V} | Rest], Stack) -> step(Rest, [V | Stack]);
            step([pop | Rest], Stack) -> step(Rest, pop(known, Stack));
            step([], Stack) -> Stack.
            pop(_, Stack) -> [_ | Tail] = Stack, Tail.
            open(Tokens, Stack) -> open_step(Tokens, Stack).
            open_step([pop | Rest], Stack) -> open_step(Rest, open_pop(known, Stack));
            open_step([], Stack) -> Stack.
            open_pop(_, Stack) -> [_ | Tail] = Stack, Tail.
            escape(call) -> escaped(known, []);
            escape(reference) -> fun escaped/2.
            escaped(_, Stack) -> [_ | Tail] = Stack, Tail.
            remote() -> remote_pop(known, other:tl([value])).
            remote_pop(_, Stack) -> [_ | Tail] = Stack, Tail.
            flatten(Nested) -> flattened(known, lists:flatten(Nested)).
            flattened(_, Stack) -> [_ | Tail] = Stack, Tail.
            foreign(Nested) -> foreign_list(known, other:flatten(Nested)).
            foreign_list(_, Stack) -> [_ | Tail] = Stack, Tail.
            list_result(Items) -> completion(known, [X || X <- Items]).
            completion(_, Stack) -> [_ | Tail] = Stack, Tail.
            difference(L, R) -> remaining(known, lists:subtract(L, R)).
            remaining(_, Stack) -> [_ | Tail] = Stack, Tail.

            probe() ->
                [a] = parse([{push,a},{push,b},pop]), [] = parse([]),
                {'EXIT',{{badmatch,[]},_}} = (catch parse([pop])),
                tail = open([pop],[a|tail]), {'EXIT',{{badmatch,not_a_list},_}} = (catch open([pop],not_a_list)),
                F = escape(reference), t = F(known,[h|t]),
                {'EXIT',{{badmatch,[]},_}} = (catch escape(call)),
                [b] = list_result([a,b]), [b] = flatten([[a],[b]]), [c] = difference([a,b,c],[a]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_proper_list_entry",
            source,
            "ae4654865271ab5c8ad8f23b5ffbd53a1eb2a2b8cc90569252492c9079cea5af",
            "lists",
            "other"
        );
    }
}
