using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedEffects(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [var first, ..] } clause])
            {
                return false;
            }

            Erlang.Pattern.Variable? retained = null;
            if (first is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var whole, out first) || IsWildcard(whole))
                {
                    return false;
                }

                retained = whole;
            }

            if (first is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || !IndependentVariables(tuple.Items.Skip(1).Concat(clause.Patterns.Skip(1)), retained is null ? [] : [retained])
                || clause.Body is not Expr.Sequence { Items: [var before, var after] })
            {
                return false;
            }

            if (retained is not null && after is Expr.Variable back && back.Name == retained.Name
                && before is Expr.Call { Arguments: [Expr.Variable table, var payload] } effect
                && clause.Patterns is [_, Erlang.Pattern.Variable key, ..] && !IsWildcard(key) && function.Arity is 2 or 3
                && TryResolveOrdinaryCallTarget(effect, out _))
            {
                if (function.Arity == 3)
                {
                    if (clause.Patterns[2] is not Erlang.Pattern.Variable item || IsWildcard(item)
                        || payload is not Expr.Tuple { Items: [var inner, Expr.Variable recordValue] } || recordValue.Name != item.Name)
                    {
                        return false;
                    }

                    payload = inner;
                }

                if (payload is not Expr.Call { Arguments: [Expr.Variable argument, Expr.Variable descriptor] } convert
                    || argument.Name != key.Name || !TryResolveOrdinaryCallTarget(convert, out _)
                    || ReadIndependentFields(new Erlang.Pattern.Tuple(tuple.Items.Skip(1).ToArray()), []) is not { } indices
                    || !indices.TryGetValue(table.Name, out int id) || !indices.TryGetValue(descriptor.Name, out int spec))
                {
                    return false;
                }

                int size = function.Arity;
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    tuple.Items.Count
                );
                EmitFrameAllocation(size, size);
                if (size == 3)
                {
                    SaveOutgoingX(2, 1);
                }

                SaveOutgoingX(0, size - 1);
                SaveRequestField(0, id + 1, 0);
                owner.EmitTuplePart(0, spec + 1, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var previous = EmitBranchCall(convert, location);
                if (size == 3)
                {
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 1);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                ReloadOutgoingY(0, 0);
                EmitRangeTrim(size - 1, 1);
                EmitBranchCall(effect, previous);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (ReadSingleTupleField(tuple) is not { Field: Erlang.Pattern.Variable member } field
                || after is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable projected, ..] } read,
                    Clauses: [{ Guard: null } found, { Guard: null } otherwise]
                }
                || projected.Name != member.Name || read.Arguments.Count != function.Arity || function.Arity > 2
                || !TryResolveOrdinaryCallTarget(read, out _))
            {
                return false;
            }

            var names = new List<string> { member.Name };
            if (function.Arity == 2)
            {
                if (clause.Patterns[1] is not Erlang.Pattern.Variable input || IsWildcard(input)
                    || read.Arguments[1] is not Expr.Variable sent || sent.Name != input.Name)
                {
                    return false;
                }

                names.Add(input.Name);
            }

            if (retained is null && names.Count == 2 && ReadNoticeArguments(before, names.ToArray()) is { } notice
                && found is
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: null }],
                    Body: Expr.Tuple { Items: [Expr.Literal status, Expr.Variable value] }
                }
                && !IsWildcard(row) && row.Name == value.Name && !names.Contains(row.Name)
                && otherwise is { Patterns: [var miss], Body: Expr.Literal absent } && IsWildcard(miss))
            {
                int fallback = Label();
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    tuple.Items.Count
                );
                EmitFrameAllocation(2, 2, 2 * ConsHeapWords);
                SaveOutgoingX(1, 1);
                SaveRequestField(0, field.Index, 0);
                var previous = EmitShortNotice(notice, 0, location);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0, 1]);
                EmitBranchCall(read, previous);
                owner.EmitNonemptyList(0, fallback);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.Op(IsNil, LabelTag, fallback);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(status.Value);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(2);
                Mark(fallback);
                owner.EmitConstant(absent.Value, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            if (retained is null || found is not { Patterns: [Erlang.Pattern.Literal { Value: Atom end }], Body: Expr.Literal empty }
                || otherwise is not { Patterns: [Erlang.Pattern.Variable next], Body: Expr.Call resume }
                || IsWildcard(next) || names.Contains(next.Name) || next.Name == retained.Name
                || !MatchesVariables(resume.Arguments, retained, next) || resume.Module is not null || resume.DynamicRemote
                || !entries.TryGetValue((resume.Function, 2), out int resumeEntry))
            {
                return false;
            }

            if (function.Arity == 2)
            {
                names[0] = retained.Name;
            }

            if (ReadNoticeArguments(before, names.ToArray()) is not { } trace)
            {
                return false;
            }

            int more = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            EmitFrameAllocation(function.Arity, 2, function.Arity * ConsHeapWords);
            if (function.Arity == 2)
            {
                SaveOutgoingX(1, 0);
            }

            SaveOutgoingX(0, 1);
            if (function.Arity == 1)
            {
                SaveRequestField(0, field.Index, 0);
            }

            var last = EmitShortNotice(trace, function.Arity - 1, location);
            if (function.Arity == 2)
            {
                EmitSavedTuplePart(
                    1,
                    field.Index,
                    XRegisterTag,
                    0
                );
            }

            ReloadOutgoingY(0, function.Arity - 1);
            owner.EmitSlotKills([0]);
            last = EmitBranchCall(read, last);
            owner.EmitAtomTest(0, end.Name, more);
            owner.EmitConstant(empty.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(more);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(resume.Function, 2, resumeEntry), 2, 2);

            return true;
        }
    }
}
