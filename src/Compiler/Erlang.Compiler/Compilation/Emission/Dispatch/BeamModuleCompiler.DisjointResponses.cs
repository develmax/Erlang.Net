using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // As in beam_core_to_ssa's type clauses, tuple and atom patterns
        // are disjoint. Keep the selector intact until all rejecting tests
        // are done. A failed tuple test then goes to the common continuation.
        private void EmitTupleResponseSplit(int scalar, Atom tag, int rejected)
        {
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitProvenTupleTag(
                0,
                tag,
                2,
                rejected
            );
        }

        private void EmitResponseTail(Expr.Call call, BeamSourceLocation at, int slots)
        {
            EmitPreparedFrameTail(new EntryCall(
                call,
                call.Module,
                [],
                []
            ), at, slots);
        }

        private void EmitWrappedResponse(Atom tag, int slots)
        {
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitNestedResponse(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, ..] args,
                    Body: Expr.Case
                    {
                        Value: Expr.Call inspect, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var onAtom },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable field]
                                }]
                            }], Body: var onTuple
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable rest }
                  ]
                    }
                }]
                || args.Count >= FirstReservedXRegister || !IndependentVariables(args, other)
                || args.Any(IsWildcard) || IsWildcard(field) || IsWildcard(other)
                || other.Name != rest.Name || !MatchesVariables(inspect.Arguments, args.Cast<Erlang.Pattern.Variable>().ToArray())
                || !BindColumnCall(ref inspect))
            {
                return false;
            }

            // The identity arm can disappear if the default returns the
            // untouched selector. A repeated binding still needs =:=.
            var parameters = args.Cast<Erlang.Pattern.Variable>().ToList();
            int bound = parameters.FindIndex(input => input.Name == field.Name);
            bool identity = onAtom is Expr.Literal direct && key.Equals(direct.Value);
            Expr.Call? convert = null;
            Atom? wrapper = null;
            Term? constant = null;
            if (identity && bound >= 0 && TryFoldSourceConstant(onTuple, out var value))
            {
                constant = value;
            }
            else if (!identity && bound < 0
                && onAtom is Expr.Tuple { Items: [Expr.Literal { Value: Atom a }, Expr.Call action] }
                && onTuple is Expr.Tuple { Items: [Expr.Literal { Value: Atom b }, Expr.Variable selected] }
                && a.Equals(b) && selected.Name == field.Name && MatchesVariables(action.Arguments, first)
                && BindColumnCall(ref action))
            {
                wrapper = a;
                convert = action;
            }
            else
            {
                return false;
            }

            int scalar = Label();
            int fallback = identity ? scalar : Label();
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(Math.Max(bound, 0), 0);
            var at = EmitBranchCall(inspect, location);
            EmitTupleResponseSplit(scalar, tag, fallback);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                1,
                inner,
                2
            );
            if (identity)
            {
                owner.EmitTuplePart(1, 1, 1);
                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.EmitConstant(constant!, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTuplePart(1, 1, 0);
                EmitWrappedResponse(wrapper!, 1);
                Mark(scalar);
                EmitColumnComparison(0, key, fallback);
                Load(0);
                EmitRangeTrim(1, 0);
                EmitBranchCall(convert!, at);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappedResponse(wrapper!, 0);
            }

            Mark(fallback);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitContinuedResponse(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable parameter], Body: Expr.Case
                    {
                        Value: Expr.Call first, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }], Body: Expr.Literal stopped },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable next], Body: Expr.Case
                            {
                                Value: Expr.Call second, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable selected] }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: Expr.Literal alternate }
                        ]
                            }
                        }
                ]
                    }
                } input]
                || ReadEntryTypeGuard(input, input.Guard) is not (var test, 0)
                || !IndependentVariables([parameter, next, left, right]) || IsWildcard(parameter) || IsWildcard(next)
                || !MatchesVariables(first.Arguments, parameter) || !MatchesVariables(second.Arguments, next)
                || !BindColumnCall(ref first) || !BindColumnCall(ref second) || !stop.Equals(stopped.Value)
                || selected.Name == VariableScopeNames.Wildcard || selected.Name != left.Name && selected.Name != right.Name)
            {
                return false;
            }

            int proceed = Label();
            int scalar = Label();
            int reject = Label();
            EmitProjectionTest(test, 0, failure);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(first, location);
            EmitColumnComparison(0, stop, proceed);
            owner.EmitFrameReturn(0);
            Mark(proceed);
            EmitBranchCall(second, at);
            EmitProjectionTest(IsTuple, 0, scalar);
            owner.Op(TestArity, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, selected.Name == left.Name ? 0 : 1, 0);
            EmitWrappedResponse(result, 0);
            Mark(scalar);
            EmitColumnComparison(0, miss, reject);
            if (!alternate.Value.Equals(miss))
            {
                owner.EmitConstant(alternate.Value, 0);
            }

            owner.EmitFrameReturn(0);
            Mark(reject);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitGuardedResponseTail(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable parameter], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Literal argument] } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                            }], Body: Expr.Call consume
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: Expr.Literal result }
                    ]
                    } decision
                } input,
                { Patterns: [Erlang.Pattern.Variable alternate], Body: Expr.Call other } next]
                || ReadEntryTypeGuard(input, input.Guard) is not (var test, 0)
                || ReadEntryTypeGuard(next, next.Guard) is not (var fallback, 0)
                || !DistinctBindings(parameter, field) || IsWildcard(alternate) || source.Name != parameter.Name
                || !MatchesVariables(consume.Arguments, field) || !MatchesVariables(other.Arguments, alternate)
                || !BindColumnCall(ref consume) || !BindColumnCall(ref other))
            {
                return false;
            }

            if (read.Function == AutoImportNames.ProcessInfo && owner.ResolvesErlangBif(read))
            {
                read = read with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindColumnCall(ref read))
            {
                return false;
            }

            int scalar = Label();
            int skip = Label();
            int reject = Label();
            EmitProjectionTest(test, 0, skip);
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(argument.Value, 1);
            var at = EmitBranchCall(read, location);
            EmitTupleResponseSplit(scalar, tag, reject);
            owner.EmitTuplePart(0, 1, 0);
            EmitResponseTail(consume, at, 0);
            Mark(scalar);
            EmitColumnComparison(0, miss, reject);
            if (!miss.Equals(result.Value))
            {
                owner.EmitConstant(result.Value, 0);
            }

            owner.EmitFrameReturn(0);
            Mark(skip);
            EmitProjectionTest(fallback, 0, failure);
            if (other.Module is not null)
            {
                owner.EmitCallLine(other, location);
            }

            EmitTerminalCallTail(
                other,
                other.Module,
                false,
                0
            );
            EmitBinaryCaseFailure(decision, reject, 0);

            return true;
        }

        private BeamSourceLocation EmitRetainedPairCall(Expr.Call call)
        {
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);

            return EmitBranchCall(call, location);
        }

        private bool TryEmitRetainedErrorArguments(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b },
                    Body: Expr.Case
                    {
                        Value: Expr.Call apply, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Literal same },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, Expr.Variable value] },
                        Expr.List { Items: [Expr.Variable left, Expr.Variable right], Tail: null }]
                            } raise
                        }
                  ]
                    } decision
                } input]
                || !DistinctBindings(first, second, field) || value.Name != field.Name || !same.Value.Equals(key)
                || first.Name != left.Name || second.Name != right.Name
                || ReadEntryTypeGuard(input, a) is not (var leftTest, 0)
                || ReadEntryTypeGuard(input, b) is not (var rightTest, 1)
                || !MatchesVariables(apply.Arguments, first, second) || !BindColumnCall(ref apply)
                || !TryResolveOrdinaryCallTarget(raise, out var target, allowControlTransfer: true))
            {
                return false;
            }

            int scalar = Label();
            int reject = Label();
            EmitProjectionTest(leftTest, 0, failure);
            EmitProjectionTest(rightTest, 1, failure);
            var at = EmitRetainedPairCall(apply);
            EmitTupleResponseSplit(scalar, tag, reject);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitWrappingPair(reason, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 1, 1);
            EmitResponseTail(raise with
            {
                Module = target
            }, at, 2);
            Mark(scalar);
            EmitColumnComparison(0, key, reject);
            owner.EmitFrameReturn(2);
            EmitBinaryCaseFailure(decision, reject, 0);

            return true;
        }

        // The guard-shaped case has no live result. Move allocation
        // below its boolean test only if the rejection cannot return.
        private bool TryEmitBooleanResponseChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Case
                        {
                            Value: Expr.Variable flag, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Literal },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable invalid],
                                Body: Expr.Call
                                {
                                    Function: AutoImportNames.Exit or AutoImportNames.Throw or AutoImportNames.Error,
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [Expr.Literal { Value: Atom reason },
                                Expr.Tuple
                                        {
                                            Items: [Expr.Literal outer, Expr.Literal inner, Expr.List
                                            {
                                                Items: [Expr.Variable left, Expr.Variable right], Tail: null
                                            }]
                                        }]
                                    }]
                                } raise
                            }
                    ]
                        },
                    Expr.Case
                        {
                            Value: Expr.Call apply, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Call atomTail },
                            { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Call tupleTail },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }
                    ]
                        }
                ]
                    }
                }]
                || !DistinctBindings(first, second, invalid) || !DistinctBindings(first, second, other)
                || flag.Name != second.Name || first.Name != left.Name || invalid.Name != right.Name || other.Name != same.Name
                || !owner.ResolvesErlangBif(raise) || ReadClosedTuplePatternLiteral(tuple) is not TupleTerm literal
                || !MatchesVariables(apply.Arguments, first, second) || !BindColumnCall(ref apply)
                || !MatchesVariables(atomTail.Arguments, first, second) || !BindColumnCall(ref atomTail)
                || !MatchesVariables(tupleTail.Arguments, first, second) || !BindColumnCall(ref tupleTail))
            {
                return false;
            }

            int scalar = Label();
            int fallback = Label();
            int reject = Label();
            EmitProjectionTest(IsBoolean, 1, reject);
            var at = EmitRetainedPairCall(apply);
            EmitColumnComparison(0, literal, scalar);
            Forward(tupleTail);
            Mark(scalar);
            EmitColumnComparison(0, key, fallback);
            Forward(atomTail);
            Mark(fallback);
            owner.EmitFrameReturn(2);
            Mark(reject);
            EmitOwnedRecordHeap(11, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(outer.Value);
            owner.LiteralOperand(inner.Value);
            owner.Operand(XRegisterTag, 0);
            EmitWrappingPair(reason, 0);
            owner.EmitCallLine(raise, location);
            EmitTerminalCallTail(
                raise,
                ErlangModuleNames.Module,
                false,
                0
            );

            return true;

            void Forward(Expr.Call call)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                Load(1);
                EmitResponseTail(call, at, 2);
            }
        }
    }
}
