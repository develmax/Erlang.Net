using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitForwardedProjectionAppend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable root, Erlang.Pattern.Variable tail, _, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.RecordAccess { Value: Expr.Variable source } field },
                        Expr.Match { Pattern: Erlang.Pattern.Tuple pair, Value: Expr.RecordAccess { Value: Expr.RecordAccess parent } nested } match,
                        Expr.Match { Pattern: Erlang.Pattern.Variable line, Value: var body }, Expr.Call effect, Expr.Call exit]
                    }
                } row]
                || source.Name != root.Name || !SameRecord(field, parent) || !HasDominatingRecordRead(function, 0, field)
                || !MatchesVariables(effect.Arguments, root, line) || !MatchesVariables(exit.Arguments, root, line)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(exit, out _)
                || !IndependentVariables(row.Patterns.Concat(pair.Items), value, line) || IsWildcard(value) || IsWildcard(line)
                || row.Patterns.Any(IsWildcard) || function.Arity >= FirstReservedXRegister
                || body is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable element })
                return false;

            int position = pair.Items.ToList().FindIndex(p => p is Erlang.Pattern.Variable found && found.Name == element.Name);
            if (position < 0 || element.Name == VariableScopeNames.Wildcard)
                return false;

            int slots = function.Arity;
            var names = new[] { element.Name }.Concat(row.Patterns.Skip(2).Cast<Erlang.Pattern.Variable>().Select(p => p.Name)).Append(value.Name);
            var joins = new List<(Expr.Binary Operation, Term[] Cells)>();
            foreach (string name in names)
            {
                if (body is not Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable item, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var prefix, Right: var next
                        }
                    } join || item.Name != name
                    || AppendPrefix(prefix) is not { Count: > 0 } cells || ReadConstantArguments(cells) is not { } constants)
                    return false;

                joins.Add((join, constants));
                body = next;
            }

            if (body is not Expr.Variable right || right.Name != tail.Name)
                return false;

            int badPair = Label();
            int badRecord = Label();
            int temp = function.Arity;
            owner.EmitTuplePart(0, parent.Index, temp);
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                temp,
                Term.A(nested.Name),
                nested.Arity
            );
            owner.EmitTuplePart(temp, nested.Index, temp);
            EmitTupleArityGuard(temp, pair.Items.Count, badPair);
            EmitFrameAllocation(temp + 1, slots, ConsHeapWords * joins[^1].Cells.Length);
            SaveOutgoingX(temp, 0);
            for (int i = slots - 1; i >= 2; i--)
                SaveOutgoingX(i, i - 1);

            SaveOutgoingX(0, slots - 1);
            var at = location;
            for (int i = joins.Count - 1; i >= 0; i--)
            {
                var (operation, cells) = joins[i];
                if (i == joins.Count - 1)
                {
                    for (int k = cells.Length - 1; k >= 0; k--)
                        EmitBranchCons(() => owner.LiteralOperand(cells[k]), k == cells.Length - 1 ? 1 : 0, k == 0 ? 1 : 0);

                    owner.EmitTuplePart(
                        slots - 1,
                        field.Index,
                        0,
                        YRegisterTag
                    );
                }
                else
                {
                    EmitAppendPrefixInX1(cells);
                    if (i == 0)
                    {
                        owner.EmitTuplePart(
                            0,
                            position,
                            0,
                            YRegisterTag
                        );
                        EmitRangeTrim(slots - 2, 2);
                    }
                    else
                    {
                        ReloadOutgoingY(i, 0);
                        ClearDetailSlots(i);
                    }
                }

                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitAppend();
            }

            SaveOutgoingX(0, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(exit, 2, at);
            Mark(badPair);
            var failed = new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine);
            if (failed.Line > 0)
                owner.EmitLine(failed);

            owner.Op(BadMatch, XRegisterTag, temp);
            Mark(badRecord);
            var checkedAt = new BeamSourceLocation(nested.PreprocessorFile ?? location.File, nested.SourceLine);
            if (checkedAt.Line > 0 && checkedAt != failed)
                owner.EmitLine(checkedAt);

            owner.Op(BadRecord, XRegisterTag, temp);

            return true;
        }
    }
}
