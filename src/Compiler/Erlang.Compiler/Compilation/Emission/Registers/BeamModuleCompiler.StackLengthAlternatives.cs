using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StackElementReport(Expr.Call Target, Expr.Call Field, Term Detail)
        {
            internal bool Matches(StackElementReport item) =>
                Target.Function == item.Target.Function && Detail.Equals(item.Detail)
                && Field.SourceLine == item.Field.SourceLine && Field.PreprocessorFile == item.Field.PreprocessorFile
                && ((Expr.Literal)Field.Arguments[0]).Value.Equals(((Expr.Literal)item.Field.Arguments[0]).Value);
        }

        // All the guards inspect the same field. A failed projection or
        // length check enters the last alternative without proving a tuple.
        // Only a successful length test can share the typed error path.
        private bool TryEmitGuardedStackAlternatives(FunctionDefinition function, StackReduction fallback)
        {
            if (fallback.Key is not null || fallback.Values.Length != 1
                || PlanStackAction(fallback, true, true) is not { } finish)
            {
                return false;
            }

            StackElementReport? absent = null;
            StackElementReport? rejected = null;
            var rows = new SortedDictionary<Atom, (Expr.Call Target, Expr.Call Head, Integer Index, Integer Length, Term?[] Fields)>(
                AtomDispatchOrder
            );
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadStackReduction(row) is not
                    {
                        Key: { } key, Values: [var entry], Result: Expr.If
                        {
                            Clauses: [
                            { Guard: { } valid, Body: var success },
                            { Guard: { } empty, Body: Expr.Call missing },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call other }]
                        }
                    } action
                    || ReadLength(valid, entry.Name) is not { } yes || yes.Count.Value <= 0
                    || ReadLength(empty, entry.Name) is not { } no || !no.Count.Value.IsZero || !yes.Field.Equals(no.Field)
                    || ReadReport(missing, entry.Name) is not { } first || ReadReport(other, entry.Name) is not { } last
                    || absent is not null && !absent.Matches(first) || rejected is not null && !rejected.Matches(last)
                    || ExpandStackRecords(success) is not Expr.Tuple tuple)
                {
                    return false;
                }

                Expr.Call? head = null;
                var fields = new Term?[tuple.Items.Count];
                for (int i = 0; i < fields.Length; i++)
                {
                    var field = tuple.Items[i];
                    if (TryFoldSourceConstant(field, out var constant))
                    {
                        fields[i] = constant;
                    }
                    else if (head is null && field is Expr.Call
                    {
                        Function: AutoImportNames.Hd, Arguments: [Expr.Call select]
                    } hd && owner.ResolvesErlangBif(hd) && yes.Field.Equals(Index(select, entry.Name)))
                    {
                        head = hd;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (head is null || !rows.TryAdd(key, (action.Target, head, yes.Field, yes.Count, fields)))
                {
                    return false;
                }

                absent = first;
                rejected = last;
            }

            if (absent is null || rejected is null || rows.Count < 2)
            {
                return false;
            }

            var labels = rows.Keys.Reverse().ToDictionary(key => key, _ => (Start: Label(), Valid: Label()));
            int nil = Label();
            int miss = Label();
            int next = Label();
            owner.EmitMembershipSelect(1, next, rows.Keys.Select(key => ((Term)key, labels[key].Start)));
            var previous = location;
            foreach (var (key, row) in rows.Reverse())
            {
                var (start, valid) = labels[key];
                Mark(start);
                owner.EmitListParts(
                    3,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitElementInstruction(miss);
                owner.LiteralOperand(row.Index);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitReductionLength(
                    miss,
                    ReductionArgumentCount,
                    3,
                    ReductionArgumentCount
                );
                owner.EmitMembershipSelect(
                    ReductionArgumentCount,
                    miss,
                    [(Term.I(0), nil), (row.Length, valid)],
                    IntegerTypeBits,
                    (0, ListLengthTypeMaximum)
                );
                Mark(valid);
                owner.EmitCallLine(row.Head, previous);
                previous = CallLocation(row.Head, previous);
                EmitStackHead(
                    row.Head,
                    3,
                    false,
                    false
                );
                EmitOwnedRecordHeap(row.Fields.Length + 1 + ConsHeapWords, ReductionArgumentCount);
                owner.EmitTupleHeader(XRegisterTag, row.Fields.Length);
                foreach (var value in row.Fields)
                {
                    if (value is null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(value);
                    }
                }

                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)row.Target.Arguments[0],
                    2,
                    true,
                    false
                );
                owner.EmitConstant(key, 1);
                EmitPreparedTail(row.Target, location);
            }

            Report(nil, absent, true);
            Report(miss, rejected, false);
            Mark(next);
            finish(0);

            return true;

            Integer? Index(Expr.Call call, string name) =>
                call is { Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer field }, Expr.Variable src] }
                && src.Name == name && owner.ResolvesErlangBif(call) ? field : null;

            (Integer Field, Integer Count)? ReadLength(Expr guard, string name) =>
                guard is Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                    Left: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Call select] } length,
                    Right: Expr.Literal { Value: Integer count }
                } && owner.ResolvesErlangBif(length) && Index(select, name) is { } index
                && count.Value <= ListLengthTypeMaximum ? (index, count) : null;

            StackElementReport? ReadReport(Expr.Call call, string name) =>
                call.Arguments is [Expr.Call field, var detail] && IsDiscardedReductionCall(call)
                && Index(field, name) is not null && TryFoldSourceConstant(detail, out var message)
                    ? new StackElementReport(call, field, message) : null;

            void Report(int label, StackElementReport report, bool typed)
            {
                Mark(label);
                owner.EmitCallLine(report.Field, location);
                EmitElementInstruction(0);
                owner.LiteralOperand(((Expr.Literal)report.Field.Arguments[0]).Value);
                if (typed)
                {
                    owner.EmitTypedRegister(0, TupleTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(report.Detail, 1);
                EmitPreparedTail(report.Target, location);
            }
        }
    }
}
