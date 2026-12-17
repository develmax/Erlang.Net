using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDeferredOptionList(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable id, Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode,
                        Erlang.Pattern.Variable amount, Erlang.Pattern.Variable count
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call check,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ready }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable selected,
                                    Value: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Patterns.Count: 0, Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                                Left: Expr.Variable left, Right: Expr.Literal { Value: Atom simple }
                                            },
                                            Body: Expr.Variable scalar
                                        },
                                        {
                                            Patterns.Count: 0, Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                                Left: Expr.Variable right, Right: Expr.Literal { Value: Atom compound }
                                            },
                                            Body: Expr.Tuple pair
                                        }
                                        ]
                                    } decision
                                },
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable properties,
                                    Value: Expr.List { Tail: null } options
                                },
                                    Expr.Case
                                {
                                    Value: Expr.Call open,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                    Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable match
                                                ]
                                        }], Body: Expr.Literal response
                                    },
                                    {
                                        Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable rejected
                                    }
                                        ]
                                }
                                ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable failed }
                        ]
                    }
                }
            ] || !DistinctBindings(
                id,
                input,
                mode,
                amount,
                count,
                error
            )
                || !DistinctBindings(
                    id,
                    input,
                    mode,
                    amount,
                    count,
                    selected,
                    properties
                )
                || !MatchesVariables(check.Arguments, input) || !TryResolveOrdinaryCallTarget(check, out var prepare)
                || left.Name != mode.Name || right.Name != mode.Name || amount.Name != scalar.Name
                || AtomDispatchOrder.Compare(simple, compound) >= 0 || !MatchesVariables(pair.Items, amount, count)
                || !MatchesVariables(open.Arguments, properties) || !TryResolveOrdinaryCallTarget(open, out var apply)
                || id.Name != match.Name || !TryReadPatternAlias(alias, out var original, out var pattern)
                || pattern is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable ignored
                ]
                } || AtomDispatchOrder.Compare(failure, success) >= 0 || original.Name != rejected.Name
                || !DistinctBindings(
                    id,
                    input,
                    mode,
                    amount,
                    count,
                    selected,
                    properties,
                    original
                )
                || !IsWildcard(ignored) && !DistinctBindings(
                    id,
                    input,
                    mode,
                    amount,
                    count,
                    selected,
                    properties,
                    original,
                    ignored
                )
                || failed.Name != error.Name)
            {
                return false;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [id.Name] = 4,
                [input.Name] = 3,
                [mode.Name] = 2,
                [amount.Name] = 1,
                [count.Name] = 0
            };
            var parts = new List<(Term Tag, int? Slot)>();
            int splice = -1;
            int self = -1;
            for (int i = 0; i < options.Items.Count; i++)
            {
                if (AttributeLiteral.TryNormalizeConstant(options.Items[i], out _))
                {
                    break;
                }
                if (options.Items[i] is not Expr.Tuple { Items: [Expr.Literal tag, var value] })
                {
                    return false;
                }
                if (value is Expr.Variable key && slots.TryGetValue(key.Name, out int slot))
                {
                    parts.Add((tag.Value, slot));
                }
                else if (value is Expr.Variable projection && projection.Name == selected.Name && splice == -1)
                {
                    splice = i;
                    parts.Add((tag.Value, null));
                }
                else if (value is Expr.Call { Function: AutoImportNames.Self, DynamicRemote: false, Arguments.Count: 0 } process
                    && owner.ResolvesErlangBif(process) && self == -1)
                {
                    self = i;
                    parts.Add((tag.Value, null));
                }
                else
                {
                    return false;
                }
            }
            if (splice < 0 || self != parts.Count - 1 || self <= splice
                || !AttributeLiteral.TryNormalizeConstant(new Expr.List(options.Items.Skip(parts.Count).ToArray(), null), out var tail))
            {
                return false;
            }

            int build = Label();
            int use = Label();
            int join = Label();
            int accepted = Label();
            int unchanged = Label();
            int invalid = Label();
            int badMode = Label();
            EmitBranchFrame(5, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(check with { Module = prepare }, location);
            owner.EmitAtomTest(0, ready.Name, unchanged);
            owner.Op(SelectValue, YRegisterTag, 2);
            owner.EmitMembershipSelectTable(badMode, [(simple, use), (compound, build)]);
            Mark(build);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            JumpTo(join);
            Mark(use);
            ReloadOutgoingY(1, 0);
            Mark(join);
            EmitOwnedRecordHeap(parts.Count * (ConsHeapWords + 3), 1);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(XRegisterTag, 1);
            int tailRegister = 1;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                int current = i == self ? 1 : i == splice ? 0 : i > splice ? 2 : 1;
                int target = i > splice ? 1 : 0;
                owner.EmitTupleHeader(XRegisterTag, 2, current);
                owner.LiteralOperand(parts[i].Tag);
                if (parts[i].Slot is int slot)
                {
                    owner.Operand(YRegisterTag, slot);
                }
                else
                {
                    owner.Operand(XRegisterTag, current);
                }
                owner.Op(PutList, XRegisterTag, current);
                if (i == self)
                {
                    owner.LiteralOperand(tail);
                }
                else
                {
                    owner.Operand(XRegisterTag, tailRegister);
                }
                owner.Operand(XRegisterTag, target);
                tailRegister = target;
            }
            EmitFrameInitialization(0, 4);
            EmitBranchCall(open with { Module = apply }, at);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, invalid, [(failure, unchanged), (success, accepted)]);
            Mark(accepted);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 4);
            owner.EmitConstant(response.Value, 0);
            owner.EmitFrameReturn(5);
            Mark(unchanged);
            owner.EmitFrameReturn(5);
            Mark(invalid);
            EmitCaseEnd(null);
            Mark(badMode);
            if (decision.SourceLine != 0)
            {
                owner.EmitLine(new(decision.PreprocessorFile ?? location.File, decision.SourceLine));
            }
            owner.instructions.WriteByte(IfEnd);

            return true;
        }
    }
}
