using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedHeadResult(Expr.Match Match, Expr.Call Head, Term Tag);

        private CheckedHeadResult? ReadCheckedHeadResult(
            Expr match,
            Expr result,
            string source,
            HashSet<string> bound
        )
        {
            if (match is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, var unused] },
                    Value: Expr.Call { Function: AutoImportNames.Hd, Arguments: [Expr.Variable list] } head
                } check
                || !owner.ResolvesErlangBif(head) || list.Name != source
                || result is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable returned] }
                || IsWildcard(first) || first.Name != returned.Name || bound.Contains(first.Name)
                || !IsEffectWildcard(unused) && (unused is not Erlang.Pattern.Variable other
                    || other.Name == first.Name || bound.Contains(other.Name)))
            {
                return null;
            }

            return new(check, head, tag.Value);
        }

        private void EmitCheckedHeadResult(
            CheckedHeadResult result,
            int slot,
            int frame,
            int failed,
            BeamSourceLocation previous
        )
        {
            // hd/1 has its own badarg path. A successful hd on an
            // improper list is still valid. Only the pair match can
            // branch to badmatch, with the unmodified head in X0.
            owner.EmitCallLine(result.Head, previous);
            EmitUnaryGuardInstruction(result.Head.Function, 0);
            owner.Operand(YRegisterTag, slot);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleCheck(0, 2, failed);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private sealed record MeasuredOffset(
            int Discriminator,
            Term Sentinel,
            byte Equality,
            int List,
            Integer Immediate,
            Expr.Binary? Fast,
            Expr.Binary Start,
            Integer Base,
            Expr.Call Measure,
            Expr.Binary Difference,
            Expr.Binary? Adjust
        );

        private MeasuredOffset? ReadMeasuredOffset(Expr.If choice, EventRecord fields, string position)
        {
            if (choice.Clauses is not [
                {
                    Patterns: [],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer sentinel }
                    } guard,
                    Body: var direct
                },
                {
                    Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: var other
                }]
                || !fields.Fields.TryGetValue(tested.Name, out int selector))
            {
                return null;
            }

            Expr.Binary? fast = null;
            Expr.Binary? adjust = null;
            if (direct is Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable value, Right: var immediate
                } add)
            {
                if (value.Name != position || other is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: var offset, Right: Expr.Variable operand
                    } final || operand.Name != position)
                {
                    return null;
                }

                direct = immediate;
                other = offset;
                fast = add;
                adjust = final;
            }

            if (direct is not Expr.Literal { Value: Integer constant }
                || other is not Expr.Binary
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer origin }, Right: Expr.Variable index
                    } start,
                    Right: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable list] } measure
                } difference
                || index.Name != tested.Name || !owner.ResolvesErlangBif(measure)
                || !fields.Fields.TryGetValue(list.Name, out int measured) || measured == selector)
            {
                return null;
            }

            return new(
                selector,
                sentinel,
                guard.Operator == ErlangOperators.NumericEqual ? NumericEqualTest : ExactEqualTest,
                measured,
                constant,
                fast,
                start,
                origin,
                measure,
                difference,
                adjust
            );
        }

        private BeamSourceLocation EmitMeasuredOffset(MeasuredOffset plan, int slot, BeamSourceLocation previous)
        {
            int slow = Label();
            int join = Label();
            owner.EmitTuplePart(0, plan.Discriminator, 1);
            EmitColumnComparison(
                1,
                plan.Sentinel,
                slow,
                plan.Equality
            );
            if (plan.Fast is { } fast)
            {
                var at = previous;
                EmitCursorArithmetic(fast, 0, ref at);
                owner.Operand(YRegisterTag, slot);
                owner.LiteralOperand(plan.Immediate);
                owner.Operand(XRegisterTag, 0);
                SaveOutgoingX(0, slot);
            }
            else
            {
                owner.EmitConstant(plan.Immediate, slot, YRegisterTag);
            }

            JumpTo(join);
            Mark(slow);
            // Keep the selector calculation before length/1. The first
            // addition may fail even if the measured field is malformed.
            EmitCursorArithmetic(plan.Start, 2, ref previous);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Base);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTuplePart(0, plan.List, 0);
            owner.EmitCallLine(plan.Measure, previous);
            previous = CallLocation(plan.Measure, previous);
            EmitSizeInstruction(plan.Measure.Function, 0, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitCursorArithmetic(plan.Difference, 2, ref previous);
            owner.EmitTypedRegister(1, NumberTypeBits);
            EmitCursorLengthValue(0);
            owner.Operand(XRegisterTag, 0);
            if (plan.Adjust is { } adjust)
            {
                EmitCursorArithmetic(adjust, 1, ref previous);
                owner.EmitTypedRegister(0, NumberTypeBits);
                owner.Operand(YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);
            }

            SaveOutgoingX(0, slot);
            Mark(join);

            return previous;
        }

        private bool TryEmitMeasuredPairUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable source, Erlang.Pattern.Variable key,
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable extra
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: var pattern, Value: Expr.Call read } check,
                            Expr.Match { Pattern: Erlang.Pattern.Variable offset, Value: Expr.If choice },
                            Expr.Case
                        {
                            Value: Expr.Call lookup, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable row]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call change },
                                                Expr.Call write, var finish
                                            ]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var fallback }
                                ]
                        } decision
                        ]
                    }
                }]
                || !DistinctBindings(
                    source,
                    key,
                    input,
                    extra,
                    offset,
                    row,
                    result
                )
                || !MatchesVariables(read.Arguments, source) || !BindActionCall(ref read)
                || !MatchesVariables(lookup.Arguments, source, key) || !BindActionCall(ref lookup)
                || !MatchesVariables(write.Arguments, result) || !BindActionCall(ref write)
                || ReadEventRecord(pattern) is not { Alias: null } fields
                || ReadMeasuredOffset(choice, fields, input.Name) is not { } plan)
            {
                return false;
            }

            var bound = new HashSet<string> { source.Name, key.Name, input.Name, extra.Name, offset.Name, row.Name, result.Name };
            if (fields.Fields.Keys.Any(name => !bound.Add(name)))
            {
                return false;
            }

            // Only the path consuming the original input can reuse its
            // slot for the computed offset. With a surviving input the two
            // intervals overlap, so reserve a separate slot and trim it
            // immediately after the final read.
            bool separate = plan.Adjust is null;
            const int offsetHome = 0;
            int frame = separate ? 5 : 4;
            int sourceSlot = frame - 1;
            int keySlot = frame - 2;
            int inputSlot = frame - 3;
            int extraSlot = frame - 4;
            int positionSlot = separate ? offsetHome : inputSlot;
            Term? accepted = null;
            Term? absent = null;
            EntryCall? tail = null;
            CallArgumentConstructions? arguments = null;
            CheckedHeadResult? failedHead = null;
            if (separate)
            {
                if (!MatchesVariables(
                    change.Arguments,
                    input,
                    offset,
                    row
                ) || !BindActionCall(ref change)
                    || finish is not Expr.Call final || final.Arguments.Count >= FirstReservedXRegister
                    || !TryResolveOrdinaryCallTarget(final, out var module)
                    || fallback is not Expr.Sequence { Items: [var first, var rejected] }
                    || ReadCheckedHeadResult(
                        first,
                        rejected,
                        input.Name,
                        bound
                    ) is not { } failed)
                {
                    return false;
                }

                arguments = ReadCallArgumentConstructions(
                    final.Arguments,
                    -1,
                    new Dictionary<string, int>
                    {
                        [extra.Name] = extraSlot - 1,
                        [key.Name] = keySlot - 1,
                        [result.Name] = sourceSlot - 1
                    },
                    inputs: new Dictionary<string, int>()
                );
                if (arguments is null)
                {
                    return false;
                }

                tail = new EntryCall(
                    final,
                    module,
                    [],
                    []
                );
                failedHead = failed;
            }
            else
            {
                if (!MatchesVariables(
                    change.Arguments,
                    offset,
                    row,
                    extra
                )
                    || !TryFoldSourceConstant(finish, out accepted) || !TryFoldSourceConstant(fallback, out absent))
                {
                    return false;
                }

                if (change.Function == AutoImportNames.Setelement && owner.ResolvesErlangBif(change))
                {
                    change = change with
                    {
                        Module = ErlangModuleNames.Module
                    };
                }
                else if (!BindActionCall(ref change))
                {
                    return false;
                }
            }

            int badRecord = Label();
            int badCase = Label();
            int nonTuple = Label();
            EmitGeneralFrame(function.Arity, function.Arity, frame);
            for (int i = function.Arity - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, sourceSlot - i);
            }

            var at = EmitBranchCall(read, location);
            EmitDetailRecordTest(
                0,
                fields.Count,
                fields.Tag,
                badRecord
            );
            at = EmitMeasuredOffset(plan, positionSlot, at);
            owner.EmitOrderedTailMoves(
                [],
                [],
                [(0, sourceSlot), (1, keySlot)],
                separate ? [sourceSlot] : [keySlot, sourceSlot]
            );
            at = EmitBranchCall(lookup, at);
            EmitProjectionTest(IsTuple, 0, nonTuple);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                badCase,
                TupleTypeBits
            );
            if (separate)
            {
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitOrderedTailMoves(
                    [],
                    [],
                    [(1, positionSlot), (0, inputSlot)],
                    [inputSlot]
                );
                EmitRangeTrim(1, frame - 1);
                var changed = EmitBranchCall(change, at);
                SaveOutgoingX(0, sourceSlot - 1);
                var written = EmitBranchCall(write, changed);
                EmitCallArgumentConstructions(arguments!, -1);
                EmitPreparedFrameTail(tail!, written, frame - 1);
            }
            else
            {
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitOrderedTailMoves([], [], [(2, extraSlot), (0, positionSlot)]);
                EmitRangeTrim(frame, 0);
                var changed = EmitBranchCall(change, at);
                EmitBranchCall(write, changed);
                owner.EmitConstant(accepted!, 0);
                owner.EmitFrameReturn(0);
            }

            Mark(nonTuple);
            owner.EmitAtomTest(0, missing.Name, badCase);
            if (failedHead is not null)
            {
                int failed = Label();
                EmitCheckedHeadResult(
                    failedHead,
                    inputSlot,
                    frame,
                    failed,
                    at
                );
                Mark(failed);
                if (failedHead.Match.SourceLine != 0 && failedHead.Match.SourceLine != failedHead.Head.SourceLine)
                {
                    owner.EmitLine(new(failedHead.Match.PreprocessorFile ?? at.File, failedHead.Match.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 0);
            }
            else
            {
                owner.EmitConstant(absent!, 0);
                owner.EmitFrameReturn(frame);
            }

            EmitBinaryCaseFailure(decision, badCase, 0);
            EmitColumnMatchFailure(
                badRecord,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
