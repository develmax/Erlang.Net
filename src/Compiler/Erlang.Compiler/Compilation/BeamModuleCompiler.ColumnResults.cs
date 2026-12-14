using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Equal projections can share a select target only while the original
        // argument survives every failing guard. Defer the read until after
        // the tag selection instead of materializing it on every edge.
        private bool TryEmitSelectedFieldGuard(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable tested, Clauses: [_, _, ..,
                        { Patterns: [Erlang.Pattern.Variable other], Guard: Expr.Call check, Body: Expr.Variable returned }]
                    } choice
                }]
                || tested.Name != input.Name || !DistinctBindings(input, other) || other.Name != returned.Name
                || !IsUnaryBif(check, AutoImportNames.IsList, other))
            {
                return false;
            }

            int width = 0;
            var tags = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, .., Erlang.Pattern.Variable value] } tuple],
                        Guard: Expr.Call guard, Body: Expr.Variable result
                    }
                    || value.Name != result.Name || !IsUnaryBif(guard, AutoImportNames.IsList, value)
                    || !tuple.Items.Skip(1).All(p => p is Erlang.Pattern.Variable)
                    || !IndependentVariables(tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>(), input)
                    || IsWildcard(value) || !tags.Add(key) || width != 0 && tuple.Items.Count != width)
                {
                    return false;
                }

                width = tuple.Items.Count;
            }

            int fallback = Label();
            int project = Label();
            int reject = Label();
            owner.EmitTupleCheck(0, width, fallback);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, fallback, tags.Select(key => (key, project)));
            Mark(project);
            owner.EmitTuplePart(0, width - 1, 1);
            owner.Op(IsList, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            owner.Op(IsList, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(choice, reject, 0);

            return true;
        }

        // Dispatch on a literal field without losing the original tuple on
        // the default edge. All remaining call operands must be pure constants.
        private bool TryEmitLiteralFieldDefault(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable tested, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom key }, .., Erlang.Pattern.Literal field] } tuple],
                            Body: var result
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Call { Arguments: [Expr.Variable original, _, _, ..] } call }
                ]
                    }
                }] || input.Name != tested.Name || input.Name != original.Name || IsWildcard(input) || !IsEffectWildcard(any)
               || !tuple.Items.Skip(1).SkipLast(1).All(p => p is Erlang.Pattern.Variable)
               || !IndependentVariables(tuple.Items.Skip(1).SkipLast(1).Cast<Erlang.Pattern.Variable>(), input)
               || !TryFoldSourceConstant(result, out var success) || !HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            List<Term> values = [];
            foreach (var argument in call.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(argument, out var literal))
                {
                    return false;
                }

                values.Add(literal);
            }

            int fallback = Label();
            owner.Op(IsTaggedTuple, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.LiteralOperand(key);
            owner.EmitTuplePart(0, tuple.Items.Count - 1, 1);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(field.Value);
            owner.EmitConstant(success, 0);
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            for (int i = values.Count; i > 0; i--)
            {
                owner.EmitConstant(values[i - 1], i);
            }

            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitCheckedColumnResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Value: Expr.Variable tested, Pattern: Erlang.Pattern.Tuple
                            { Items: [var tag, Erlang.Pattern.Variable context, Erlang.Pattern.Variable input] }
                        } read,
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, var constant] } call,
                            Clauses: [
                            { Guard: null, Patterns: [var selected], Body: var result },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Call
                                {
                                    Arguments: [Expr.Variable info, Expr.Tuple
                                    { Items: [Expr.Literal reason, Expr.Variable text] }]
                                } fail
                            }
                        ]
                        }
                ]
                    }
                }] || !IsEffectWildcard(any) || original.Name != tested.Name || context.Name != info.Name
                || source.Name != input.Name || text.Name != input.Name || !DistinctBindings(original, context, input)
                || !HasOrdinaryClosedTryTarget(fail) || !BindActionCall(ref call) || !TryFoldSourceConstant(constant, out var argument))
            {
                return false;
            }

            Action<int>? finish;
            if (selected is Erlang.Pattern.List { Items.Count: > 0, Tail: null } list
                && list.Items.Count < FirstReservedXRegister && list.Items.All(p => p is Erlang.Pattern.Variable)
                && result is Expr.RecordConstruction { Wildcard: null } record
                && RecordExpressions.Create(record) is Expr.Tuple { Items: [Expr.Literal recordTag, ..] } tuple
                && MatchesVariables(tuple.Items.Skip(1).ToArray(), list.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                && IndependentVariables(
                    list.Items.Cast<Erlang.Pattern.Variable>(),
                    original,
                    context,
                    input
                )
                && tag is Erlang.Pattern.Literal { Value: Atom })
            {
                finish = failed =>
                {
                    for (int i = 0; i < list.Items.Count; i++)
                    {
                        owner.EmitNonemptyList(0, failed);
                        owner.EmitListParts(
                            0,
                            XRegisterTag,
                            i + 1,
                            XRegisterTag,
                            0
                        );
                    }

                    owner.Op(IsNil, LabelTag, failed);
                    owner.Operand(XRegisterTag, 0);
                    EmitOwnedRecordHeap(tuple.Items.Count + 1, tuple.Items.Count);
                    owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 0);
                    owner.LiteralOperand(recordTag.Value);
                    for (int i = 1; i < tuple.Items.Count; i++)
                    {
                        owner.Operand(XRegisterTag, i);
                    }
                };
            }
            else if (selected is Erlang.Pattern.Literal { Value: Atom status } && result is Expr.Variable returned
                && returned.Name == input.Name && tag is Erlang.Pattern.Variable marker
                && IndependentVariables(
                    [marker],
                    original,
                    context,
                    input
                )
                && HasOrdinaryClosedTryTarget(call) && localFunctions.TryGetValue((call.Function, 2), out var producer)
                && producer.Clauses.All(row => row.Body is Expr.Literal { Value: Atom }
                    || row.Body is Expr.Call { DynamicRemote: false, Module: null, Arguments.Count: 2 } self
                        && self.Function == call.Function))
            {
                finish = failed =>
                {
                    owner.Op(ExactEqualTest, LabelTag, failed);
                    owner.EmitTypedRegister(0, AtomTypeBits);
                    owner.LiteralOperand(status);
                    ReloadOutgoingY(0, 0);
                };
            }
            else
            {
                return false;
            }

            int reject = Label();
            int wrong = Label();
            if (tag is Erlang.Pattern.Literal literal)
            {
                owner.Op(IsTaggedTuple, LabelTag, wrong);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.LiteralOperand(literal.Value);
            }
            else
            {
                owner.EmitTupleCheck(0, 3, wrong);
            }

            EmitFrameAllocation(1, 2);
            for (int i = 1; i <= 2; i++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, i);
                owner.Operand(YRegisterTag, 2 - i);
            }

            owner.EmitConstant(argument, 1);
            ReloadOutgoingY(0, 0);
            var previous = EmitBranchCall(call, location);
            finish(reject);
            owner.EmitFrameReturn(2);
            Mark(reject);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(reason.Value);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                fail,
                null,
                [],
                []
            ), previous, 2);
            EmitColumnMatchFailure(
                wrong,
                read,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
