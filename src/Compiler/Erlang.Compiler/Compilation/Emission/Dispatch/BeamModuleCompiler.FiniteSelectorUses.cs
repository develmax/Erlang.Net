using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private const int MaximumFoldedAtomCharacters = 255;

        internal bool TryEmitFiniteSelectorUse(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null)
            {
                return false;
            }

            if (function.Clauses.Count > 1 && function.Arity == 1
                && function.Clauses.Any(row => row.Body is Expr.Call { Function: AutoImportNames.ListToAtom })
                && ReadLiteralSelectorRows(function) is { } rows)
            {
                owner.EmitLiteralDispatch(rows, location, functionInfo: owner.nextLabel - 2);

                return true;
            }

            if (function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Sequence { Items: [var item, Expr.Call tail] }
                } clause] || !HasUnconditionalParameters(clause)
                || !TryResolveOrdinaryCallTarget(tail, out var module))
            {
                return false;
            }

            string? binding = null;
            Expr.Call? effect = null;
            Expr.Call select;
            if (item is Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call producer }
                && !IsWildcard(bound) && clause.Patterns.Cast<Erlang.Pattern.Variable>().All(input => input.Name != bound.Name))
            {
                binding = bound.Name;
                select = producer;
            }
            else if (item is Expr.Call
            {
                DynamicRemote: false, Function: AutoImportNames.Put, Arguments: [Expr.Literal, Expr.Call value]
            } put && owner.ResolvesErlangBif(put))
            {
                effect = put;
                select = value;
            }
            else
            {
                return false;
            }

            if (select is not { Module: null, DynamicRemote: false, Arguments: [Expr.Literal { Value: Atom key }] }
                || ReadEntryCall(select, []) is not { Module: null } call
                || owner.IsDeclaredNative((select.Function, 1)) || owner.OnLoadFunction is not null
                || !localFunctions.TryGetValue((select.Function, 1), out var definition)
                || ReadLiteralSelectorRows(definition) is not { } table
                || table.FirstOrDefault(row => ((Erlang.Pattern.Literal)row.Patterns[0]).Value.Equals(key))?.Body
                    is not Expr.Literal { Value: Atom selected }
                || effect is not null && !((Expr.Literal)effect.Arguments[0]).Value.Equals(selected))
            {
                return false;
            }

            var known = new Dictionary<string, Term>(StringComparer.Ordinal);
            if (binding is not null)
            {
                known.Add(binding, selected);
            }

            var values = new List<(int Destination, Term Value)>();
            foreach (var argument in tail.Arguments)
            {
                if (!AttributeLiteral.TryNormalizeConstant(argument, out Term constant, known))
                {
                    return false;
                }

                values.Add((values.Count, constant));
            }

            // The call itself remains observable. Substitute its successful
            // singleton result only into closed constructors after the call.
            EmitEntryCallWithEmptyFrame(call, []);
            var previous = CallLocation(select, location);
            if (effect is not null)
            {
                owner.EmitConstant(selected, 1);
                previous = EmitBranchCall(effect with { Module = ErlangModuleNames.Module }, previous);
            }

            owner.EmitOrderedTailMoves([], values);
            EmitRetiredBranch(tail with { Module = module }, 0, previous);

            return true;
        }

        private Clause[]? ReadLiteralSelectorRows(FunctionDefinition function)
        {
            var rows = new List<Clause>();
            var keys = new HashSet<Atom>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] } || !keys.Add(key))
                {
                    return null;
                }

                if (row.Body is Expr.Literal { Value: Atom })
                {
                    rows.Add(row);
                    continue;
                }

                if (row.Body is not Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.ListToAtom, Arguments: [var input]
                    } conversion || !owner.ResolvesErlangBif(conversion) || !TryFoldSourceConstant(input, out var characters))
                {
                    return null;
                }

                var spelling = new System.Text.StringBuilder();
                int count = 0;
                while (characters is Cons { Head: Integer point } cell)
                {
                    if (++count > MaximumFoldedAtomCharacters || point.Value < 0
                        || point.Value > ProperListEntryFacts.MaximumAtomCharacter || !System.Text.Rune.IsValid((int)point.Value))
                    {
                        return null;
                    }

                    spelling.Append(char.ConvertFromUtf32((int)point.Value));
                    characters = cell.Tail;
                }

                if (characters is not Nil)
                {
                    return null;
                }

                rows.Add(row with { Body = new Expr.Literal(Term.A(spelling.ToString())) });
            }

            return rows.ToArray();
        }

        private (EntryCall Call, Atom Tag, Atom Other)? ReadGuardedBooleanLookup(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Patterns: [], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable bound]
                            }],
                            Guard: Expr.Call { Function: AutoImportNames.IsBoolean, Arguments: [Expr.Variable value] } test,
                            Body: Expr.Variable result
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable],
                            Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } other }
                        }
                        ]
                    }
                }] || IsWildcard(bound) || value.Name != bound.Name || result.Name != bound.Name
                || !owner.ResolvesErlangBif(test) || ReadEntryCall(read, []) is not { } lookup)
            {
                return null;
            }

            return (lookup, tag, other);
        }

        private bool TryEmitBooleanLookupBranches(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null)
            {
                return false;
            }

            if (ReadGuardedBooleanLookup(function) is { } lookup)
            {
                int fallback = Label();
                EmitEntryCallWithEmptyFrame(lookup.Call, []);
                EmitDetailRecordTest(
                    0,
                    2,
                    lookup.Tag,
                    fallback
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.Op(IsBoolean, LabelTag, fallback);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
                Mark(fallback);
                owner.EmitConstant(lookup.Other, 0);
                owner.EmitFrameReturn(0);

                return true;
            }

            // The case failure is unreachable only when both return paths
            // of the local selector have a boolean proof.
            if (function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Case { Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } test } choice
                } clause] || !HasUnconditionalParameters(clause)
                || owner.IsDeclaredNative((test.Function, 0)) || !localFunctions.TryGetValue((test.Function, 0), out var definition)
                || ReadGuardedBooleanLookup(definition) is null || !ReadBooleanBranches(choice, out var yes, out var no)
                || !TryFoldSourceConstant(yes, out var positive) || no is not Expr.Sequence
                {
                    Items: [Expr.Call { Arguments: [.., Expr.Tuple { Items: [var label, ..] } product] } effect, var result]
                } || !TryResolveOrdinaryCallTarget(effect, out var module) || !TryFoldSourceConstant(result, out var negative)
                || !TryFoldSourceConstant(label, out var tag))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int prefix = effect.Arguments.Count - 1;
            if (prefix >= inputs.Length || inputs.Any(IsWildcard)
                || !MatchesVariables(effect.Arguments.SkipLast(1).ToArray(), inputs[..prefix])
                || !MatchesVariables(product.Items.Skip(1).ToArray(), inputs[prefix..]))
            {
                return false;
            }

            int alternate = Label();
            EmitBranchFrame(inputs.Length, 0);
            var previous = EmitBranchCall(test, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, alternate);
            owner.EmitConstant(positive, 0);
            owner.EmitFrameReturn(inputs.Length);
            Mark(alternate);
            EmitOwnedRecordHeap(product.Items.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, product.Items.Count, prefix);
            owner.LiteralOperand(tag);
            for (int index = prefix; index < inputs.Length; index++)
            {
                owner.Operand(YRegisterTag, inputs.Length - index - 1);
            }

            for (int index = prefix - 1; index >= 0; index--)
            {
                ReloadOutgoingY(inputs.Length - index - 1, index);
            }

            EmitRangeTrim(inputs.Length, 0);
            EmitBranchCall(effect with { Module = module }, previous);
            owner.EmitConstant(negative, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
