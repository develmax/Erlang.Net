using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RenderedColumns(
            Expr.Call[] Calls,
            CallArgumentConstructions Plan,
            Expr.Binary? Inner,
            Expr.Binary? Outer
        );

        // Convert the projected arguments left to right, then build the spine
        // in reverse. The saved locations hold converted values, not inputs.
        private RenderedColumns? ReadRenderedColumns(
            Expr.List list,
            Erlang.Pattern.Variable first,
            Erlang.Pattern.Variable second,
            Erlang.Pattern.Variable third,
            Erlang.Pattern.Variable? extra,
            bool adjust
        )
        {
            if (list.Tail is not null || list.Items.OfType<Expr.Call>().ToArray() is not [
                { Arguments: [var start] } a, { Arguments: [Expr.Variable end] } b, { Arguments: [Expr.Variable total] } c]
                || end.Name != second.Name || total.Name != third.Name
                || !new[] { a, b, c }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || list.Items.Any(node => node is not Expr.Call && !(node is Expr.Variable variable && variable.Name == extra?.Name)
                    && !TryFoldSourceConstant(node, out _)))
                return null;

            Expr.Binary? inner = null;
            Expr.Binary? outer = null;
            if (adjust)
            {
                if (start is not Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: Expr.Variable size,
                        Right: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable from, Right: Expr.Variable limit } difference
                    } reduced
                    || size.Name != third.Name || from.Name != first.Name || limit.Name != third.Name)
                    return null;

                inner = difference;
                outer = reduced;
            }
            else if (start is not Expr.Variable direct || direct.Name != first.Name)
                return null;

            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [first.Name] = 0, [second.Name] = 1 };
            if (extra is not null)
                saved.Add(extra.Name, 5);

            var terms = new Queue<Expr>([new Expr.Variable(first.Name), new Expr.Variable(second.Name), new Expr.Variable(third.Name)]);
            var rendered = list with { Items = list.Items.Select(node => node is Expr.Call ? terms.Dequeue() : node).ToArray() };
            var plan = ReadCallArgumentConstructions(
                [rendered],
                -1,
                saved,
                registerValue: third.Name
            );

            return plan is null ? null : new(
                [a, b, c],
                plan,
                inner,
                outer
            );
        }

        private sealed record RenderedTupleRow(
            RenderedColumns Columns,
            Expr.RecordAccess Left,
            Expr.RecordAccess Right,
            Expr.Call Tail
        );

        private RenderedTupleRow? ReadRenderedTupleRow(Clause clause, bool adjust)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable from, Erlang.Pattern.Variable to, Erlang.Pattern.Variable total] }]
                    },
                    Erlang.Pattern.Variable data, Erlang.Pattern.Variable extra, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.List list },
                        Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable source } a, Expr.RecordAccess b, ..] } tail]
                    }
                }
                || !DistinctBindings(
                    left,
                    right,
                    from,
                    to,
                    total,
                    data,
                    extra,
                    state,
                    value
                )
                || data.Name != source.Name || !SameRecord(a, b) || !MatchesVariables(
                    tail.Arguments.Skip(2).ToArray(),
                    value,
                    state,
                    left,
                    right
                )
                || !TryResolveOrdinaryCallTarget(tail, out _) || ReadRenderedColumns(
                    list,
                    from,
                    to,
                    total,
                    extra,
                    adjust
                ) is not { } plan)
                return null;

            if (adjust ? clause.Guard is not null : clause.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.Less,
                    Left: Expr.Variable lower, Right: Expr.Variable upper
                } || lower.Name != from.Name || upper.Name != total.Name)
                return null;

            return new(
                plan,
                a,
                b,
                tail
            );
        }

        private bool TryEmitRenderedTupleRows(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [var first, var second]
                || ReadRenderedTupleRow(first, false) is not { } direct || ReadRenderedTupleRow(second, true) is not { } adjusted)
                return false;

            int fallback = Label();
            int failDirect = Label();
            int failAdjusted = Label();
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 4);
            EmitTupleArityGuard(4, 2, failure);
            owner.EmitTuplePart(0, 1, 5);
            EmitTupleArityGuard(5, 3, failure);
            owner.EmitTuplePart(4, 0, 0);
            owner.EmitTuplePart(4, 1, 4);
            owner.EmitTuplePart(5, 0, 6);
            owner.EmitTuplePart(5, 1, 7);
            owner.EmitTuplePart(5, 2, 5);
            owner.Op(IsLess, LabelTag, fallback);
            owner.Operand(XRegisterTag, 6);
            owner.Operand(XRegisterTag, 5);
            Render(direct, failDirect);
            Mark(fallback);
            Render(adjusted, failAdjusted);
            Invalid(failDirect, direct.Left);
            Invalid(failAdjusted, adjusted.Left);

            return true;

            void Render(RenderedTupleRow row, int badRecord)
            {
                var at = location;
                if (row.Columns is { Inner: { } inner, Outer: { } outer })
                {
                    owner.EmitArithmeticLine(inner.SourceLine, ref at);
                    EmitCheckedArithmetic(inner.Operator, 8);
                    owner.Operand(XRegisterTag, 6);
                    owner.Operand(XRegisterTag, 5);
                    owner.Operand(XRegisterTag, 6);
                    owner.EmitArithmeticLine(outer.SourceLine, ref at);
                    EmitCheckedArithmetic(outer.Operator, 8);
                    owner.EmitTypedRegister(5, NumberTypeBits);
                    owner.EmitTypedRegister(6, NumberTypeBits);
                    owner.Operand(XRegisterTag, 6);
                }

                int[] live = [7, 5, 0, 4, 3, 2, 1];
                EmitFrameAllocation(8, live.Length);
                for (int slot = 0; slot < live.Length; slot++)
                    SaveOutgoingX(live[slot], slot);

                owner.MoveToX0(XRegisterTag, 6);
                for (int i = 0; i < row.Columns.Calls.Length; i++)
                {
                    if (i != 0)
                    {
                        owner.Op(Swap, YRegisterTag, i - 1);
                        owner.Operand(XRegisterTag, 0);
                    }

                    at = EmitBranchCall(row.Columns.Calls[i], at);
                }

                EmitCallArgumentConstructions(row.Columns.Plan, -1);
                owner.EmitRecordTest(
                    badRecord,
                    YRegisterTag,
                    6,
                    Term.A(row.Left.Name),
                    row.Left.Arity
                );
                owner.EmitTuplePart(
                    6,
                    row.Left.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    6,
                    row.Right.Index,
                    2,
                    YRegisterTag
                );
                ReloadOutgoingY(2, 4);
                ReloadOutgoingY(3, 5);
                ReloadOutgoingY(4, 3);
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                EmitProtectedProjectionTail(row.Tail, live.Length, at);
            }

            void Invalid(int label, Expr.RecordAccess read)
            {
                Mark(label);
                if (read.SourceLine > 0)
                    owner.EmitLine(new BeamSourceLocation(read.PreprocessorFile ?? location.File, read.SourceLine));

                owner.Op(BadRecord, YRegisterTag, 6);
            }
        }
    }
}
