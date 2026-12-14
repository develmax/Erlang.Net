using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SingleListResult(Expr.Call Convert, Expr.Call Finish);

        private SingleListResult? ReadSingleListResult(
            Expr binding,
            Expr result,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable list,
            Erlang.Pattern.Variable tail,
            HashSet<string> bound
        )
        {
            if (binding is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable packed,
                    Value: Expr.Case
                    {
                        Value: Expr.Variable test, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: null }],
                            Body: Expr.Variable selected
                        },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Call convert }]
                    }
                }
                || IsWildcard(item) || bound.Contains(item.Name) || selected.Name != item.Name || test.Name != list.Name
                || !IsWildcard(ignored) || IsWildcard(packed) || bound.Contains(packed.Name) || packed.Name == item.Name
                || !MatchesVariables(convert.Arguments, list) || !TryResolveOrdinaryCallTarget(convert, out _)
                || result is not Expr.Call { Arguments: [Expr.List { Items: var heads, Tail: Expr.Variable suffix }] } finish
                || !MatchesVariables(heads, key, packed) || suffix.Name != tail.Name || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return null;
            }

            return new(convert, finish);
        }

        private void EmitSingleListResult(SingleListResult plan, int frame, BeamSourceLocation previous)
        {
            int pack = Label();
            int done = Label();
            int key = frame - 1;
            int list = key - 1;
            int tail = list - 1;
            SaveOutgoingX(0, tail);
            owner.Op(IsNonemptyList, LabelTag, pack);
            owner.Operand(YRegisterTag, list);
            owner.Op(GetList, YRegisterTag, list);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitColumnComparison(
                1,
                Nil.Value,
                done,
                ExactNotEqualTest
            );
            Mark(pack);
            Load(list);
            owner.EmitSlotKills([list]);
            var at = EmitBranchCall(plan.Convert, previous);

            Mark(done);
            EmitOwnedRecordHeap(ConsHeapWords * 2, 1);
            EmitWithSavedTail(0, tail, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, key), 0, 0);
            EmitRetiredBranch(plan.Finish, frame, at);
        }

        // After the initial record check all fields are pure projections.
        // Keep the complete record in one slot and extract fields just
        // before their uses.
        private bool TryEmitMeasuredRecordColumns(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity >= FirstReservedXRegister - 2
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable input, _, ..] parameters,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: var shape, Value: Expr.Call fetch } match,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable list,
                                Value: Expr.Call { Arguments: [Expr.Variable from, Expr.Variable source] } split
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable portion,
                                Value: Expr.Call { Arguments: [Expr.Variable start, Expr.Variable data] } select
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable count, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                    Left: Expr.Call length, Right: Expr.Literal { Value: Integer offset }
                                } arithmetic
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable expanded, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable first, ..]
                                } expand
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable tail,
                                Value: Expr.Call { Arguments: [Expr.Variable defs, Expr.Variable generated, Expr.Variable baseIndex] } apply
                            },
                        var binding, var result]
                        }
                    }]
                || !IndependentVariables(parameters) || parameters.Any(IsWildcard)
                || ReadEventRecord(shape) is not { Alias: null } record
                || !MatchesVariables(fetch.Arguments, key) || !TryResolveOrdinaryCallTarget(fetch, out _)
                || !record.Fields.TryGetValue(from.Name, out int sourceField) || source.Name != input.Name
                || !record.Fields.TryGetValue(start.Name, out int startField) || data.Name != list.Name
                || !record.Fields.TryGetValue(defs.Name, out int defaultField) || generated.Name != expanded.Name
                || !IsUnaryBif(length, AutoImportNames.Length, portion) || first.Name != count.Name || baseIndex.Name != count.Name
                || expand.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(split, out _) || !TryResolveOrdinaryCallTarget(select, out _)
                || !TryResolveOrdinaryCallTarget(expand, out _) || !TryResolveOrdinaryCallTarget(apply, out _))
            {
                return false;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] names = [.. inputs, list, portion, count, expanded, tail];
            if (!DistinctBindings(names))
            {
                return false;
            }

            var bound = names.Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            if (record.Fields.Keys.Any(name => !bound.Add(name)) || ReadSingleListResult(
                binding,
                result,
                key,
                list,
                tail,
                bound
            ) is not { } finish)
            {
                return false;
            }

            int frame = function.Arity + 2;
            int cursor = frame - 2;
            var reads = new SortedDictionary<int, int>();
            var loads = new SortedDictionary<int, int>();
            for (int i = 1; i < expand.Arguments.Count; i++)
            {
                if (expand.Arguments[i] is not Expr.Variable arg)
                {
                    return false;
                }

                if (record.Fields.TryGetValue(arg.Name, out int field))
                {
                    if (!reads.TryAdd(field, i))
                    {
                        return false;
                    }
                }
                else
                {
                    int parameter = Array.FindIndex(inputs, value => value.Name == arg.Name);
                    if (parameter < 2 || !loads.TryAdd(frame - 1 - parameter, i))
                    {
                        return false;
                    }
                }
            }

            if (loads.Count != function.Arity - 2)
            {
                return false;
            }

            int invalid = Label();
            EmitBranchFrame(function.Arity, 2);
            var at = EmitBranchCall(fetch, location);
            SaveOutgoingX(0, 1);
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                invalid
            );
            owner.EmitTuplePart(0, sourceField, 0);
            Load(cursor, 1);
            owner.EmitSlotKills([cursor]);
            at = EmitBranchCall(split, at);
            EmitSavedRecordField(1, startField, 1);
            SaveOutgoingX(0, cursor);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(select, at);
            owner.EmitCallLine(length, at);
            at = CallLocation(length, at);
            EmitUnaryGc(length.Function, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref at);
            EmitCheckedArithmetic(arithmetic.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(offset);
            owner.Operand(YRegisterTag, 0);

            foreach (var (field, destination) in reads)
            {
                EmitSavedRecordField(1, field, destination);
            }
            foreach (var (slot, destination) in loads)
            {
                Load(slot, destination);
            }
            owner.EmitSlotKills(loads.Keys.ToArray());
            Load(0);
            at = EmitBranchCall(expand, at);
            EmitSavedRecordField(1, defaultField, 1);
            Load(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFrameInitialization(0, 2);
            at = EmitBranchCall(apply, at);
            EmitSingleListResult(finish, frame, at);
            EmitColumnMatchFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
