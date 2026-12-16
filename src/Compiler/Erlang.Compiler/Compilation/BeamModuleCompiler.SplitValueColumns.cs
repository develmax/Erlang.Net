using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsReversedPairOrAtom(Expr.Call split)
        {
            if (!HasOrdinaryClosedTryTarget(split))
            {
                return false;
            }

            var target = localFunctions[(split.Function, split.Arguments.Count)];
            bool pair = false;
            foreach (var row in target.Clauses)
            {
                switch (row.Body)
                {
                    case Expr.Literal { Value: Atom }:
                        break;
                    case Expr.Tuple { Items: [Expr.Call reverse, _] } when IsListReverse(reverse):
                        pair = true;
                        break;
                    case Expr.Call recur when recur.Function == target.Name && recur.Arguments.Count == target.Arity && HasOrdinaryClosedTryTarget(recur):
                        break;
                    default:
                        return false;
                }
            }

            return pair;
        }

        private sealed record ConvertedPairColumn(
            Expr.Call Convert,
            Term? First,
            Term? Second,
            SortedDictionary<long, Term> Keys,
            Expr.Case Select,
            Term Tag
        );

        private ConvertedPairColumn? ReadConvertedPairColumn(
            Expr expression,
            Erlang.Pattern.Variable[] reserved,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable[] retained
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call convert },
                    Expr.Case { Value: Expr.Variable selected } decision
                ]
                }
                || !DistinctBindings([.. reserved, converted]) || selected.Name != key.Name || decision.Clauses.Count < 2
                || !ReadConstantPair(
                    convert,
                    value,
                    out var first,
                    out var second
                ))
            {
                return null;
            }

            var keys = new SortedDictionary<long, Term>();
            Term? common = null;
            foreach (var arm in decision.Clauses)
            {
                if (arm.Guard is not null || arm.Patterns is not [var closed]
                    || ReadClosedListPattern(closed) is not Cons { Head: Integer head } list
                    || TermOrderLowerBound(head) is not long index || !keys.TryAdd(index, list.Tail)
                    || (arm.Body is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : arm.Body)
                        is not Expr.Tuple { Items: [Expr.Literal tag, ..] } tuple
                    || !MatchesVariables(tuple.Items.Skip(1).ToArray(), [converted, .. retained])
                    || common is not null && !common.Equals(tag.Value))
                {
                    return null;
                }

                common = tag.Value;
            }

            return new ConvertedPairColumn(
                convert,
                first,
                second,
                keys,
                decision,
                common!
            );
        }

        private bool TryEmitSplitValueColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, ..], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: var shape, Value: Expr.Variable source } test,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable payload, var seed] } split,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                                Body: var result
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: var reject }
                            ]
                        }
                    ]
                    }
                } arm]
                || !ReadListFields(shape, out var fields) || input.Name != source.Name || payload.Name != fields[2].Name
                || !IndependentVariables(arm.Patterns, [.. fields, key, value]) || !DistinctBindings(key, value)
                || !IndependentVariables(arm.Patterns, [.. fields, any]) || arm.Patterns.Any(IsWildcard)
                || !TryFoldSourceConstant(seed, out var initial) || !ReturnsReversedPairOrAtom(split)
                || ReadSplitFailure(reject, fields[1], fields[2]) is not { } failure)
            {
                return false;
            }

            Erlang.Pattern.Variable[] retained = arm.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] reserved = [input, .. retained, .. fields, key, value];
            ConvertedPairColumn? column = ReadConvertedPairColumn(
                result,
                reserved,
                key,
                value,
                retained
            );
            ProjectedValueCall[]? choices = null;
            Term? product = null;
            if (column is null)
            {
                if (retained.Length != 0
                    || (result is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : result)
                        is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable saved, var action] }
                    || saved.Name != key.Name || ReadProjectedValueChoices(action, value, reserved) is not { } plan)
                {
                    return false;
                }

                choices = plan;
                product = tag.Value;
            }

            int frame = function.Arity + 1;
            int invalid = Label();
            int badKey = column is null ? 0 : Label();
            int mismatch = Label();
            owner.EmitTupleCheck(0, 3, mismatch);
            EmitFrameAllocation(function.Arity, frame);
            for (int i = retained.Length; i > 0; i--)
            {
                SaveOutgoingX(i, frame - i);
            }

            for (int i = 1; i <= 2; i++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, i);
                owner.Operand(YRegisterTag, 2 - i);
            }

            owner.EmitConstant(initial, 1);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(split, location);
            owner.Op(IsTuple, LabelTag, invalid);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTuplePart(0, 1, 0);
            if (column is null)
            {
                EmitProjectedValueChoices(choices!, tail: false);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(product!);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                EmitConvertedPairColumn(
                    column,
                    frame,
                    badKey,
                    at
                );
            }

            owner.EmitFrameReturn(frame);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(failure.Reason);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(failure.Target, frame, location);
            if (column is not null)
            {
                Mark(badKey);
                owner.EmitLine(CaseSourceLocation(column.Select) ?? location);
                owner.Op(CaseEnd, YRegisterTag, 1);
            }

            Mark(mismatch);
            owner.EmitLine(test.SourceLine == 0 ? location : new BeamSourceLocation(test.PreprocessorFile ?? location.File, test.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private void EmitConvertedPairColumn(
            ConvertedPairColumn column,
            int frame,
            int failure,
            BeamSourceLocation previous
        )
        {
            if (column.First is { } first)
            {
                owner.EmitConstant(column.Second!, 2);
                owner.EmitConstant(first, 1);
            }

            owner.InitStackSlot(0);
            EmitBranchCall(column.Convert, previous);
            owner.Op(IsNonemptyList, LabelTag, failure);
            owner.Operand(YRegisterTag, 1);
            owner.Op(GetList, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            var rows = column.Keys.Reverse().Select(item => (item.Key, item.Value, Entry: Label())).ToArray();
            int shared = Label();
            EmitLiteralBranches(1, failure, rows.Select(r => ((Term)Term.I(r.Key), r.Entry)).ToArray());
            foreach (var (_, suffix, entry) in rows)
            {
                Mark(entry);
                owner.Op(suffix is Nil ? IsNil : ExactEqualTest, LabelTag, failure);
                owner.EmitTypedRegister(2, ProperListTypeBits);
                if (suffix is not Nil)
                {
                    owner.LiteralOperand(suffix);
                }

                if (entry != rows[^1].Entry)
                {
                    owner.Op(Jump, LabelTag, shared);
                }
            }

            Mark(shared);
            EmitOwnedRecordHeap(frame + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, frame);
            owner.LiteralOperand(column.Tag);
            owner.Operand(XRegisterTag, 0);
            for (int slot = frame - 1; slot >= 2; slot--)
            {
                owner.Operand(YRegisterTag, slot);
            }
        }
    }
}
