using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamDynamicRemoteListGeneratorChecks
{
    internal const string TestName = "compiler/beam/lifts-a-list-helper-after-one-dynamic-remote-producer";
    private const string Source = """
        -module(beam_dynamic_remote_list_generator).
        -export([run/3, protected/2, siblings/3, unknown/1, ordered/1, mismatch/1, guarded/2]).

        siblings(Module, Source, Limit) ->
            Cells = [begin
                         Pair = {Value, Module},
                         [Key|Pair]
                     end || {Key, Value} <- Module:hd(Source)],
            Numbers = [Cell || [N|_] = Cell <- Cells, is_integer(N)],
            Selected = [Cell || Cell = [N|_] <- Numbers, N >= Limit],
            [{Pair, Key} || [Key|Pair] <- Selected].

        ordered(Source) ->
            Rows = [{Item, marker} || Item <- Source],
            [{Y, X} || {X, Y} <- lists:reverse(lists:sort(Rows))].

        mismatch(Source) ->
            Rows = [{Item, marker, extra} || Item <- Source],
            [{Y, X} || {X, Y} <- Rows].

        guarded(Source, Limit) when is_integer(Limit) ->
            Cells = [[N|item] || N <- Source],
            [Row || [X|_] = Row <- Cells, X >= Limit].

        unknown(Source) ->
            Cells = [Value || Value <- Source],
            [Cell || [Head|_] = Cell <- Cells, is_integer(Head)].

        run(Module, Source, Tag) ->
            [{Tag, Value} || {ok, Value} <- Module:hd(Source)].

        protected(Module, Source) ->
            try [Value || {ok, Value} <- Module:hd(Source)]
            catch error:_ -> caught
            end.
        """;

    internal static async Task Run()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, "beam_dynamic_remote_list_generator.erl");
        var generated = ((IEnumerable)Property(Code(image), "Functions")).Cast<object>()
            .Select(item => ((string)Property(item, "Name"), (int)Property(item, "Arity"))).ToHashSet();
        if (!generated.Contains(("-run/3-lc$^0/1-0-", 2))
            || generated.Contains(("-protected/2-lc$^0/1-0-", 1)))
        {
            throw new InvalidOperationException("The dynamic producer must stay in its original unprotected parent.");
        }

        if (!generated.Contains(("-siblings/3-lc$^0/1-0-", 2))
            || !generated.Contains(("-siblings/3-lc$^1/1-1-", 1))
            || !generated.Contains(("-siblings/3-lc$^2/1-2-", 2))
            || !generated.Contains(("-siblings/3-lc$^3/1-3-", 1)))
        {
            throw new InvalidOperationException("Each sibling must receive its own generator helper and only its free variables.");
        }

        object code = Code(image);
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        byte[] filter = Opcodes("-siblings/3-lc$^1/1-1-");
        byte[] pairs = Opcodes("-siblings/3-lc$^3/1-3-");
        if (filter.Count(op => op == IsNonemptyList) != 1 || !filter.Contains(GetHead)
            || Array.IndexOf(filter, Allocate) <= Array.IndexOf(filter, GetHead)
            || pairs.Count(op => op == GetList) != 2 || pairs.Count(op => op == IsNonemptyList) != 1)
        {
            throw new InvalidOperationException("Only a producer of cons cells can discharge the inner list test.");
        }

        byte[] ordered = Opcodes("-ordered/1-lc$^1/1-1-");
        if (ordered.Contains(TestArity) || ordered.Contains(IsTuple)
            || !Opcodes("-mismatch/1-lc$^1/1-1-").Contains(TestArity)
            || !HasTypedLimit("-guarded/2-lc$^1/1-1-") || HasTypedLimit("-siblings/3-lc$^2/1-2-"))
        {
            throw new InvalidOperationException("Generator proofs require a matching tuple arity and a dominating integer guard.");
        }

        bool HasTypedLimit(string name)
        {
            object comparison = Body(name).Single(item => (byte)Property(Property(item, "Definition"), "Opcode") == IsGreaterOrEqual);
            object limit = ((IEnumerable)Property(comparison, "Operands")).Cast<object>().Last();

            return limit.GetType().GetProperty("TypeIndex")!.GetValue(limit) is int;
        }

        byte[] Opcodes(string name) => Body(name).Select(item => (byte)Property(Property(item, "Definition"), "Opcode")).ToArray();

        object[] Body(string name)
        {
            object function = ((IEnumerable)Property(code, "Functions")).Cast<object>()
                .Single(item => (string)Property(item, "Name") == name);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return instructions[start..end];
        }

        var module = BeamModule.Prepare(image, new BeamDependencySelection([ErlangModuleNames.Module]));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term erlang = Term.A(ErlangModuleNames.Module);
            Term first = Term.I(1);
            Term second = Term.I(2);
            Term ok = Term.A("ok");
            Term tag = Term.A("tag");
            Term other = Term.A("other");
            Term inputs = Term.List(
                Term.Tuple(second, tag),
                other,
                Term.Tuple(first, ok),
                Term.Tuple(other, tag),
                Term.Tuple(second, ok)
            );
            Term selected = Term.List(
                Term.Tuple(Term.Tuple(tag, erlang), second),
                Term.Tuple(Term.Tuple(ok, erlang), second)
            );
            if (!selected.Equals(await module.Invoke(context, "siblings", [erlang, Term.List(inputs), second])))
            {
                throw new InvalidOperationException("Sibling generators changed alias matching, filtering, captures or source order.");
            }

            Term cell = new Cons(first, other);
            if (!Term.List(cell).Equals(await module.Invoke(context, "unknown", [Term.List(other, cell, Nil.Value)])))
            {
                throw new InvalidOperationException("A list with unknown elements must still skip non-cons rows.");
            }

            if (!Nil.Value.Equals(await module.Invoke(context, "mismatch", [Term.List(first, second)]))
                || !Term.List(new Cons(second, Term.A("item"))).Equals(
                    await module.Invoke(context, "guarded", [Term.List(first, second), second])))
            {
                throw new InvalidOperationException("Mismatched tuple rows must be skipped and the captured threshold retained.");
            }

            Term rows = Term.List(Term.Tuple(ok, first), other, Term.Tuple(ok, second));
            Term expected = Term.List(Term.Tuple(tag, first), Term.Tuple(tag, second));
            if (!expected.Equals(await module.Invoke(context, "run", [erlang, Term.List(rows), tag]))
                || !Nil.Value.Equals(await module.Invoke(context, "run", [erlang, Term.List(Nil.Value), tag]))
                || !Term.A("caught").Equals(await module.Invoke(context, "protected", [erlang, Nil.Value])))
            {
                throw new InvalidOperationException("The generator changed row selection, order, or protected failure.");
            }

            try
            {
                await module.Invoke(context, "run", [erlang, Nil.Value, tag]);
                throw new InvalidOperationException("The producer must retain its badarg.");
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A("badarg")))
            {
            }

            try
            {
                Term malformed = new Cons(Term.Tuple(ok, first), other);
                await module.Invoke(context, "run", [erlang, Term.List(malformed), tag]);
                throw new InvalidOperationException("The helper must retain the improper generator error.");
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.Tuple(Term.A("bad_generator"), other)))
            {
                return Nil.Value;
            }
        });
    }
}
