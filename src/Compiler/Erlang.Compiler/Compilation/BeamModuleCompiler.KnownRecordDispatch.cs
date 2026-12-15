using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSingleColumnDispatch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Tuple tuple, ..] }, _, ..]
                || !ReadOnlyField(tuple, out int field, out var tag))
            {
                return false;
            }

            bool SameColumn(Erlang.Pattern.Tuple row) =>
                row.Items.Count == tuple.Items.Count && ReadOnlyField(row, out int column, out var key)
                && column == field && key.Equals(tag);

            void SelectColumn(int miss)
            {
                if (!HasProvenRecordInput(
                    function,
                    0,
                    tag.Name,
                    tuple.Items.Count
                ))
                {
                    EmitDetailRecordTest(
                        0,
                        tuple.Items.Count,
                        tag,
                        miss
                    );
                }

                // All other fields and the carrier itself are dead on
                // every remaining edge, including the literal default.
                owner.EmitTuplePart(0, field, 0);
            }

            if (function.Arity == 1 && function.Clauses.Count >= 4
                && function.Clauses[^1] is { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var fallback }
                && AttributeLiteral.TryNormalizeConstant(fallback, out var value))
            {
                var rows = function.Clauses.ToArray();
                for (int index = 0; index < rows.Length - 1; index++)
                {
                    if (rows[index].Patterns is not [Pattern.Tuple row] || !SameColumn(row))
                    {
                        return false;
                    }

                    rows[index] = rows[index] with { Patterns = [row.Items[field]] };
                }
                if (!HasLiteralDispatchKeys(rows.SkipLast(1), value))
                {
                    return false;
                }

                owner.EmitLiteralDispatch(
                    rows,
                    location,
                    emitComputedFallback: () =>
                    {
                        owner.EmitConstant(value, 0);
                        owner.instructions.WriteByte(Return);
                    },
                    prepareSelector: SelectColumn
                );

                return true;
            }

            if (tuple.Items[field] is not Pattern.Literal { Value: Atom special }
                || function.Clauses is not [
                {
                    Patterns: [_, Pattern.Variable context],
                    Body: Expr.Call { Arguments: [var immediate, Expr.Variable first] } direct
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple retry, Pattern.Variable saved],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }],
                            Body: Expr.Call { Arguments: [var replacement, Expr.Variable original] } other
                        },
                        { Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable returned }
                            ]
                    }
                }
                ] || !SameColumn(retry) || retry.Items[field] is not Pattern.Variable key
                || !DistinctBindings(key, saved, result) || first.Name != context.Name || saved.Name != original.Name
                || result.Name != returned.Name || !MatchesVariables(lookup.Arguments, key, saved)
                || !TryFoldSourceConstant(immediate, out var fast) || !TryFoldSourceConstant(replacement, out var alternate)
                || !TryResolveOrdinaryCallTarget(direct, out _) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !TryResolveOrdinaryCallTarget(other, out _))
            {
                return false;
            }

            SelectColumn(failure);
            int probe = Label();
            int done = Label();
            owner.EmitAtomTest(0, special.Name, probe);
            owner.EmitConstant(fast, 0);
            EmitPreparedTail(direct, location);
            Mark(probe);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(lookup, location);
            owner.EmitAtomTest(0, absent.Name, done);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(alternate, 0);
            EmitBranchTail(other, 1, at);
            Mark(done);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitKnownRecordDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple tuple, Pattern.Variable argument],
                    Body: Expr.Call { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false } call
                },
                { Guard: null, Body: Expr.Literal { Value: Atom result } } fallback
            ] || tuple.Items is not [Pattern.Literal { Value: Atom tag }, ..]
                || argument.Name == VariableScopeNames.Wildcard || !MatchesDetailArguments(call, argument)
                || !HasUnconditionalParameters(fallback))
            {
                return false;
            }

            int field = -1;
            Atom? key = null;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                switch (tuple.Items[index])
                {
                    case Pattern.Literal { Value: Atom value } when key is null:
                        field = index;
                        key = value;
                        break;
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    default:
                        return false;
                }
            }

            if (key is null || !HasOnlyLocalCalls(
                function,
                2,
                (caller, invocation) =>
                invocation.Arguments[0] is Expr.Variable record
                && (invocation.Arguments[1] is Expr.RecordAccess { Value: Expr.Variable checkedRecord } access
                    && checkedRecord.Name == record.Name && access.Name == tag.Name && access.Arity == tuple.Items.Count
                    || caller.Clauses.Any(clause => clause.Body is Expr.Sequence sequence
                        && sequence.Items.Any(item => ReferenceEquals(item, invocation))
                        && clause.Patterns.Any(pattern => pattern is AliasPattern
                        {
                            Left: Pattern.Tuple typed, Right: Pattern.Variable alias
                        } && alias.Name == record.Name && typed.Items.Count == tuple.Items.Count
                          && typed.Items[0] is Pattern.Literal { Value: Atom actual } && actual.Equals(tag))))
            ))
            {
                return false;
            }

            int other = Label();
            owner.EmitTuplePart(0, field, 0);
            owner.EmitAtomTest(0, key.Name, other);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module!, call.Function, 1));
            Mark(other);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
