using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamCallConstructionProbe;

namespace Erlang.Tests;

internal static class BeamDiscardedLexicalListChecks
{
    internal const string TestName = "compiler/beam/outlines-discarded-list-item-blocks-with-lexical-bindings";
    private const string Failure = "A discarded list helper must keep its lexical effects before the next item.";

    internal static async Task Run()
    {
        const string source = """
            -module(discarded_lexical_list).
            -export([walk/2, walk_tuple/3, record/1]).
            walk(First, Second) ->
                _ = [begin
                         Prepared = probe:prepare(Item),
                         _ = if is_atom(Prepared) -> probe:atom(Prepared);
                                true -> probe:other(Prepared)
                             end,
                         probe:first(Prepared)
                     end || Item <- First],
                _ = [begin
                         Prepared = probe:prepare(Item),
                         _ = if is_atom(Prepared) -> probe:atom(Prepared);
                                true -> probe:other(Prepared)
                             end,
                         probe:second(Prepared)
                     end || Item <- Second],
                ok.

            walk_tuple(Items, Key, Callback) ->
                _ = [begin
                         Previous = erlang:get(Key),
                         Callback(Previous, Name)
                     end || {Name, keep} <- Items],
                ok.

            record(Items) ->
                erlang:erase(history),
                walk_tuple(Items, history, fun record_item/2),
                erlang:get(history).

            record_item(Previous, Name) ->
                erlang:put(history, {Name, Previous}).
            """;
        byte[] bytes = CodeGeneration.CompileBeamModule(source, "discarded_lexical_list.erl");
        var code = new BeamCallConstructionProbe(bytes);
        if (!HasEffectLoop("-walk/2-lc$^0/1-0-", "first") || !HasEffectLoop("-walk/2-lc$^1/1-1-", "second"))
        {
            throw new InvalidOperationException(Failure);
        }

        object[] tupleHelper = code.Body("-walk_tuple/3-lc$^0/1-0-");
        int read = Array.FindIndex(tupleHelper, instruction => Opcode(instruction) is ExternalCall or BifOne
            && code.UsesImport(
                instruction,
                1,
                "erlang",
                "get",
                1
            ));
        int callback = Array.FindIndex(tupleHelper, instruction => Opcode(instruction) is CallFun or CallFunTyped);
        if (read < 0 || callback <= read || tupleHelper.Any(instruction => Opcode(instruction) == PutList)
            || !tupleHelper.Skip(callback + 1).Any(instruction => Opcode(instruction) is TailLocalCall or TailLocalCallWithFrame))
        {
            throw new InvalidOperationException(Failure);
        }

        var image = BeamModule.Prepare(bytes);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term valid = Term.A("keep");
            Term first = Term.A("first");
            Term second = Term.A("second");
            Term items = Term.List(
                Term.Tuple(first, valid),
                Term.Tuple(Term.A("skip"), Term.A("other")),
                Term.A("malformed"),
                Term.Tuple(second, valid)
            );
            Term expected = Term.Tuple(second, Term.Tuple(first, Term.A("undefined")));
            if (!expected.Equals(await image.Invoke(context, "record", items)))
            {
                throw new InvalidOperationException(Failure);
            }

            return Nil.Value;
        });

        bool HasEffectLoop(string helper, string finish)
        {
            object[] body = code.Body(helper);
            int prepare = code.CallIndex(
                body,
                "probe",
                "prepare",
                1
            );
            int finishIndex = code.CallIndex(
                body,
                "probe",
                finish,
                1
            );

            return prepare >= 0 && finishIndex > prepare && body.Any(instruction => Opcode(instruction) == IsAtom)
                && body.Skip(finishIndex + 1).Any(instruction => Opcode(instruction) is TailLocalCall or TailLocalCallWithFrame)
                && !body.Any(instruction => Opcode(instruction) == PutList);
        }
    }
}
