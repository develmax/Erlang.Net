using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPartitionSelection(FunctionDefinition function)
        {
            if (function.Arity is not (1 or 2) || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Case
                        {
                            Value: Expr.Call { Arguments: [.., Expr.Variable suffix] } test, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable rows], Guard: var guard,
                                Body: Expr.Call { Arguments: [Expr.Variable list, Expr.Variable column] } apply
                            },
                            { Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Guard: null, Body: var fallback }
                ]
                        }]
                    } sequence
                } clause]
                || sequence.Items.Count != function.Arity + 1 || !HasUnconditionalParameters(clause)
                || !IsUnaryBif(guard, AutoImportNames.IsList, rows) || list.Name != rows.Name
                || !TryFoldSourceConstant(fallback, out var alternate)
                || !BindActionCall(ref apply) || !BindActionCall(ref test) || test.Module is not null
                || !HasProperPairColumn(
                    function,
                    0,
                    test,
                    missing
                ))
            {
                return false;
            }

            bool prefix = sequence.Items[0] is Expr.Match { Pattern: Erlang.Pattern.Variable };
            int index = prefix ? 1 : 0;
            if (sequence.Items[index] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                    },
                    Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg, var a, var b] } partition
                }
                || !IsNilExpression(a) || !IsNilExpression(b) || column.Name != left.Name || suffix.Name != right.Name
                || !localFunctions.TryGetValue((partition.Function, 3), out var split)
                || !ReadPartitionStep(
                    split,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _
                )
                || clause.Patterns[^1] is not Erlang.Pattern.Variable input || input.Name != arg.Name)
            {
                return false;
            }

            Expr.Call? transform = null;
            Term? key = null;
            if (function.Arity == 1)
            {
                if (prefix || !DistinctBindings(
                    input,
                    left,
                    right,
                    rows
                ) || test.Arguments is not [var literal, _]
                    || !TryFoldSourceConstant(literal, out key))
                {
                    return false;
                }
            }
            else
            {
                if (clause.Patterns[0] is not Erlang.Pattern.Variable first
                    || sequence.Items[1 - index] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed,
                        Value: Expr.Call { Arguments: [Expr.Variable from] } map
                    }
                    || !DistinctBindings(
                        first,
                        input,
                        left,
                        right,
                        changed,
                        rows
                    )
                    || !BindActionCall(ref map)
                    || from.Name != (prefix ? first : input).Name
                    || test.Arguments is not [Expr.Variable initial, var next, _] || initial.Name != changed.Name)
                {
                    return false;
                }

                if (prefix ? !TryFoldSourceConstant(next, out key) : next is not Expr.Variable part || part.Name != first.Name)
                {
                    return false;
                }

                transform = map;
            }

            int frame = key is null ? 3 : function.Arity;
            int miss = Label();
            var at = location;
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(0, 1);
            if (transform is not null)
            {
                SaveOutgoingX(1, 1);
                if (prefix)
                {
                    at = EmitBranchCall(transform, at);
                    ExchangeInput();
                }
                else
                {
                    SaveOutgoingX(0, 2);
                }
            }

            owner.EmitConstant(Nil.Value, 2);
            if (key is null)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            owner.EmitConstant(Nil.Value, 1);
            at = EmitBranchCall(partition, at);
            SaveRequestField(0, 0, 0);
            if (key is null)
            {
                ExchangeInput();
                at = EmitBranchCall(transform!, at);
                owner.Op(GetTupleElement, YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(XRegisterTag, 2);
                ReloadOutgoingY(2, 1);
            }
            else
            {
                owner.EmitTuplePart(0, 1, function.Arity);
                owner.EmitConstant(key, function.Arity - 1);
                if (prefix)
                {
                    ReloadOutgoingY(1, 0);
                }
            }

            if (frame > 1)
            {
                EmitFrameInitialization(1, frame);
            }

            at = EmitBranchCall(test, at);
            owner.Op(IsList, LabelTag, miss);
            owner.EmitTypedRegister(0, AtomTypeBits | ProperListTypeBits);
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(apply, frame, at);
            Mark(miss);
            // No successful equality edge materializes a literal on the list test's failure path.
            owner.EmitConstant(alternate, 0);

            owner.EmitFrameReturn(frame);

            return true;

            void ExchangeInput()
            {
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
