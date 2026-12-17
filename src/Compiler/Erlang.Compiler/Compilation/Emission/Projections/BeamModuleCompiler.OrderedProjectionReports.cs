using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record WrappedReport(
            ColumnListCall Format,
            Term Suffix,
            Expr.Call Send,
            Term Key
        );

        private WrappedReport? ReadWrappedReport(
            Expr.Match match,
            Expr.Call send,
            Erlang.Pattern.Variable origin,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable[] fields,
            params Erlang.Pattern.Variable[] extra
        )
        {
            if (match is not
                {
                    Pattern: Erlang.Pattern.Variable binding,
                    Value: Expr.List { Tail: null, Items: [var body, Expr.Variable same, ..] } list
                }
                || send.Arguments is not [Expr.Variable from, Expr.Literal key, Expr.Variable value]
                || !DistinctBindings([origin, data, binding, .. fields, .. extra]) || from.Name != origin.Name
                || binding.Name != value.Name || data.Name != same.Name || ReadColumnList(body, 1, fields.Length) is not { } format
                || !MatchesVariables(format.Values, fields) || !TryResolveOrdinaryCallTarget(send, out _)
                || ReadWrappedColumnSuffix(list, data, 1) is not { } suffix)
            {
                return null;
            }

            return new(
                format,
                suffix,
                send,
                key.Value
            );
        }

        private bool HasIncomingAtom(FunctionDefinition function, int position) =>
            !owner.IsDeclaredNative((function.Name, function.Arity)) && HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                site.Arguments[position] is Expr.Literal { Value: Atom }
                || site.Arguments[position] is Expr.Variable source && caller.Clauses.Any(clause =>
                    HasUnshadowedInvocation(clause, site) && clause.Guard is Expr.Call
                    {
                        Function: AutoImportNames.IsAtom, Arguments: [Expr.Variable test]
                    } guard
                        && owner.ResolvesErlangBif(guard) && test.Name == source.Name)
            );

        private void EmitWrappedReport(WrappedReport row, bool tail, BeamSourceLocation previous)
        {
            owner.EmitConstant(row.Format.Prefix[0], 0);
            var at = EmitBranchCall(row.Format.Call, previous);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, tail ? 0 : 1);
            owner.LiteralOperand(row.Suffix);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
            owner.EmitConstant(row.Key, 1);
            ReloadOutgoingY(tail ? 1 : 0, 0);
            if (tail)
            {
                EmitBranchTail(row.Send, 2, at);
            }
            else
            {
                EmitRangeTrim(2, 0);
                EmitBranchCall(row.Send, at);
            }
        }

        private bool TryEmitProtectedProjectionReports(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable data,
                        Erlang.Pattern.Variable origin, Erlang.Pattern.Tuple specific],
                    Body: Expr.Sequence { Items: [Expr.Match setup, Expr.Call log, Expr.Literal result] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal equal, Erlang.Pattern.Variable content,
                        Erlang.Pattern.Variable sender, Erlang.Pattern.Tuple general],
                    Body: Expr.Try
                    {
                        Body: Expr.Call action, Clauses: [], After: null, Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable type,
                                Erlang.Pattern.Variable reason, var stack]
                                }], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match recover, Expr.Call report]
                                }
                            }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c,
                        var ignored], Body: Expr.Call fallback
                }]
                || !key.Equals(equal.Value) || !IsWildcard(stack) || !DistinctBindings(a, b, c)
                || !IndependentVariables(
                    [ignored],
                    a,
                    b,
                    c
                ) || !MatchesVariables(
                    fallback.Arguments,
                    c,
                    a,
                    b
                )
                || !TryResolveOrdinaryCallTarget(fallback, out _) || !TryResolveOrdinaryCallTarget(action, out _)
                || ReadEventRecord(general) is not { Fields.Count: 2 } record || specific.Items.Count != record.Count
                || specific.Items[0] is not Erlang.Pattern.Literal tag || !tag.Value.Equals(record.Tag))
            {
                return false;
            }
            var fields = record.Fields.Values.OrderBy(index => index).ToArray();
            int i = fields[0];
            int j = fields[1];
            if (general.Items[i] is not Erlang.Pattern.Variable left || general.Items[j] is not Erlang.Pattern.Variable right
                || specific.Items[i] is not Erlang.Pattern.Tuple { Items.Count: >= 2 and <= 3 } nested
                || specific.Items[j] is not Erlang.Pattern.Literal sentinel
                || specific.Items.Where((_, n) => n > 0 && n != i && n != j).Any(item => !IsWildcard(item))
                || !IndependentVariables(nested.Items) || !MatchesVariables(action.Arguments, right, content)
                || ReadWrappedReport(
                    setup,
                    log,
                    origin,
                    data,
                    nested.Items.Cast<Erlang.Pattern.Variable>().ToArray()
                ) is not { } direct
                || ReadWrappedReport(
                    recover,
                    report,
                    sender,
                    content,
                    [left, right, type, reason]
                ) is not { } caught)
            {
                return false;
            }

            int guarded = Label();
            int failed = Label();
            int other = Label();
            owner.EmitAtomTest(
                0,
                key.Name,
                other,
                HasIncomingAtom(function, 0) ? AtomTypeBits : 0
            );
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                3,
                record.Tag,
                record.Count
            );
            owner.EmitTuplePart(3, i, 0);
            owner.EmitTuplePart(3, j, 3);
            int size = nested.Items.Count;
            owner.EmitTupleCheck(0, size, guarded);
            owner.Op(ExactEqualTest, LabelTag, guarded);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(sentinel.Value);
            EmitFrameAllocation(3, 2, size * ConsHeapWords);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            for (int n = 0; n < size; ++n)
            {
                owner.EmitTuplePart(0, n, n + 1 == size ? 0 : n + 1);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int n = size - 1; n > 0; --n)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, n), 0, n == 1 ? 1 : 0);
            }
            EmitWrappedReport(direct, false, location);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(guarded);
            EmitFrameAllocation(4, 5);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, failed);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(action, location);
            owner.Op(TryEnd, YRegisterTag, 4);
            owner.EmitFrameReturn(5);
            Mark(failed);
            owner.Op(TryCase, YRegisterTag, 4);
            EmitOwnedRecordHeap(4 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(3, 2);
            EmitWrappedReport(caught, true, location);
            Mark(other);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(fallback, location);

            return true;
        }
    }
}
