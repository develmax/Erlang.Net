using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ScanSeed(
            Expr.Match Fetch,
            Expr.Call Source,
            int Width,
            int Index,
            Expr.Match Extract,
            Expr.Call Convert,
            string First,
            string Second
        );

        private sealed record ScanField(string Name, Expr.Call Call, string[] Inputs);

        private sealed record ColumnScan(
            IReadOnlyList<Erlang.Pattern> Cells,
            ScanSeed? Seed,
            List<ScanField> Fields,
            string[] Left,
            string[] Right,
            HashSet<string> Active,
            HashSet<string> Repeated
        );

        private sealed record ScanResume(int Test, int Pivot, int Index);

        private sealed record ScanRegisters(int Cursor, int[] Values, HashSet<int> Live);

        private ColumnScan? ReadColumnScan(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: var cells, Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Sequence { Items: [.., Expr.Tuple { Items: [Expr.Tuple left, Expr.Tuple right] }] } body
                }
                || cells.Count < 2 || cells.Count * 2 + 3 >= FirstReservedXRegister
                || left.Items.Count == 0 || right.Items.Count == 0)
            {
                return null;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal);
            var repeated = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cell in cells)
            {
                if (cell is Erlang.Pattern.Variable variable)
                {
                    if (!IsWildcard(variable) && !bound.Add(variable.Name))
                    {
                        repeated.Add(variable.Name);
                    }
                }
                else if (cell is not Erlang.Pattern.Literal { Value: Integer })
                {
                    return null;
                }
            }
            if (!IsWildcard(tail) && !bound.Add(tail.Name))
            {
                return null;
            }

            var input = new HashSet<string>(bound, StringComparer.Ordinal);
            input.ExceptWith(repeated);
            input.Remove(tail.Name);
            ScanSeed? seed = null;
            if (body.Items is [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple record, Value: Expr.Call { Arguments.Count: 0 } source } fetch,
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Tail: Erlang.Pattern.Variable ignored
                    },
                    Value: Expr.Call { Function: AutoImportNames.IntegerToList, Arguments: [Expr.Variable projected] } convert
                } extract, ..])
            {
                int offset = FindAtomParameter(record.Items, projected.Name);
                if (offset < 0 || projected.Name == VariableScopeNames.Wildcard || !IndependentVariables(record.Items)
                    || record.Items.Where((_, index) => index != offset).Any(item => !IsWildcard(item))
                    || !IsWildcard(ignored) || !DistinctBindings(a, b)
                    || !bound.Add(projected.Name) || !bound.Add(a.Name) || !bound.Add(b.Name)
                    || !(TryResolveOrdinaryCallTarget(source, out _) || source.Function == AutoImportNames.Date && owner.ResolvesErlangBif(source))
                    || !owner.ResolvesErlangBif(convert))
                {
                    return null;
                }

                seed = new(
                    fetch,
                    source,
                    record.Items.Count,
                    offset,
                    extract,
                    convert,
                    a.Name,
                    b.Name
                );
                input.UnionWith([a.Name, b.Name]);
            }

            var fields = new List<ScanField>();
            var active = new HashSet<string>(StringComparer.Ordinal);
            foreach (var expression in body.Items.Skip(seed is null ? 0 : 2).SkipLast(1))
            {
                if (expression is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result,
                        Value: Expr.Call { Arguments: [Expr.List { Tail: null, Items: var arguments }] } call
                    }
                    || IsWildcard(result) || !bound.Add(result.Name) || !TryResolveOrdinaryCallTarget(call, out _)
                    || arguments.Count < 2 || arguments.Any(arg => arg is not Expr.Variable variable
                        || !input.Contains(variable.Name) || !active.Add(variable.Name)))
                {
                    return null;
                }

                fields.Add(new(result.Name, call, arguments.Cast<Expr.Variable>().Select(item => item.Name).ToArray()));
            }
            var outputs = left.Items.Concat(right.Items).OfType<Expr.Variable>().Select(item => item.Name).ToArray();
            if (fields.Count < 3 || fields.Count != outputs.Length || outputs.Length != left.Items.Count + right.Items.Count
                || !outputs.ToHashSet(StringComparer.Ordinal).SetEquals(fields.Select(field => field.Name))
                || outputs[^1] != fields[^1].Name
                || seed is not null && (fields[0].Inputs.Length < 3 || fields[0].Inputs[0] != seed.First || fields[0].Inputs[1] != seed.Second))
            {
                return null;
            }

            return new(
                cells,
                seed,
                fields,
                outputs.Take(left.Items.Count).ToArray(),
                outputs.Skip(left.Items.Count).ToArray(),
                active,
                repeated
            );
        }

        // The first constructor difference partitions an ordered match matrix.
        // When a variable is tried before a literal, keep reading up to the first
        // discriminating test of that row and retain its tail for the alternative.
        private static ScanResume[]? ReadScanResumes(ColumnScan[] group, int split)
        {
            var starts = new List<ScanResume>();
            var primary = group[0].Cells;
            int previous = primary.Count - 1;
            for (int index = 1; index < group.Length; index++)
            {
                var other = group[index].Cells;
                int test = split + 1;
                while (test < previous && test < other.Count && SameKind(primary[test], other[test]))
                {
                    test++;
                }
                if (test >= previous || test >= other.Count)
                {
                    return null;
                }

                int pivot = test;
                while (pivot < previous && primary[pivot] is Erlang.Pattern.Variable)
                {
                    pivot++;
                }
                if (pivot >= previous || pivot + 1 >= other.Count
                    || other.Skip(test + 1).Take(pivot - test).Any(cell => cell is not Erlang.Pattern.Variable)
                    || other[test] is Erlang.Pattern.Literal && primary[test] is Erlang.Pattern.Literal
                    || group[index].Repeated.Count != 0 && (index + 1 != group.Length || test != pivot)
                    || group.Skip(1).Take(index - 1).Any(row =>
                        Enumerable.Range(split + 1, test - split).Any(i => !SameKind(row.Cells[i], primary[i]))))
                {
                    return null;
                }
                starts.Add(new(test, pivot, index));
                previous = test;
            }

            return starts.ToArray();

            static bool SameKind(Erlang.Pattern a, Erlang.Pattern b) =>
                a is Erlang.Pattern.Variable && b is Erlang.Pattern.Variable
                || a is Erlang.Pattern.Literal first && b is Erlang.Pattern.Literal second && first.Value.Equals(second.Value);
        }

        private bool TryEmitProjectedColumns(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 1 || function.Clauses.Count < 3)
            {
                return false;
            }

            var rows = new List<ColumnScan>();
            foreach (var row in function.Clauses)
            {
                if (ReadColumnScan(row) is not { } plan)
                {
                    return false;
                }
                rows.Add(plan);
            }

            int split = 0;
            while (rows.All(row => split < row.Cells.Count && row.Cells[split] is Erlang.Pattern.Variable v
                && !row.Active.Contains(v.Name) && !row.Repeated.Contains(v.Name)))
            {
                split++;
            }

            if (split == 0 || rows.Any(row => split + 1 >= row.Cells.Count)
                || rows.SkipLast(1).Any(row => row.Cells[split] is not Erlang.Pattern.Literal)
                || rows[^1].Cells[split] is not Erlang.Pattern.Variable || rows[^1].Seed is not null)
            {
                return false;
            }

            var groups = new List<(Integer Key, ColumnScan[] Rows, ScanResume[] Starts, int Entry)>();
            int entry = owner.nextLabel;
            foreach (var group in rows.SkipLast(1).GroupBy(row => (Integer)((Erlang.Pattern.Literal)row.Cells[split]).Value)
                .OrderByDescending(group => group.Key.Value))
            {
                var items = group.ToArray();
                if (items[0].Repeated.Count != 0 || ReadScanResumes(items, split) is not { } starts)
                {
                    return false;
                }
                groups.Add((group.Key, items, starts, entry));
                entry += items.Length;
            }
            if (groups.Count < 2)
            {
                return false;
            }

            int fallback = entry;
            var errors = new List<Expr.Match>();
            for (int column = 0; column < split; column++)
            {
                int cursor = column == 0 ? 0 : 1;
                owner.EmitNonemptyList(cursor, failure);
                owner.Op(GetTail, XRegisterTag, cursor);
                owner.Operand(XRegisterTag, 1);
            }
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitMembershipSelect(2, fallback, groups.AsEnumerable().Reverse().Select(group => ((Term)group.Key, group.Entry)));
            foreach (var group in groups)
            {
                var saved = new Dictionary<int, ScanRegisters>();
                for (int i = 0; i < group.Rows.Length; i++)
                {
                    Mark(Label());
                    var resume = i == 0 ? null : group.Starts[i - 1];
                    var registers = resume is null ? Initial() : saved[i];
                    EmitScan(
                        group.Rows[i],
                        registers,
                        resume,
                        group.Starts,
                        saved,
                        group.Entry,
                        fallback
                    );
                }
            }
            Mark(Label());
            EmitScan(
                rows[^1],
                Initial(),
                null,
                [],
                [],
                0,
                failure
            );
            foreach (var error in errors)
            {
                EmitRowFailure(
                    Label(),
                    error,
                    XRegisterTag,
                    0
                );
            }

            return true;

            ScanRegisters Initial()
            {
                int[] values = new int[split + 1];
                values[split] = 2;

                return new(1, values, [0, 1, 2]);
            }

            void EmitScan(
                ColumnScan row,
                ScanRegisters basis,
                ScanResume? resume,
                ScanResume[] starts,
                Dictionary<int, ScanRegisters> saved,
                int block,
                int beyond
            )
            {
                int[] values = new int[row.Cells.Count];
                basis.Values.CopyTo(values, 0);
                int cursor = basis.Cursor;
                var live = new HashSet<int>(basis.Live);
                int next = resume is null ? beyond : resume.Index == starts.Length ? beyond : block + resume.Index + 1;
                int before = resume is null && beyond != failure ? failure : next;
                bool preserve = resume is null && beyond != failure;
                if (resume is not null && row.Cells[resume.Test] is Erlang.Pattern.Literal delayed)
                {
                    Check(values[resume.Test], delayed.Value, next);
                    live.Remove(values[resume.Test]);
                }

                bool late = row.Repeated.Count == 0 && row.Cells[^1] is Erlang.Pattern.Variable end
                    && row.Active.Contains(end.Name) && !row.Fields[0].Inputs.Contains(end.Name);
                for (int i = basis.Values.Length; i < row.Cells.Count; i++)
                {
                    owner.EmitNonemptyList(cursor, before);
                    if (i + 1 == row.Cells.Count)
                    {
                        values[i] = cursor;
                        if (!late)
                        {
                            owner.Op(GetHead, XRegisterTag, cursor);
                            owner.Operand(XRegisterTag, cursor);
                        }
                    }
                    else
                    {
                        int head = Reserve();
                        int tail = preserve ? Reserve() : cursor;
                        owner.EmitListParts(
                            cursor,
                            XRegisterTag,
                            head,
                            XRegisterTag,
                            tail
                        );
                        values[i] = head;
                        cursor = tail;
                    }

                    var boundary = resume is null ? starts.FirstOrDefault(start => start.Pivot == i) : null;
                    before = next;
                    preserve = boundary is not null;
                    if (boundary is not null)
                    {
                        saved.Add(boundary.Index, new(cursor, values[..(i + 1)], new HashSet<int>(live)));
                        next = block + boundary.Index;
                    }
                    if (row.Cells[i] is Erlang.Pattern.Literal literal)
                    {
                        Check(values[i], literal.Value, next);
                        if (!preserve)
                        {
                            live.Remove(values[i]);
                        }
                    }
                    if (!preserve)
                    {
                        before = next;
                    }
                }

                var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = split; i < row.Cells.Count; i++)
                {
                    if (row.Cells[i] is not Erlang.Pattern.Variable variable || IsWildcard(variable))
                    {
                        continue;
                    }

                    if (!inputs.TryAdd(variable.Name, values[i]))
                    {
                        owner.Op(ExactEqualTest, LabelTag, next);
                        owner.Operand(XRegisterTag, values[i]);
                        owner.Operand(XRegisterTag, inputs[variable.Name]);
                    }
                }

                var order = Enumerable.Range(split, row.Cells.Count - split)
                    .OrderBy(i => resume is not null && i > resume.Test && i <= resume.Pivot ? row.Cells.Count - 1 : i)
                    .Where(i => row.Cells[i] is Erlang.Pattern.Variable v && row.Active.Contains(v.Name))
                    .Select(i => ((Erlang.Pattern.Variable)row.Cells[i]).Name)
                    .Where(name => row.Seed is not null || !row.Fields[0].Inputs.Contains(name)).ToArray();
                EmitScanFields(
                    row,
                    inputs,
                    order,
                    late,
                    fallback + errors.Count + 1
                );
                if (row.Seed is { } seed)
                {
                    errors.Add(seed.Extract);
                    errors.Add(seed.Fetch);
                }

                int Reserve()
                {
                    int register = 0;
                    while (!live.Add(register))
                    {
                        register++;
                    }

                    return register;
                }

                void Check(int register, Term key, int reject)
                {
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.Operand(XRegisterTag, register);
                    owner.LiteralOperand(key);
                }
            }
        }

        private void EmitScanFields(
            ColumnScan plan,
            Dictionary<string, int> inputs,
            string[] order,
            bool late,
            int error
        )
        {
            int size = order.Length;
            var slots = order.Select((name, position) => (name, slot: size - 1 - position))
                .ToDictionary(pair => pair.name, pair => pair.slot, StringComparer.Ordinal);
            var available = new SortedSet<int>();
            var returns = new Dictionary<string, int>(StringComparer.Ordinal);
            var first = plan.Fields[0];
            int live = inputs.Where(pair => plan.Active.Contains(pair.Key)).Max(pair => pair.Value) + 1;
            EmitFrameAllocation(live, size, plan.Seed is null ? first.Inputs.Length * ConsHeapWords : 0);
            for (int slot = late ? 1 : 0; slot < size; slot++)
            {
                SaveOutgoingX(inputs[order[size - 1 - slot]], slot);
            }
            if (late)
            {
                owner.Op(GetHead, XRegisterTag, inputs[order[^1]]);
                owner.Operand(YRegisterTag, 0);
            }

            var at = location;
            if (plan.Seed is { } seed)
            {
                if (seed.Source.Function == AutoImportNames.Date && owner.ResolvesErlangBif(seed.Source))
                {
                    Call(seed.Source.Module, seed.Source.Function, 0);
                }
                else
                {
                    at = EmitBranchCall(seed.Source, at);
                }
                owner.EmitTupleCheck(0, seed.Width, error + 1);
                owner.EmitTuplePart(0, seed.Index, 0);
                at = EmitBranchCall(seed.Convert, at);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitNonemptyList(2, error);
                EmitOwnedRecordHeap(first.Inputs.Length * ConsHeapWords, 3);
                owner.Op(GetHead, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                BuildList(
                    first.Inputs[2..],
                    slots,
                    YRegisterTag,
                    2
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                available.UnionWith(first.Inputs.Skip(2).Select(name => slots[name]));
                owner.EmitSlotKills(available.ToArray());
            }
            else
            {
                BuildList(
                    first.Inputs,
                    inputs,
                    XRegisterTag,
                    0
                );
            }

            at = EmitBranchCall(first.Call, at);
            int trimmed = 0;
            for (int index = 1; index < plan.Fields.Count; index++)
            {
                var field = plan.Fields[index];
                EmitOwnedRecordHeap(field.Inputs.Length * ConsHeapWords, 1);
                BuildList(
                    field.Inputs,
                    slots,
                    YRegisterTag,
                    1
                );
                var dead = field.Inputs.Select(name => slots[name]).Order().ToArray();
                available.UnionWith(dead);
                int destination = available.Max;
                available.Remove(destination);
                returns.Add(plan.Fields[index - 1].Name, destination);
                SaveOutgoingX(0, destination);
                if (index == plan.Fields.Count - 1)
                {
                    trimmed = returns.Values.Min();
                    if (trimmed > 0)
                    {
                        EmitRangeTrim(trimmed, size - trimmed);
                    }
                }
                else
                {
                    var clear = dead.Where(slot => slot != destination).ToArray();
                    if (clear.Length != 0)
                    {
                        owner.EmitSlotKills(clear);
                    }
                }
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(field.Call, at);
            }

            EmitOwnedRecordHeap(plan.Left.Length + 1 + plan.Right.Length + 1 + 3, 1);
            BuildTuple(plan.Left, 1);
            BuildTuple(plan.Right, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(size - trimmed);

            void BuildTuple(string[] names, int output)
            {
                owner.EmitTupleHeader(XRegisterTag, names.Length, output);
                foreach (var name in names)
                {
                    if (returns.TryGetValue(name, out int slot))
                    {
                        owner.Operand(YRegisterTag, slot - trimmed);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                }
            }

            void BuildList(
                string[] names,
                Dictionary<string, int> positions,
                int tag,
                int output
            )
            {
                int? tail = null;
                for (int index = names.Length - 1; index >= 0; index--)
                {
                    EmitBranchCons(() => owner.Operand(tag, positions[names[index]]), tail, output);
                    tail = output;
                }
            }
        }
    }
}
