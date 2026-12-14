using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StackReduction(
            Expr.Match? Pop,
            Expr.Match Read,
            Erlang.Pattern.Variable[] Values,
            Expr? Result,
            Expr.Call Target,
            Atom? Key
        );

        private StackReduction? ReadStackReduction(Clause row)
        {
            if (row.Guard is not null || row.Patterns is not [
                Erlang.Pattern.Variable state, var tag, Erlang.Pattern.Variable states, Erlang.Pattern.Variable data,
                Erlang.Pattern.Variable token, Erlang.Pattern.Variable stream, Erlang.Pattern.Variable scanner]
                || row.Body is not Expr.Sequence
                {
                    Items: [.., Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable output,
                        Value: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.List { Items: { Count: > 0 } vars, Tail: Erlang.Pattern.Variable rest },
                                Value: Expr.Variable incoming
                            } read, var action
                    ]
                        }
                    }, Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Call head, var category, Expr.Variable stack, Expr.Variable result, Expr.Variable t,
                        Expr.Variable ts, Expr.Variable s]
                    } target]
                } body
                || body.Items.Count > 3 || !HasOrdinaryClosedTryTarget(target)
                || incoming.Name != data.Name || result.Name != output.Name || t.Name != token.Name
                || ts.Name != stream.Name || s.Name != scanner.Name || !owner.ResolvesErlangBif(head)
                || vars.Count >= FirstReservedXRegister - ReductionArgumentCount || vars.Any(v => v is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var bindings = new List<Erlang.Pattern.Variable> { state, states, data, token, stream, scanner, output };
            Atom? key = null;
            if (tag is Erlang.Pattern.Variable name && category is Expr.Variable arg && arg.Name == name.Name)
            {
                bindings.Add(name);
            }
            else if (tag is Erlang.Pattern.Literal { Value: Atom test } && category is Expr.Literal literal && test.Equals(literal.Value))
            {
                key = test;
            }
            else
            {
                return null;
            }

            Expr.Match? pop = null;
            var cursor = states;
            if (body.Items.Count == 3)
            {
                if (body.Items[0] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.List
                        {
                            Items: var prefix,
                            Tail: Erlang.Pattern.Variable after
                        }, Value: Expr.Variable from
                    } drop
                    || from.Name != states.Name || prefix.Count + 1 != vars.Count || !prefix.All(IsWildcard))
                {
                    return null;
                }

                cursor = after;
                pop = drop;
                bindings.Add(after);
            }
            else if (vars.Count != 1)
            {
                return null;
            }

            if (stack.Name != cursor.Name || !IsUnaryBif(head, AutoImportNames.Hd, cursor))
            {
                return null;
            }

            var items = vars.Cast<Erlang.Pattern.Variable>().ToArray();
            bindings.AddRange(items);
            bindings.Add(rest);
            if (!DistinctBindings(bindings.Where(v => !IsWildcard(v)).ToArray()))
            {
                return null;
            }

            if (action is Expr.Variable same && same.Name == data.Name)
            {
                return new(
                    pop,
                    read,
                    items,
                    null,
                    target,
                    key
                );
            }

            if (action is not Expr.List { Items: [Expr.Block { Body: var expression }], Tail: Expr.Variable suffix }
                || suffix.Name != rest.Name || IsWildcard(rest) || items.Any(v => IsWildcard(v)))
            {
                return null;
            }

            return new(
                pop,
                read,
                items,
                expression,
                target,
                key
            );
        }

        private const int ReductionArgumentCount = 7;

        private bool TryEmitStackReduction(FunctionDefinition function)
        {
            if (TryEmitMixedStackTable(function))
            {
                return true;
            }

            if (function.Arity != ReductionArgumentCount || !CanUseEntryTypeFacts() || recursiveClosure is not null
                || function.Clauses.Count == 0 || ReadStackReduction(function.Clauses[^1]) is not { Key: null } last)
            {
                return false;
            }

            var signature = (function.Name, function.Arity);
            var facts = owner.layoutProbeSource ?? owner;
            bool inputs = facts.HasProperListEntryFact(signature, 2) && facts.HasProperListEntryFact(signature, 3);
            if (!inputs)
            {
                return false;
            }

            bool states = facts.HasNonemptyListEntryFact(signature, 2);
            bool values = facts.HasNonemptyListEntryFact(signature, 3);
            StackReduction? initial = null;
            Action? shifts = null;
            if (function.Clauses.Count > 1)
            {
                shifts = ReadForwardedShiftPrefix(function);
                if (shifts is null && function.Clauses.Count > 2)
                {
                    return TryEmitStackAlternatives(
                        function,
                        last,
                        states,
                        values
                    );
                }

                if (shifts is null)
                {
                    if (function.Clauses.Count != 2 || ReadStackReduction(function.Clauses[0]) is not { Key: not null } first
                        || first.Values.Length != 1 || last.Values.Length != 1 || first.Read.SourceLine != last.Read.SourceLine
                        || first.Read.PreprocessorFile != last.Read.PreprocessorFile)
                    {
                        return false;
                    }

                    initial = first;
                }
            }

            var end = PlanStackAction(last, states, values);
            var begin = initial is null ? null : PlanStackAction(initial, states, values);
            if (end is null || initial is not null && begin is null)
            {
                return false;
            }

            shifts?.Invoke();
            int next = initial is null ? 0 : Label();
            int size = last.Values.Length;
            int mismatch = size == 1 && values ? 0 : Label();
            int empty = size > 1 && (size > 2 || !states) ? Label() : 0;
            if (initial is not null)
            {
                owner.EmitAtomTest(1, initial.Key!.Name, next);
                begin!(mismatch);
                Mark(next);
            }

            for (int i = 0; i < size - 1; i++)
            {
                int input = i == 0 ? 2 : 0;
                if (i != 0 || !states)
                {
                    owner.EmitNonemptyList(input, empty);
                }

                owner.Op(GetTail, XRegisterTag, input);
                owner.Operand(XRegisterTag, 0);
            }

            end(mismatch);
            if (mismatch != 0)
            {
                EmitColumnMatchFailure(
                    mismatch,
                    last.Read,
                    size == 1 ? AtomTag : XRegisterTag,
                    size == 1 ? NilAtomIndex : 3
                );
            }

            if (empty != 0)
            {
                EmitColumnMatchFailure(
                    empty,
                    last.Pop!,
                    size == 2 ? AtomTag : XRegisterTag,
                    size == 2 ? NilAtomIndex : 2
                );
            }

            return true;
        }
    }
}
