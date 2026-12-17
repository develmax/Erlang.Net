using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedTuplePair(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !CanUseEntryTypeFacts()
                || function.Clauses is not [var specialized, { Guard: null } ordinary]
                || Read(specialized, true) is not { } first || Read(ordinary, false) is not { } second
                || !first.Tag.Equals(second.Tag) || first.Size != second.Size || first.Index != second.Index)
            {
                return false;
            }

            int alternate = Label();
            EmitDetailRecordTest(
                0,
                first.Size,
                first.Tag,
                failure
            );
            owner.EmitTuplePart(0, first.Index, 1);
            EmitTupleArityGuard(1, 3, failure);
            owner.EmitTuplePart(0, first.Index + 1, 2);
            owner.EmitTuplePart(0, first.Index + 2, 0);
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitTuplePart(1, 1, 4);
            owner.EmitTuplePart(1, 2, 1);
            owner.Op(IsFunction, LabelTag, alternate);
            owner.Operand(XRegisterTag, 4);
            Emit(first.Length, first.Prefix);
            Mark(alternate);
            Emit(second.Length, second.Prefix);

            return true;

            (Atom Tag, int Size, int Index, Expr.Call Length, int[] Prefix)? Read(Clause row, bool guarded)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } shape],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.Tuple value },
                        Expr.Tuple { Items: [Expr.Tuple a, Expr.Tuple b] }]
                        }
                    }
                    || a.Items.Count != b.Items.Count || a.Items.Count < 3
                    || a.Items[^2] is not Expr.Call { Function: AutoImportNames.Length } length || !owner.ResolvesErlangBif(length)
                    || a.Items[^1] is not Expr.Variable lhs || b.Items[^1] is not Expr.Variable rhs
                    || lhs.Name != local.Name || rhs.Name != local.Name)
                {
                    return null;
                }

                int index = shape.Items.ToList().FindIndex(item => item is Erlang.Pattern.Tuple);
                if (index < 1 || index + 2 >= shape.Items.Count
                    || shape.Items[index] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable subject, Erlang.Pattern.Variable args] }
                    || shape.Items[index + 1] is not Erlang.Pattern.Variable field || shape.Items[index + 2] is not Erlang.Pattern.Variable info
                    || shape.Items.Skip(1).Take(index - 1).Concat(shape.Items.Skip(index + 3)).Any(item => !IsEffectWildcard(item))
                    || !DistinctBindings(
                        local,
                        key,
                        subject,
                        args,
                        field,
                        info
                    ) || !MatchesVariables(
                        value.Items,
                        key,
                        field,
                        info
                    )
                    || !MatchesVariables(length.Arguments, args) || b.Items[^2] is not Expr.Variable list || list.Name != args.Name
                    || guarded && !IsUnaryEntryTest(row.Guard, AutoImportNames.IsFunction, subject))
                {
                    return null;
                }

                var names = new Dictionary<string, int> { [key.Name] = 3, [subject.Name] = 4 };
                var registers = new List<int>();
                for (int i = 0; i < a.Items.Count - 2; i++)
                {
                    if (a.Items[i] is not Expr.Variable left || b.Items[i] is not Expr.Variable right
                        || left.Name != right.Name || !names.TryGetValue(left.Name, out int slot))
                    {
                        return null;
                    }

                    registers.Add(slot);
                }

                return (tag, shape.Items.Count, index, length, registers.ToArray());
            }

            void Emit(Expr.Call length, int[] prefix)
            {
                EmitOwnedRecordHeap(4, 5);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.EmitCallLine(length, location);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 5);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                EmitOwnedRecordHeap(2 * (prefix.Length + 3) + 3, 5);
                Product(2, 2);
                Product(1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);

                void Product(int argument, int target)
                {
                    owner.EmitTupleHeader(XRegisterTag, prefix.Length + 2, target);
                    foreach (var field in prefix)
                    {
                        owner.Operand(XRegisterTag, field);
                    }
                    owner.Operand(XRegisterTag, argument);
                    owner.Operand(XRegisterTag, 0);
                }
            }
        }

        private bool TryEmitOptionalTaggedPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value, Erlang.Pattern.Variable tail] }],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable test, Right: Expr.Literal bound },
                            Body: Expr.List
                            {
                                Items: [
                                Expr.Tuple { Items: [Expr.Literal first, Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call transform, Right: Expr.Literal suffix }] },
                                Expr.Tuple { Items: [Expr.Literal second, Expr.Variable saved] }], Tail: Expr.Variable rest
                            }
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable skip }]
                    }
                },
                { Guard: null, Patterns: [var wildcard], Body: var empty }]
                || !IsEffectWildcard(wildcard) || !IsNilExpression(empty) || !DistinctBindings(key, value, tail)
                || test.Name != value.Name || saved.Name != value.Name || rest.Name != tail.Name || skip.Name != tail.Name
                || !MatchesVariables(transform.Arguments, key) || !TryResolveOrdinaryCallTarget(transform, out _))
            {
                return false;
            }

            int unchanged = Label();
            int reject = Label();
            EmitTupleArityGuard(0, 3, reject);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.Op(IsLess, LabelTag, unchanged);
            owner.LiteralOperand(bound.Value);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(2, 1);
            owner.EmitTuplePart(0, 0, 0);
            EmitBranchCall(transform, location);
            owner.EmitConstant(suffix.Value, 1);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(2 * (3 + ConsHeapWords), 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(second.Value);
            owner.Operand(YRegisterTag, 0);
            EmitListCell(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(first.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.EmitFrameReturn(2);
            Mark(unchanged);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(reject);
            owner.EmitLiteralReturn(Nil.Value);

            return true;
        }
    }
}
