using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Isolate the checked field operations that do not cross any call.
        // Consume each record in its own incoming register. Both head checks
        // precede destructive projections so a failure still sees the arguments.
        private bool TryEmitDirectRecordOperands(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Patterns: [var first, var second] } clause]
                || ReadEventRecord(first) is not { } left)
            {
                return false;
            }

            if (clause.Guard is null && clause.Body is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual,
                    Left: Expr.Variable a, Right: Expr.Variable b
                } test
                && left is { Alias: null, Fields.Count: 1 }
                && ReadEventRecord(second) is { Alias: null, Fields.Count: 1 } right
                && a.Name != b.Name && left.Fields.TryGetValue(a.Name, out int x)
                && right.Fields.TryGetValue(b.Name, out int y))
            {
                EmitDetailRecordTest(
                    0,
                    left.Count,
                    left.Tag,
                    failure
                );
                EmitDetailRecordTest(
                    1,
                    right.Count,
                    right.Tag,
                    failure
                );
                owner.EmitTuplePart(1, y, 1);
                owner.EmitTuplePart(0, x, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, test.Operator, 2));
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (left is not { Alias: { } original, Fields.Count: 0 }
                || second is not Erlang.Pattern.Variable value || !DistinctBindings(original, value)
                || ReadEntryTypeGuard(clause, clause.Guard) is not { Register: 1 } check
                || clause.Body is not Expr.RecordUpdate
                {
                    Value: Expr.Variable source,
                    Fields: [{ Value: Expr.Variable replacement } field]
                } update
                || update.Name != left.Tag.Name || update.Arity != left.Count || update.Arity >= RecordUpdateArityLimit
                || field.Index < 1 || field.Index >= update.Arity
                || source.Name != original.Name || replacement.Name != value.Name)
            {
                return false;
            }

            int type = check.Opcode switch
            {
                IsAtom => AtomTypeBits,
                IsTuple => TupleTypeBits,
                IsInteger => IntegerTypeBits,
                IsFloat => FloatTypeBits,
                _ => 0
            };
            if (type == 0)
            {
                return false;
            }

            EmitDetailRecordTest(
                0,
                left.Count,
                left.Tag,
                failure
            );
            owner.Op(check.Opcode, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                0,
                0,
                [(field.Index, XRegisterTag, 1, null)],
                operandType: type
            );
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
