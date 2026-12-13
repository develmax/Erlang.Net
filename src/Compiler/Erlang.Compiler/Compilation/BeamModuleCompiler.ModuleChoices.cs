using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedModuleApply(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [.., Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload] } fixedRow],
                    Body: Expr.Call fixedTarget
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [.., Erlang.Pattern.Variable module, Erlang.Pattern.Variable forwarded] } dynamicRow],
                    Body: Expr.Call dynamicTarget
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Call fallback }
            ] || fixedRow.Items.Count != dynamicRow.Items.Count || IsWildcard(payload) || !DistinctBindings(module, forwarded)
                || !Unconstrained(fixedRow) || !Unconstrained(dynamicRow)
                || ReadFixedApply(dynamicTarget) is not
                    (Expr.Variable receiver, Expr.Literal { Value: Atom method }, [Expr.Variable argument])
                || receiver.Name != module.Name || argument.Name != forwarded.Name
                || ReadEntryCall(fixedTarget, [payload.Name], allowConstructedArgument: true) is not { } target
                || ReadEntryCall(fallback, [input.Name]) is not { } tail)
            {
                return false;
            }

            int apply = Label();
            int other = Label();
            int width = fixedRow.Items.Count;
            EmitTupleArityGuard(0, width, other);
            owner.EmitTuplePart(0, width - 2, 1);
            owner.EmitTuplePart(0, width - 1, 0);
            owner.EmitAtomTest(1, key.Name, apply);
            if (target.ConstructedArgument is { } constructed)
            {
                EmitOwnedRecordHeap(constructed.HeapWords, 1);
            }

            EmitRegisterTailCall(target);
            Mark(apply);
            EmitFrameAllocation(2, 0);
            owner.EmitConstant(method, 2);
            owner.EmitCallLine(dynamicTarget, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 0);
            Mark(other);
            EmitRegisterTailCall(tail);

            return true;

            static bool Unconstrained(Erlang.Pattern.Tuple tuple)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);

                return tuple.Items.Where((p, index) => index != tuple.Items.Count - 2 || p is not Erlang.Pattern.Literal).All(p => IsEffectWildcard(p)
                    || p is Erlang.Pattern.Variable v && seen.Add(v.Name));
            }
        }

        private bool TryEmitProjectedApplyAlternative(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call initial,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Call dynamicTarget },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var path] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable kept, Expr.Call transform, var suffix]
                            } direct
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable other],
                            Body: Expr.Tuple { Items: [Expr.Literal outer, Expr.Tuple { Items: [.., Expr.Variable original] } nested] }
                        }
                        ]
                    }
                }
            ] || !DistinctBindings(input, other) || original.Name != other.Name || kept.Name != input.Name
                || ReadEntryCall(initial, [input.Name]) is not { } head
                || ReadFixedApply(dynamicTarget) is not (Expr.Literal receiver, Expr.Variable method, var arguments)
                || method.Name != input.Name || !AttributeLiteral.TryNormalizeConstant(suffix, out var last)
                || !TryResolveOrdinaryCallTarget(direct, out var module))
            {
                return false;
            }

            int depth = 0;
            while (path is Erlang.Pattern.List { Items: [var child], Tail: null })
            {
                depth++;
                path = child;
            }

            if (depth == 0 || depth + 2 > FirstReservedXRegister || path is not Erlang.Pattern.Variable leaf
                || !DistinctBindings(input, leaf) || !MatchesVariables(transform.Arguments, leaf)
                || !TryResolveOrdinaryCallTarget(transform, out var convert)
                || nested.Items.SkipLast(1).Any(item => item is not Expr.Literal))
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            foreach (var expression in arguments)
            {
                if (!AttributeLiteral.TryNormalizeConstant(expression, out var term))
                {
                    return false;
                }

                constants.Add((constants.Count, term));
            }

            constants.Add((arguments.Count, receiver.Value));
            int alternative = Label();
            int failure = Label();
            EmitBranchFrame(1, 0);
            EmitEntryCall(head);
            var previous = CallLocation(initial, location);
            EmitCheckedPairSelector(tag, alternative, failure);
            owner.EmitTuplePart(0, 1, 1);
            for (int i = 1; i <= depth; i++)
            {
                owner.EmitNonemptyList(i, failure);
                owner.EmitListParts(
                    i,
                    XRegisterTag,
                    i + 1,
                    XRegisterTag,
                    i
                );
            }

            for (int i = depth; i > 0; i--)
            {
                owner.EmitNilTest(XRegisterTag, i, failure);
            }

            owner.MoveToX0(XRegisterTag, depth + 1);
            var at = EmitBranchCall(transform with { Module = convert }, previous);
            owner.EmitOrderedTailMoves([(1, 0)], [(2, last)], [(0, 0)]);
            EmitPreparedFrameTail(new EntryCall(
                direct,
                module,
                [],
                []
            ), at, 1);
            Mark(alternative);
            owner.EmitAtomTest(0, key.Name, failure);
            owner.EmitOrderedTailMoves([], constants, [(arguments.Count + 1, 0)]);
            owner.EmitCallLine(dynamicTarget, previous);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, 1);
            Mark(failure);
            EmitNestedInputPair(outer.Value, nested, 1);

            return true;
        }

        private void EmitNestedInputPair(Term outer, Expr.Tuple nested, int frame)
        {
            EmitOwnedRecordHeap(nested.Items.Count + 4, 1);
            owner.EmitTupleHeader(XRegisterTag, nested.Items.Count);
            foreach (var prefix in nested.Items.SkipLast(1).Cast<Expr.Literal>())
            {
                owner.LiteralOperand(prefix.Value);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(outer);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitGuardedForwardedAtom(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable saved, Erlang.Pattern.Variable input, Erlang.Pattern.Variable fixedArg],
                    Body: Expr.Case
                    {
                        Value: Expr.Call probe,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable result],
                            Guard: Expr.GuardAlternatives
                            {
                                Items: [
                                    var predicate, Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom accepted }
                                }
                                ]
                            },
                            Body: Expr.Case
                            {
                                Value: Expr.Catch { Operand: Expr.Call invoke },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason
                                            ]
                                    }],
                                    Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable original] }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable pass], Body: Expr.Variable unchanged }
                                    ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable other],
                            Body: Expr.Tuple { Items: [Expr.Literal outer, Expr.Tuple { Items: [.., Expr.Variable rejected] } nested] }
                        }
                        ]
                    }
                }
            ] || !DistinctBindings(
                saved,
                input,
                fixedArg,
                result,
                reason
            )
                || !DistinctBindings(
                    saved,
                    input,
                    fixedArg,
                    result,
                    pass
                ) || !DistinctBindings(
                    saved,
                    input,
                    fixedArg,
                    other
                )
                || tested.Name != result.Name || original.Name != reason.Name || pass.Name != unchanged.Name
                || rejected.Name != other.Name || !IsDirectStateBif(predicate, AutoImportNames.IsPid, result.Name)
                || !MatchesVariables(
                    invoke.Arguments,
                    saved,
                    result,
                    fixedArg
                )
                || nested.Items.SkipLast(1).Any(item => item is not Expr.Literal)
                || ReadClosedForwardedAtom(function, 2) is not { } singleton
                || !TryResolveOrdinaryCallTarget(probe, out var module)
                || !TryResolveOrdinaryCallTarget(invoke, out var target))
            {
                return false;
            }

            var names = new Dictionary<string, Term>(StringComparer.Ordinal) { [fixedArg.Name] = singleton };
            var operands = new List<Expr>();
            foreach (var argument in probe.Arguments)
            {
                if (argument is Expr.Variable variable && variable.Name == input.Name)
                {
                    operands.Add(variable);
                }
                else if (AttributeLiteral.TryNormalizeConstant(argument, out var value, names))
                {
                    operands.Add(new Expr.Literal(value));
                }
                else
                {
                    return false;
                }
            }

            if (ReadEntryCall(probe with { Arguments = operands }, [saved.Name, input.Name]) is not { } first)
            {
                return false;
            }

            int alternative = Label();
            int success = Label();
            int handler = Label();
            int passThrough = Label();
            int fail = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            EmitEntryCall(first with { Call = probe, Module = module });
            owner.Op(IsPid, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.Op(Jump, LabelTag, success);
            Mark(alternative);
            owner.EmitAtomTest(0, accepted.Name, fail);
            Mark(success);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitOrderedTailMoves(
                [(1, 0)],
                [(2, singleton)],
                [(0, 0)],
                [0]
            );
            EmitBranchCall(invoke with { Module = target }, CallLocation(probe, location));
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, 1);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                passThrough
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(passThrough);
            owner.EmitFrameReturn(2);
            Mark(fail);
            EmitNestedInputPair(outer.Value, nested, 2);

            return true;
        }
    }
}
