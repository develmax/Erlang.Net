using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReportColumn(Expr.Call Call, Term Format, Expr.Call? Size);

        private sealed record ReportRow(
            Expr.Call Action,
            Expr.Call Next,
            bool Nested,
            int Width,
            Term? Match,
            Term? Default,
            ReportColumn[] Columns
        );

        private ReportColumn? ReadReportColumn(Expr expression, params Erlang.Pattern.Variable[] inputs)
        {
            if (expression is not Expr.Call { Arguments: [var format, Expr.List { Tail: null } list] } call
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryFoldSourceConstant(format, out var spec)
                || list.Items.Count != inputs.Length)
                return null;

            if (inputs.Length == 1)
                return MatchesVariables(list.Items, inputs) ? new(call, spec, null) : null;

            if (!MatchesVariables(list.Items.SkipLast(1).ToArray(), inputs[..^1])
                || list.Items[^1] is not Expr.Call { Function: AutoImportNames.Length } size
                || !owner.ResolvesErlangBif(size) || !MatchesVariables(size.Arguments, inputs[^1]))
                return null;

            return new(call, spec, size);
        }

        private ReportRow? ReadReportRow(FunctionDefinition function, Clause clause, bool fallback)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple product], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Sequence { Items: [Expr.Call action, Expr.Call { Module: null, DynamicRemote: false } next] }
                }
                || !MatchesVariables(next.Arguments, tail) || next.Function != function.Name || !entries.ContainsKey((next.Function, 1))
                || !TryResolveOrdinaryCallTarget(action, out _))
                return null;

            var columns = new List<ReportColumn>();
            bool nested;
            int width;
            Erlang.Pattern selector;
            Erlang.Pattern.Variable[] bindings;
            if (product.Items is [
                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] },
                Erlang.Pattern.List { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, _, .., var flag] } fields]
                && fields.Tail is { } end && IsWildcard(end)
                && fields.Items.Skip(2).SkipLast(1).All(IsWildcard)
                && action.Arguments.Count == 5 && MatchesVariables(
                    action.Arguments.Take(4).ToArray(),
                    key,
                    value,
                    left,
                    right
                ))
            {
                nested = false;
                width = fields.Items.Count;
                bindings = [key, value, left, right, tail];
                selector = flag;
            }
            else if (product.Items is [
                Erlang.Pattern.Variable identifier,
                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c] },
                Erlang.Pattern.Variable status, .., var last]
                && product.Items.Count == action.Arguments.Count && product.Items.Count < FirstReservedXRegister - 3
                && product.Items.Skip(2).SkipLast(1).All(item => item is Erlang.Pattern.Variable)
                && ReadReportColumn(action.Arguments[0], identifier) is { } header
                && ReadReportColumn(
                    action.Arguments[1],
                    a,
                    b,
                    c
                ) is { } detail)
            {
                nested = true;
                width = product.Items.Count;
                var args = product.Items.Skip(2).SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray();
                bindings = [identifier, a, b, c, .. args, tail];
                selector = last;
                columns.Add(header);
                columns.Add(detail);
                for (int i = 0; i < args.Length; i++)
                {
                    if (ReadReportColumn(action.Arguments[i + 2], args[i]) is not { } column)
                        return null;

                    columns.Add(column);
                }
            }
            else
                return null;

            if (!DistinctBindings(bindings))
                return null;

            if (fallback)
            {
                if (selector is not Erlang.Pattern.Variable input || !DistinctBindings([.. bindings, input])
                    || ReadReportColumn(action.Arguments[^1], input) is not { } column)
                    return null;

                columns.Add(column);

                return new(
                    action,
                    next,
                    nested,
                    width,
                    null,
                    null,
                    columns.ToArray()
                );
            }

            return ReadClosedTuplePatternLiteral(selector) is { } literal && TryFoldSourceConstant(action.Arguments[^1], out var valueIfMatched)
                ? new(
                    action,
                    next,
                    nested,
                    width,
                    literal,
                    valueIfMatched,
                    columns.ToArray()
                )
                : null;
        }

        private bool TryEmitReportRows(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [var a, var b, { Guard: null, Patterns: [var last], Body: var done }]
                || ReadReportRow(function, a, false) is not { } first
                || ReadReportRow(function, b, true) is not { } second || first.Nested != second.Nested || first.Width != second.Width
                || !TryFoldSourceConstant(done, out var result))
                return false;

            bool nil = last is Erlang.Pattern.List { Tail: null, Items: [] } or Erlang.Pattern.Literal { Value: Nil };
            if (!nil && last is not Erlang.Pattern.Variable)
                return false;

            int alternative = Label();
            int end = Label();
            // A cons with invalid fields cannot match []. Keep the entire
            // input in X0 on this edge for the function_clause exception.
            int invalid = nil ? failure : end;
            int tail = first.Nested ? 2 : 0;
            if (nil && tail == 0)
                return false;

            EmitProjectList(
                0,
                1,
                tail,
                end
            );
            if (first.Nested)
            {
                EmitTupleArityGuard(1, first.Width, invalid);
                owner.EmitTuplePart(1, 1, 3);
                EmitTupleArityGuard(3, 3, invalid);
                owner.EmitTuplePart(1, 0, 0);
                for (int field = 2; field < first.Width - 1; field++)
                    owner.EmitTuplePart(1, field, field + 2);

                owner.EmitTuplePart(1, first.Width - 1, 1);
                owner.EmitTuplePart(3, 0, first.Width + 1);
                owner.EmitTuplePart(3, 1, first.Width + 2);
                owner.EmitTuplePart(3, 2, 3);
            }
            else
            {
                EmitTupleArityGuard(1, 2, invalid);
                owner.EmitTuplePart(1, 0, 2);
                EmitTupleArityGuard(2, 2, invalid);
                owner.EmitTuplePart(1, 1, 1);
                EmitProjectList(
                    1,
                    3,
                    1,
                    invalid
                );
                EmitProjectList(
                    1,
                    4,
                    1,
                    invalid
                );
                for (int index = 2; index < first.Width - 1; index++)
                {
                    owner.EmitNonemptyList(1, invalid);
                    owner.Op(GetTail, XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.EmitNonemptyList(1, invalid);
                owner.EmitTuplePart(2, 0, 5);
                owner.EmitTuplePart(2, 1, 2);
                owner.Op(GetHead, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
            }

            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(first.Match!);
            EmitRow(first);
            Mark(alternative);
            EmitRow(second);
            Mark(end);
            if (nil)
                EmitProjectionTest(IsNil, 0, failure);

            owner.EmitLiteralReturn(result);

            return true;

            void EmitRow(ReportRow row)
            {
                var at = row.Nested ? EmitMeasuredColumns(row) : EmitOptionalColumn(row);
                EmitBranchCall(row.Action, at);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(row.Next, 1, location);
            }
        }

        private BeamSourceLocation EmitMeasuredColumns(ReportRow row)
        {
            int count = row.Columns.Length;
            int frame = count + 2;
            EmitFrameAllocation(row.Width + 3, frame, ConsHeapWords);
            SaveOutgoingX(row.Width + 1, 0);
            SaveOutgoingX(row.Width + 2, 1);
            SaveOutgoingX(3, 2);
            for (int column = 2; column < count; column++)
                SaveOutgoingX(column == row.Width - 1 ? 1 : column + 2, column + 1);

            SaveOutgoingX(2, frame - 1);
            owner.EmitFormattingArgumentList(0);
            owner.EmitConstant(row.Columns[0].Format, 0);
            var at = EmitBranchCall(row.Columns[0].Call, location);

            // Keep the first converted value in X0 across the length BIF.
            // The original tuple fields die as the argument list is built.
            var detail = row.Columns[1];
            var size = detail.Size!;
            owner.EmitCallLine(size, at);
            at = CallLocation(size, at);
            EmitSizeInstruction(size.Function, 0, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitFormattingArgumentList(1);
            for (int index = 1; index >= 0; index--)
            {
                owner.Op(PutList, YRegisterTag, index);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
            }

            SaveOutgoingX(0, 2);
            EmitRangeTrim(2, count);
            owner.EmitConstant(detail.Format, 0);
            at = EmitBranchCall(detail.Call, at);
            for (int i = 2; i < count; i++)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Op(PutList, YRegisterTag, i - 1);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 1);
                SaveOutgoingX(0, i - 1);
                owner.EmitConstant(row.Columns[i].Format, 0);
                at = EmitBranchCall(row.Columns[i].Call, at);
            }

            if (row.Default is not null)
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    count - 1
                );

            for (int i = 1; i < count - 1; i++)
                ReloadOutgoingY(i, i);

            if (row.Default is { } constant)
                owner.EmitConstant(constant, count);
            else
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    count - 1
                );

            ReloadOutgoingY(0, 0);
            EmitRangeTrim(count - 1, 1);

            return at;
        }

        private BeamSourceLocation EmitOptionalColumn(ReportRow row)
        {
            if (row.Default is { } constant)
            {
                EmitFrameAllocation(6, 1);
                SaveOutgoingX(0, 0);
                for (int i = 1; i <= 3; i++)
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 1,
                        XRegisterTag,
                        i
                    );

                owner.EmitConstant(constant, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    0
                );

                return location;
            }

            EmitFrameAllocation(6, 5, ConsHeapWords);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(5, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(0, 4);
            owner.EmitFormattingArgumentList(1);
            owner.EmitConstant(row.Columns[0].Format, 0);
            var at = EmitBranchCall(row.Columns[0].Call, location);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(4, 1);

            return at;
        }
    }
}
