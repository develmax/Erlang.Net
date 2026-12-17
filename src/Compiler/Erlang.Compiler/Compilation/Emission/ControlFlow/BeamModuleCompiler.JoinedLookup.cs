using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        internal int ReadNumericDispatchType(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.Clauses.Count < 3 || !CanUseEntryTypeFacts()
                || owner.IsDeclaredNative((function.Name, 1))
                || !function.Clauses.All(row => row is { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer }] }))
            {
                return 0;
            }

            // All normal results of arithmetic are numbers, even when an
            // unknown operand can also give rise to badarith.
            return HasOnlyLocalCalls(
                function,
                1,
                (_, call) => call.Arguments is [
                Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply }
            ]
            ) ? NumberTypeBits : 0;
        }

        private bool TryEmitJoinedLookup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable key],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable index] }, Expr.Literal fallback]
                                } read,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call
                                            {
                                                Arguments: [var initial, var option]
                                            } produce
                                        },
                                            Expr.Call
                                        {
                                            Arguments: [Expr.Tuple { Items: [Expr.Literal name, Expr.Variable id] }, Expr.Variable fresh]
                                        } store,
                                            Expr.Variable stored
                                        ]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable cached],
                                    Body: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Patterns.Count: 0, Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable checkedValue,
                                                Right: Expr.Literal { Value: Integer bound }
                                            },
                                            Body: Expr.Variable original
                                        },
                                        {
                                            Patterns.Count: 0, Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                            Body: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                                Left: Expr.Variable adjusted, Right: Expr.Literal { Value: Integer offset }
                                            } operation
                                        }
                                            ]
                                    }
                                }
                                ]
                            }
                        },
                        Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } tail
                    ]
                    }
                }
            ] || !DistinctBindings(
                input,
                key,
                result,
                binding
            ) || !DistinctBindings(
                input,
                key,
                result,
                cached
            )
                || index.Name != key.Name || id.Name != key.Name || binding.Name != stored.Name || binding.Name != fresh.Name
                || checkedValue.Name != cached.Name || cached.Name != adjusted.Name || original.Name != cached.Name
                || first.Name != input.Name || second.Name != result.Name
                || !AttributeLiteral.TryNormalizeConstant(initial, out var value)
                || !AttributeLiteral.TryNormalizeConstant(option, out var argument)
                || !TryResolveOrdinaryCallTarget(read, out var lookup)
                || !TryResolveOrdinaryCallTarget(produce, out var source)
                || !TryResolveOrdinaryCallTarget(store, out var effect)
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            int hit = Label();
            int adjust = Label();
            int join = Label();
            EmitFrameAllocation(2, 3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(fallback.Value, 1);
            var previous = EmitBranchCall(read with { Module = lookup }, location);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(0, absent.Name, hit);
            owner.EmitConstant(argument, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(value, 0);
            var produced = EmitBranchCall(produce with { Module = source }, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(name.Value);
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(store with { Module = effect }, produced);
            ReloadOutgoingY(1, 1);
            JumpTo(join);

            Mark(hit);
            owner.Op(IsGreaterOrEqual, LabelTag, adjust);
            owner.LiteralOperand(bound);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            JumpTo(join);
            Mark(adjust);
            owner.EmitArithmeticLine(operation.SourceLine, ref previous);
            EmitCheckedArithmetic(operation.Operator, 1);
            owner.EmitTypedRegister(0, AnyTypeBits, lower: TermOrderLowerBound(bound));
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 1);

            Mark(join);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), previous, 3);

            return true;
        }
    }
}
