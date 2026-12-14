using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Evaluate dynamic list items in source order. Fold the longest
        // constant suffix, then construct the remaining cells backwards.
        private sealed record DeferredCell(int Tag, int Position, Term? Literal = null);
        private sealed record DeferredListAssembly(DeferredCell[] Head, Term Tail);

        private DeferredListAssembly? ReadDeferredCells(Expr.List expression, Func<Expr, DeferredCell?> dynamicCell)
        {
            if (expression.Tail is not null)
            {
                return null;
            }
            var head = new List<DeferredCell>();
            foreach (var item in expression.Items)
            {
                if (TryFoldSourceConstant(item, out var literal))
                {
                    head.Add(new(0, 0, literal));
                }
                else if (item is Expr.Call
                {
                    Function: AutoImportNames.AtomToList, DynamicRemote: false,
                    Arguments: [Expr.Literal { Value: Atom name }]
                } call && owner.ResolvesErlangBif(call))
                {
                    head.Add(new(0, 0, Term.String(name.Name)));
                }
                else if (dynamicCell(item) is { } value)
                {
                    head.Add(value);
                }
                else
                {
                    return null;
                }
            }

            Term tail = Nil.Value;
            while (head.Count > 0 && head[^1].Literal is { } last)
            {
                tail = new Cons(last, tail);
                head.RemoveAt(head.Count - 1);
            }

            return head.Count == 0 ? null : new(head.ToArray(), tail);
        }

        private void EmitDeferredCells(
            DeferredListAssembly list,
            int destination,
            int live = 1,
            bool reserve = true
        )
        {
            if (reserve)
            {
                EmitOwnedRecordHeap(ConsHeapWords * list.Head.Length, live);
            }

            int tail = -1;
            var remaining = list.Head.Where(cell => cell.Tag == XRegisterTag)
                .GroupBy(cell => cell.Position).ToDictionary(g => g.Key, g => g.Count());
            for (int i = list.Head.Length - 1; i >= 0; i--)
            {
                var head = list.Head[i];
                owner.instructions.WriteByte(PutList);
                if (head.Literal is { } constant)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(head.Tag, head.Position);
                    if (head.Tag == XRegisterTag)
                    {
                        remaining[head.Position]--;
                    }
                }
                if (tail < 0)
                {
                    owner.LiteralOperand(list.Tail);
                }
                else
                {
                    owner.Operand(XRegisterTag, tail);
                }
                tail = 0;
                while (remaining.GetValueOrDefault(tail) > 0)
                {
                    tail++;
                }
                owner.Operand(XRegisterTag, i == 0 ? destination : tail);
            }
        }

        private bool TryEmitExtendedListArgument(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, ..], Body: var onEmpty } early,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call prepare },
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.List list },
                            Expr.Call { Arguments: [.., Expr.Variable extra] } tail
                        ]
                    }
                } row
                ]
                || !IsEmptyListPattern(empty) || !IndependentVariables(early.Patterns.Skip(1))
                || !TryFoldSourceConstant(onEmpty, out var constant) || !HasUnconditionalParameters(row)
                || !TryResolveOrdinaryCallTarget(prepare, out var source) || !TryResolveOrdinaryCallTarget(tail, out var target)
                || tail.Arguments.Count != function.Arity + 1 || extra.Name != bound.Name)
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, value, bound]) || !MatchesVariables(prepare.Arguments, inputs[0])
                || !MatchesVariables(tail.Arguments.Take(inputs.Length).ToArray(), inputs))
            {
                return false;
            }

            Expr.Call? first = null;
            Expr.Call? second = null;
            var cells = ReadDeferredCells(
                list,
                expression =>
            {
                if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }
                if (first is null && MatchesVariables(call.Arguments, value))
                {
                    first = call with { Module = module };

                    return new(YRegisterTag, 0);
                }
                if (first is not null && second is null && MatchesVariables(call.Arguments, inputs[0], value))
                {
                    second = call with { Module = module };

                    return new(XRegisterTag, 0);
                }

                return null;
            }
            );
            if (cells is null || first is null || second is null)
            {
                return false;
            }

            int body = Label();
            owner.EmitNilTest(XRegisterTag, 0, body);
            owner.EmitLiteralReturn(constant);
            Mark(body);
            int count = inputs.Length;
            EmitBranchFrame(count, 1);
            var at = EmitBranchCall(prepare with { Module = source }, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(first, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(count, 2);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(second, at);
            EmitDeferredCells(cells, count);
            for (int index = count - 1; index >= 0; index--)
            {
                ReloadOutgoingY(count - index, index);
            }
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, count + 1);

            return true;
        }

        private bool TryEmitPaddedListResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable text, Value: Expr.Call convert },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable pad, Value: Expr.Case
                            {
                                Value: Expr.Call length,
                                Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Variable width],
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Less, Left: Expr.Variable actual,
                                        Right: Expr.Literal { Value: Integer bound }
                                    },
                                    Body: Expr.Call
                                    {
                                        Arguments: [
                                            Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus, Left: Expr.Literal amount,
                                            Right: Expr.Variable subtrahend
                                        } subtraction,
                                            Expr.Literal fill
                                        ]
                                    } create
                                },
                                { Guard: null, Patterns: [var ignored], Body: var otherwise }
                                ]
                            }
                        },
                        Expr.List result
                    ]
                    }
                }
            ]
                || !DistinctBindings(
                    input,
                    text,
                    pad,
                    width
                ) || !IsEffectWildcard(ignored)
                || !IsDirectStateBif(convert, AutoImportNames.IntegerToList, input.Name)
                || !IsDirectStateBif(length, AutoImportNames.Length, text.Name)
                || actual.Name != width.Name || subtrahend.Name != width.Name
                || bound.Value <= 1 || bound.Value > MaximumBitSize || !TryFoldSourceConstant(otherwise, out var empty)
                || !TryResolveOrdinaryCallTarget(create, out var target)
                || ReadDeferredCells(
                    result,
                    expr => expr is Expr.Variable reference
                    ? reference.Name == text.Name ? new(YRegisterTag, 0) : reference.Name == pad.Name ? new(XRegisterTag, 0) : null
                    : null
                ) is not { } cells)
            {
                return false;
            }

            int skip = Label();
            int join = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(convert with { Module = ErlangModuleNames.Module }, location);
            owner.EmitCallLine(length, at);
            at = CallLocation(length, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 0);

            long upper = (long)bound.Value - 1;
            owner.Op(IsGreaterOrEqual, LabelTag, skip);
            owner.LiteralOperand(Term.I(upper));
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                1,
                MaximumBitSize
            );
            EmitAccumulatorOperation(
                subtraction,
                2,
                () =>
            {
                owner.LiteralOperand(amount.Value);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    1,
                    upper
                );
            },
                0,
                ref at
            );
            owner.EmitConstant(fill.Value, 1);
            EmitBranchCall(create with { Module = target }, at);
            JumpTo(join);
            Mark(skip);
            owner.EmitConstant(empty, 0);
            Mark(join);
            EmitDeferredCells(cells, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
