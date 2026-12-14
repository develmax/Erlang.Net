using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitVariantListColumns(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Literal empty },
                { Guard: Expr.Call { Function: AutoImportNames.IsAtom } atom, Patterns: [Erlang.Pattern.Variable x], Body: var simple },
                { Guard: Expr.Call { Function: AutoImportNames.IsList } list, Patterns: [Erlang.Pattern.Variable y], Body: var converted },
                    _, _, ..,
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }], Body: Expr.Literal shared },
                { Guard: null, Patterns: [Erlang.Pattern.Variable z], Body: var defaultBody }]
                || !shared.Value.Equals(empty.Value) || IsWildcard(x) || IsWildcard(y) || IsWildcard(z)
                || !owner.ResolvesErlangBif(atom) || !MatchesVariables(atom.Arguments, x)
                || !owner.ResolvesErlangBif(list) || !MatchesVariables(list.Arguments, y)
                || ReadColumnList(simple, 1, 1) is not { } first || !MatchesVariables(first.Values, x)
                || ReadColumnList(converted, 1, 1) is not { Values: [Expr.Call transform] } second
                || !TryResolveOrdinaryCallTarget(transform, out _) || !MatchesVariables(transform.Arguments, y)
                || ReadColumnList(defaultBody, 1, 1) is not { } fallback || !MatchesVariables(fallback.Values, z))
            {
                return false;
            }
            var rows = new SortedDictionary<int, ColumnListCall>();
            foreach (var row in function.Clauses.Skip(3).SkipLast(2))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: >= 2 } fields] }
                    || !IndependentVariables(fields.Items) || fields.Items.Count >= FirstReservedXRegister || fields.Items.Any(IsWildcard)
                    || ReadColumnList(row.Body, 1, fields.Items.Count) is not { } call
                    || !MatchesVariables(call.Values, fields.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                    || !rows.TryAdd(fields.Items.Count, call))
                {
                    return false;
                }
            }

            int sequence = Label();
            int tuple = Label();
            int scalar = owner.nextLabel + rows.Count;
            int common = scalar + 1;
            int otherwise = common + 1;
            owner.Op(ExactNotEqualTest, LabelTag, common);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            owner.Op(IsAtom, LabelTag, sequence);
            owner.Operand(XRegisterTag, 0);
            EmitSingletonColumn(first, location);
            Mark(sequence);
            owner.Op(IsList, LabelTag, tuple);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(transform, location);
            EmitSingletonColumn(second, at, true);
            Mark(tuple);
            owner.EmitTupleArityDispatch(otherwise, rows.Keys.Select((width, i) => (width, scalar - i - 1)).ToArray(), typeFailure: scalar);
            foreach (var (width, output) in rows.Reverse())
            {
                Mark(Label());
                EmitOwnedRecordHeap(width * ConsHeapWords, 1);
                for (int i = 0; i < width; ++i)
                {
                    owner.EmitTuplePart(0, i, i + 1 == width ? 0 : i + 1);
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                for (int i = width - 1; i > 0; --i)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, i), 0, i == 1 ? 1 : 0);
                }
                owner.EmitConstant(output.Prefix[0], 0);
                EmitPreparedTail(output.Call, location);
            }
            Mark(Label());
            owner.EmitAtomTest(0, other.Name, otherwise);
            Mark(Label());
            owner.EmitLiteralReturn(empty.Value);
            Mark(Label());
            EmitSingletonColumn(fallback, location);

            return true;
        }

        private sealed record RetainedReport(
            Expr.Call Prepare,
            Expr.Call Report,
            Term Format,
            int[] Projected,
            int Width
        );

        private RetainedReport? ReadRetainedReport(Clause clause, int? omit)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable key,
                    Erlang.Pattern.Tuple { Items.Count: >= 2 } fields],
                    Body: Expr.Call { Arguments: [Expr.Variable device, Expr.Literal format, Expr.List { Tail: null } values] } report
                }
                || !DistinctBindings(target, key) || !TryResolveOrdinaryCallTarget(report, out _) || device.Name != target.Name
                || fields.Items.Count >= FirstReservedXRegister - 3 || values.Items is not [Expr.Variable copied, .., Expr.Call prepare]
                || copied.Name != key.Name || !TryResolveOrdinaryCallTarget(prepare, out _))
            {
                return null;
            }
            var selected = fields.Items.Where((_, i) => i != omit).ToArray();
            if (selected.Length + 1 != values.Items.Count || !IndependentVariables(selected, target, key) || selected.Any(IsWildcard)
                || !MatchesVariables(prepare.Arguments, (Erlang.Pattern.Variable)selected[^1])
                || !MatchesVariables(values.Items.Skip(1).SkipLast(1).ToArray(), selected.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return null;
            }

            return new(
                prepare,
                report,
                format.Value,
                Enumerable.Range(0, fields.Items.Count - 1).Where(i => i != omit).ToArray(),
                fields.Items.Count
            );
        }

        private void EmitRetainedReport(RetainedReport plan)
        {
            int count = plan.Projected.Length;
            EmitFrameAllocation(2 + plan.Width, 2 + count);
            for (int i = 0; i < count; ++i)
            {
                SaveOutgoingX(plan.Projected[i] + 3, i);
            }
            SaveOutgoingX(1, count);
            SaveOutgoingX(0, count + 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(plan.Prepare, location);
            EmitOwnedRecordHeap((count + 2) * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = count - 1; i >= 0; --i)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, i), 0, 0);
            }
            EmitBranchCons(() => owner.Operand(YRegisterTag, count), 0, 2);
            owner.EmitConstant(plan.Format, 1);
            ReloadOutgoingY(count + 1, 0);
            if (plan.Report.Module is null && entries.TryGetValue((plan.Report.Function, 3), out int entry))
            {
                EmitTailLocal(owner.LocalCallTarget(plan.Report.Function, 3, entry), 3, count + 2);
            }
            else
            {
                EmitBranchTail(plan.Report, count + 2, at);
            }
        }

        private bool TryEmitRetainedReports(FunctionDefinition function, int failure)
        {
            var keys = new List<Atom>();
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable device, Erlang.Pattern.Variable key, var skip], Guard: { } guard,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable same, Expr.Literal format,
                            Expr.List { Tail: null, Items: [Expr.Call convert] }]
                    } report
                },
                {
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable input, Erlang.Pattern.Variable value],
                    Guard: Expr.Call { Function: AutoImportNames.IsAtom } atom,
                    Body: Expr.Call { Arguments: [Expr.Variable first, Expr.Call project, Expr.Variable third] } mapped
                },
                { Patterns: [_, _, Erlang.Pattern.Tuple fields] } special, var ordinary]
                || !DistinctBindings(device, key) || !IndependentVariables([skip], device, key) || device.Name != same.Name
                || !ReadAtomGuardKeys(guard, key.Name, keys) || keys.Count < 2 || keys.Distinct().Count() != keys.Count
                || !MatchesVariables(convert.Arguments, key) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || !DistinctBindings(source, input, value)
                || !owner.ResolvesErlangBif(atom) || !MatchesVariables(atom.Arguments, input)
                || input.Name == source.Name || first.Name != source.Name || third.Name != value.Name
                || !MatchesVariables(project.Arguments, input) || !TryResolveOrdinaryCallTarget(project, out _)
                || !TryResolveOrdinaryCallTarget(mapped, out _))
            {
                return false;
            }

            int index = Array.FindIndex(fields.Items.ToArray(), field => field is Erlang.Pattern.Literal);
            if (index < 0 || index == fields.Items.Count - 1 || ReadRetainedReport(special, index) is not { } shortForm
                || ReadRetainedReport(ordinary, null) is not { } longForm || shortForm.Width != longForm.Width)
            {
                return false;
            }
            keys.Sort(CompareAtoms);
            int accepted = Label();
            int general = Label();
            int tuple = Label();
            int full = Label();
            owner.EmitMembershipSelect(1, general, keys.Select(k => ((Term)k, accepted)));
            Mark(accepted);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(convert, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            owner.EmitConstant(format.Value, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(report, 1, at);
            Mark(general);
            owner.Op(IsAtom, LabelTag, tuple);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(project, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(mapped, 2, at);
            Mark(tuple);
            owner.EmitTupleCheck(2, fields.Items.Count, failure);
            for (int i = 0; i < fields.Items.Count; ++i)
            {
                owner.EmitTuplePart(2, i, i + 1 == fields.Items.Count ? 2 : 3 + i);
            }
            owner.Op(ExactEqualTest, LabelTag, full);
            owner.Operand(XRegisterTag, 3 + index);
            owner.LiteralOperand(((Erlang.Pattern.Literal)fields.Items[index]).Value);
            EmitRetainedReport(shortForm);
            Mark(full);
            EmitRetainedReport(longForm);

            return true;
        }
    }
}
