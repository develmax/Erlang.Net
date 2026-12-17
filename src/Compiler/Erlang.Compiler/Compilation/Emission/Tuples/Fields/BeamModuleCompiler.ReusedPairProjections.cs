using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitReusedPairProjections(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            // Rebuilding an already matched tuple in field order returns the
            // original value. Repeated variables would add equality tests.
            if (function.Clauses is
                [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple shape], Body: Expr.Tuple rebuilt },
                { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Tuple expand }
                ]
                && shape.Items.Count > 0 && shape.Items.All(p => p is Erlang.Pattern.Variable)
                && DistinctBindings(shape.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                && MatchesVariables(rebuilt.Items, shape.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                && DistinctBindings(fallback))
            {
                var fields = new List<Action>();
                foreach (var operand in expand.Items)
                {
                    if (operand is Expr.Variable variable && variable.Name == fallback.Name)
                    {
                        fields.Add(() => owner.Operand(XRegisterTag, 0));
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(operand, out var constant))
                    {
                        fields.Add(() => owner.LiteralOperand(constant));
                    }
                    else
                    {
                        return false;
                    }
                }

                if (!expand.Items.Any(item => item is Expr.Variable))
                {
                    return false;
                }

                int other = Label();
                EmitTupleArityGuard(0, shape.Items.Count, other);
                owner.instructions.WriteByte(Return);
                Mark(other);
                EmitOwnedRecordHeap(fields.Count + 1, 1);
                owner.EmitTupleHeader(XRegisterTag, fields.Count);
                foreach (var write in fields)
                {
                    write();
                }
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is
                [
                { Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable callback], Body: Expr.Case choice }
                ] && DistinctBindings(key, callback))
            {
                var names = new HashSet<string>([key.Name, callback.Name], StringComparer.Ordinal);
                if (ReadPairInspection(choice, names) is not
                    {
                        Otherwise: { Patterns: [Erlang.Pattern.Variable failed], Body: Expr.Variable unchanged },
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result,
                                Value: Expr.Apply { Function: Expr.Variable target, Arguments: [Expr.Variable payload] } apply
                            },
                                Expr.Call close,
                                Expr.Variable returned
                            ]
                        }
                    } acquired
                    || !MatchesVariables(acquired.Read.Arguments, key) || !MatchesVariables(close.Arguments, acquired.Value)
                    || !TryResolveOrdinaryCallTarget(close, out var module) || target.Name != callback.Name
                    || payload.Name != acquired.Value.Name || result.Name != returned.Name || !BindOnce(names, result)
                    || !DistinctBindings(key, callback, failed) || unchanged.Name != failed.Name
                    || !HasDirectCallbackArity(function, 1, 1))
                {
                    return false;
                }

                int forward = Label();
                EmitGeneralFrame(2, 1, 2);
                SaveOutgoingX(1, 1);
                var at = EmitBranchCall(acquired.Read, location);
                owner.EmitRecordTest(
                    forward,
                    XRegisterTag,
                    0,
                    acquired.Tag,
                    2
                );
                EmitRangeProjection(0, 1, 0);
                ReloadOutgoingY(1, 1);
                owner.EmitSlotKills([1]);
                ReloadOutgoingY(0, 0);
                EmitKnownCallback(apply, at);
                SaveOutgoingX(0, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                var previous = apply.SourceLine == 0 ? at : new BeamSourceLocation(at.File, apply.SourceLine);
                EmitBranchCall(close with { Module = module }, previous);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(forward);
                owner.EmitFrameReturn(2);

                return true;
            }

            if (function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable first],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom direct }, Expr.Variable fast] }
                } row,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom good }, Erlang.Pattern.Tuple nested] }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom output }, Expr.Variable field] }
                        },
                        {
                            Guard: null, Patterns: [
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom bad }, Erlang.Pattern.Literal { Value: Atom marker }] }
                                    ],
                            Body: Expr.Call retry
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable miss], Body: Expr.Variable original }
                            ]
                    }
                }
                ]
                || ReadEntryTypeGuard(row, row.Guard) is not { Register: 0 } test || first.Name != fast.Name || IsWildcard(first)
                || !DistinctBindings(input, miss) || original.Name != miss.Name || good.Equals(bad)
                || ReadEntryCall(read, [input.Name]) is not { } lookup || !MatchesVariables(retry.Arguments, input)
                || !TryResolveOrdinaryCallTarget(retry, out var tm))
            {
                return false;
            }

            var bound = new HashSet<string>([input.Name], StringComparer.Ordinal);
            int index = -1;
            for (int i = 0; i < nested.Items.Count; i++)
            {
                if (IsEffectWildcard(nested.Items[i]))
                {
                    continue;
                }

                if (nested.Items[i] is not Erlang.Pattern.Variable binding || !BindOnce(bound, binding))
                {
                    return false;
                }
                if (binding.Name == field.Name)
                {
                    index = i;
                }
            }

            if (index < 0)
            {
                return false;
            }

            int execute = Label();
            int accepted = Label();
            int alternate = Label();
            int keep = Label();
            owner.Op(test.Opcode, LabelTag, execute);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(direct, 0);
            owner.instructions.WriteByte(Return);
            Mark(execute);
            EmitBranchFrame(1, 0);
            EmitEntryCall(lookup);
            EmitTupleArityGuard(0, 2, keep);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, keep, new[] { (good, accepted), (bad, alternate) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(accepted);
            EmitTupleArityGuard(2, nested.Items.Count, keep);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTuplePart(2, index, 0);
            EmitWrappingPair(output, 0);
            owner.EmitFrameReturn(1);
            Mark(alternate);
            owner.EmitAtomTest(2, marker.Name, keep);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new(
                retry,
                tm,
                [],
                []
            ), CallLocation(read, location), 1);
            Mark(keep);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
