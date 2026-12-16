using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairStateTransitions(FunctionDefinition function)
        {
            if (recursiveClosure is { CaptureCount: > 0, GuardFailure: null, SelfName: null })
            {
                return TryEmitCapturedResultMessage(function);
            }

            return CanEmitClosedTryTuple(function) && (TryEmitTaggedInputTransitions(function) || TryEmitPairStateLoop(function));
        }

        private bool TryEmitCapturedResultMessage(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call produce },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                            Right: Expr.Tuple { Items.Count: > 0 } payload
                        } send
                        ]
                    }
                } row
            ] || !HasUnconditionalParameters(row) || !TryResolveOrdinaryCallTarget(produce, out var module))
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int destination = Array.FindIndex(args, input => input.Name == recipient.Name);
            if (destination < 0 || !DistinctBindings([.. args, result])
                || !MatchesVariables(produce.Arguments, args.Take(produce.Arguments.Count).ToArray()))
            {
                return false;
            }

            var saved = new SortedSet<int> { destination };
            foreach (var item in payload.Items)
            {
                if (item is Expr.Variable field && field.Name != result.Name)
                {
                    int index = Array.FindIndex(args, input => input.Name == field.Name);
                    if (index < 0)
                    {
                        return false;
                    }
                    saved.Add(index);
                }
                else if (item is not (Expr.Variable or Expr.Literal))
                {
                    return false;
                }
            }

            int[] registers = saved.Reverse().ToArray();
            EmitFrameAllocation(args.Length, registers.Length);
            for (int slot = 0; slot < registers.Length; slot++)
            {
                SaveOutgoingX(registers[slot], slot);
            }

            var at = EmitBranchCall(produce with { Module = module }, location);
            EmitOwnedRecordHeap(payload.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, payload.Items.Count, 1);
            foreach (var item in payload.Items)
            {
                if (item is Expr.Literal constant)
                {
                    owner.LiteralOperand(constant.Value);
                }
                else if (((Expr.Variable)item).Name == result.Name)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, Array.FindIndex(registers, index => args[index].Name == ((Expr.Variable)item).Name));
                }
            }

            ReloadOutgoingY(Array.IndexOf(registers, destination), 0);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(registers.Length);

            return true;
        }

        private bool TryEmitPairStateLoop(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable context] }], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.Case
                            {
                                Value: Expr.Call step,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom skip }, Erlang.Pattern.Variable kept] }],
                                    Body: Expr.Variable accepted
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Variable continued] }
                                }
                                    ]
                            }
                        },
                            Expr.Call { DynamicRemote: false, Module: null } loop
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable last],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom done }, Expr.Variable end] }
                }
            ]
                || !DistinctBindings(
                    data,
                    context,
                    state,
                    rest,
                    next,
                    kept
                )
                || !DistinctBindings(
                    data,
                    context,
                    state,
                    rest,
                    next,
                    key,
                    value
                )
                || kept.Name != accepted.Name || value.Name != continued.Name || !IsEmptyListPattern(nil)
                || IsWildcard(last) || last.Name != end.Name
                || !MatchesVariables(
                    step.Arguments,
                    data,
                    context,
                    state
                )
                || !HasOrdinaryClosedTryTarget(step) || !HasFixedTupleCallResult(step, 2)
                || !MatchesVariables(effect.Arguments, context, key) || !TryResolveOrdinaryCallTarget(effect, out var target)
                || loop.Function != function.Name || !MatchesVariables(loop.Arguments, rest, next))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int resume = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitTupleCheck(2, 2, failure);
            EmitFrameAllocation(4, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 2);
            owner.EmitTuplePart(2, 0, 0);
            EmitRangeProjection(2, 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(step, location);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            owner.Op(ExactNotEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(skip);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            EmitBranchCall(effect with { Module = target }, at);
            Mark(resume);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                loop,
                null,
                [],
                []
            ), at, 3);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(done, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitTaggedInputTransitions(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Call
                    {
                        Arguments: [
                            Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal same, Expr.Variable data] }, Expr.Variable client] }],
                            Tail: null
                        }, Expr.Variable forwarded
                        ]
                    } tail
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable second] },
                        Erlang.Pattern.Variable unused, Erlang.Pattern.Variable saved
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call read },
                            Expr.Tuple { Items: [Expr.Literal label, Expr.Variable payload, Expr.Variable keep] }
                        ]
                    }
                }
            ]
                || !DistinctBindings(field, context, state) || tag.Equals(other) || !tag.Equals(same.Value)
                || data.Name != field.Name || client.Name != context.Name || forwarded.Name != state.Name
                || !TryResolveOrdinaryCallTarget(tail, out var module)
                || !DistinctBindings(second, saved, result) || !IsWildcard(unused) && !DistinctBindings(
                    second,
                    unused,
                    saved,
                    result
                )
                || !MatchesVariables(read.Arguments, second) || !HasOrdinaryClosedTryTarget(read)
                || payload.Name != result.Name || keep.Name != saved.Name)
            {
                return false;
            }

            if (localFunctions[(read.Function, 1)].Clauses is not [{ Body: var firstBody }, ..])
            {
                return false;
            }

            while (firstBody is Expr.Case or Expr.Sequence)
            {
                firstBody = firstBody is Expr.Case choice ? choice.Clauses[0].Body : ((Expr.Sequence)firstBody).Items[^1];
            }
            if (firstBody is not Expr.Literal constant || !HasExhaustiveLiteralResults(read, [constant.Value]))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int direct = Label();
            int wrapped = Label();
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 3);
            EmitAtomMatrixSelection(3, failure, new[] { (tag, direct), (other, wrapped) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(direct);
            EmitOwnedRecordHeap(5, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitRegisterTailTarget(tail with { Module = module }, 2, location);
            Mark(wrapped);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(read, location);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(label.Value);
            owner.LiteralOperand(constant.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
