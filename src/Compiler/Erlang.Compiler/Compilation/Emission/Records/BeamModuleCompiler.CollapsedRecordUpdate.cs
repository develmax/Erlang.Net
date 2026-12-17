using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCollapsedRecordUpdate(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable list], Guard: { } guard, Body: var result },
                {
                    Patterns: [Erlang.Pattern.Variable baseRecord, var nil], Guard: null, Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable initial, Fields: [{ Value: var replacement } reset]
                    } empty
                },
                {
                    Patterns: [Erlang.Pattern.Variable changed, Erlang.Pattern.Variable items], Guard: null, Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable target, Fields: [{ Value: Expr.Variable values } field]
                    } update
                }]
                || !DistinctBindings(input, list) || !DistinctBindings(changed, items) || IsWildcard(baseRecord)
                || !IsEmptyListPattern(nil) || baseRecord.Name != initial.Name || changed.Name != target.Name
                || items.Name != values.Name || update.Arity != empty.Arity || update.Name != empty.Name || field.Index != reset.Index
                || !TryFoldSourceConstant(result, out var answer) || !TryFoldSourceConstant(replacement, out var defaultValue)
                || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            var fields = new List<(Expr.RecordAccess Access, Atom Empty)>();
            bool checksList = false;
            if (!Read(guard) || !checksList || fields.Count == 0
                || !HasOnlyLocalCalls(function, 2, (caller, call) =>
                    IsFreshFoldExit(
                        caller,
                        call,
                        update.Name,
                        update.Arity,
                        field.Index,
                        defaultValue
                    )))
            {
                return false;
            }

            int keep = Label();
            int apply = Label();
            foreach (var (access, expected) in fields)
            {
                owner.EmitTuplePart(0, access.Index, 2);
                owner.EmitAtomTest(2, expected.Name, keep);
            }

            owner.Op(IsNil, LabelTag, apply);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.EmitLiteralReturn(answer);
            Mark(keep);
            owner.Op(IsNil, LabelTag, apply);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.instructions.WriteByte(Return);

            // An empty replacement repeats the prior field exactly. Only the
            // nonempty branch allocates and updates the transferred record.
            Mark(apply);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                0,
                0,
                [(field.Index, XRegisterTag, 1, null)],
                unique: true,
                operandType: ConsTypeBits
            );
            owner.instructions.WriteByte(Return);

            return true;

            bool Read(Expr test)
            {
                if (checksList)
                {
                    return false;
                }
                if (test is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                {
                    return Read(conjunction.Left) && Read(conjunction.Right);
                }
                if (test is Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable value, Right: var rhs }
                    && value.Name == list.Name && IsNilExpression(rhs))
                {
                    checksList = true;

                    return true;
                }
                if (ReadFoldGuard(test) is not { } pair || !IsFoldField(
                    pair.Access,
                    input.Name,
                    update.Name,
                    update.Arity
                ))
                {
                    return false;
                }

                fields.Add(pair);

                return true;
            }
        }

    }
}
