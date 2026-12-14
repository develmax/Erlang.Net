using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The extracted columns are pure only after the common tag and
        // arity check. Use the source register for its last read, then
        // break cycles using beam_ssa_codegen's parallel move ordering.
        private Action? PlanRecordProjectionTail(
            Expr.Call target,
            int inputs,
            int source,
            IReadOnlyDictionary<string, int> untouched,
            Func<Expr, int> readColumn
        )
        {
            if (!BindColumnCall(ref target) || target.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            var fields = new SortedDictionary<int, int>();
            var used = new HashSet<int>();
            var moves = new List<(int Destination, int Source)>();
            for (int destination = 0; destination < target.Arguments.Count; destination++)
            {
                Expr argument = target.Arguments[destination];
                if (argument is Expr.Variable name && untouched.TryGetValue(name.Name, out int input))
                {
                    if (!used.Add(input))
                    {
                        return null;
                    }

                    if (destination != input)
                    {
                        moves.Add((destination, input));
                    }
                }
                else
                {
                    int field = readColumn(argument);
                    if (field <= 0 || !fields.TryAdd(field, destination))
                    {
                        return null;
                    }
                }
            }

            if (fields.Count == 0 || used.Count != inputs - 1 || fields.Count + inputs >= FirstReservedXRegister)
            {
                return null;
            }

            int scratch = inputs;
            var reads = new List<(int Field, int Target)>();
            foreach (var (field, destination) in fields)
            {
                int register = reads.Count + 1 < fields.Count ? scratch++ : source;
                reads.Add((field, register));
                if (register != destination)
                {
                    moves.Add((destination, register));
                }
            }

            return () =>
            {
                foreach (var (field, output) in reads)
                {
                    owner.EmitTuplePart(source, field, output);
                }

                owner.EmitOrderedTailMoves(moves, []);
                EmitPreparedTail(target, location);
            };
        }

        private sealed record BoundRecordReads(
            Expr.RecordAccess First,
            int Source,
            Dictionary<string, int> Columns,
            Dictionary<string, int> Inputs
        );

        private static BoundRecordReads? ReadBoundRecordReads(Clause row, IReadOnlyList<Expr> bindings)
        {
            if (!HasUnconditionalParameters(row) || row.Patterns.Any(IsWildcard)
                || bindings.FirstOrDefault() is not Expr.Match
                {
                    Value: Expr.RecordAccess { Value: Expr.Variable input } first
                })
            {
                return null;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            int source = Array.IndexOf(names, input.Name);
            if (source < 0)
            {
                return null;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var used = new HashSet<int>();
            foreach (var binding in bindings)
            {
                if (binding is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable name, Value: Expr.RecordAccess field
                    }
                    || IsWildcard(name) || names.Contains(name.Name)
                    || !IsFoldField(
                        field,
                        input.Name,
                        first.Name,
                        first.Arity
                    )
                    || field.Index <= 0 || field.Index >= first.Arity || !used.Add(field.Index)
                    || !fields.TryAdd(name.Name, field.Index))
                {
                    return null;
                }
            }

            return new(
                first,
                source,
                fields,
                names.Select((name, index) => (name, index)).Where(item => item.index != source)
                    .ToDictionary(item => item.name, item => item.index, StringComparer.Ordinal)
            );
        }

        private bool TryEmitBoundFieldTransfer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row]
                || sequence.Items.ToArray() is not [.. var bindings, Expr.Call target]
                || ReadBoundRecordReads(row, bindings) is not { } fields
                || target.Arguments.Count != fields.Inputs.Count + fields.Columns.Count
                || PlanRecordProjectionTail(
                    target,
                    function.Arity,
                    fields.Source,
                    fields.Inputs,
                    expr => expr is Expr.Variable name ? fields.Columns.GetValueOrDefault(name.Name) : 0
                ) is not { } emit)
            {
                return false;
            }

            int failure = Label();
            var access = fields.First;
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                fields.Source,
                Term.A(access.Name),
                access.Arity
            );
            emit();
            EmitColumnRecordFailure(
                failure,
                access,
                XRegisterTag,
                fields.Source
            );

            return true;
        }

        private bool TryEmitRecordArityCalls(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 2
                || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var branches = new SortedDictionary<int, (Atom Tag, Action Emit)>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var first, ..], Body: Expr.Call target }
                    || ReadEventRecord(first) is not { Alias: { } record, Fields.Count: 0 } shape
                    || !IndependentVariables(row.Patterns.Skip(1), record) || row.Patterns.Skip(1).Any(IsWildcard))
                {
                    return false;
                }

                var inputs = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()
                    .Select((parameter, index) => (parameter.Name, Index: index + 1))
                    .ToDictionary(item => item.Name, item => item.Index, StringComparer.Ordinal);

                int Column(Expr operand) => operand is Expr.RecordAccess field
                    && IsFoldField(
                        field,
                        record.Name,
                        shape.Tag.Name,
                        shape.Count
                    ) && field.Index < shape.Count
                    ? field.Index : 0;

                if (PlanRecordProjectionTail(
                    target,
                    function.Arity,
                    0,
                    inputs,
                    Column
                ) is not { } emit
                    || !branches.TryAdd(shape.Count, (shape.Tag, emit)))
                {
                    return false;
                }
            }

            int test = function.Arity;
            var arms = branches.Select(item => (Width: item.Key, Label: Label(), item.Value.Tag, item.Value.Emit)).ToArray();
            owner.EmitTupleArityDispatch(failure, arms.Select(arm => (arm.Width, arm.Label)).ToArray());
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Label);
                owner.EmitTuplePart(0, 0, test);
                owner.EmitAtomTest(test, arm.Tag.Name, failure);
                arm.Emit();
            }

            return true;
        }

        private bool TryEmitProjectedRecordBody(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Patterns: [var first, ..] } entry, ..]
                || ReadEventRecord(first) is not { Alias: null, Fields.Count: > 0 } record)
            {
                return false;
            }

            if (function.Clauses.Count == 1 && entry.Guard is null)
            {
                return TryEmitCaughtRecordApply(entry, record, failure)
                    || TryEmitNestedRecordResult(entry, record, failure);
            }

            if (function.Clauses is not [_, { Guard: null } fallback]
                || entry.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Call { Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable tested] } type,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable compared,
                        Right: Expr.Literal { Value: Integer limit }
                    }
                }
                || !owner.ResolvesErlangBif(type) || tested.Name != compared.Name
                || record.Fields.Count != 1 || !record.Fields.TryGetValue(tested.Name, out int field)
                || entry.Patterns is not [_, Erlang.Pattern.Variable input]
                || input.Name == tested.Name || !IndependentVariables(fallback.Patterns)
                || ReadFieldResult(entry, [tested.Name]) is not { } selected
                || ReadFieldResult(fallback, []) is not { } other)
            {
                return false;
            }

            // The default consumes only the second argument. Reusing X0 is
            // safe even when the type or lower-bound check takes that edge.
            int alternative = Label();
            int badSelected = Label();
            int badOther = Label();
            owner.EmitRecordTest(
                alternative,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            owner.EmitTuplePart(0, field, 0);
            owner.Op(IsInteger, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, alternative);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(limit);
            selected.Emit(badSelected);
            Mark(alternative);
            other.Emit(badOther);
            EmitColumnMatchFailure(
                badSelected,
                selected.Match,
                XRegisterTag,
                1
            );
            EmitColumnMatchFailure(
                badOther,
                other.Match,
                XRegisterTag,
                1
            );

            return true;
        }

        private (Expr.Match Match, Action<int> Emit)? ReadFieldResult(Clause clause, string[] reserved)
        {
            if (clause is not
                {
                    Patterns: [var selector, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Value: Expr.Variable value } match,
                    Expr.Tuple { Items: [Expr.Literal tag, ..] } output]
                    }
                }
                || IsWildcard(input) || value.Name != input.Name
                || ReadEventRecord(match.Pattern) is not { Alias: null, Fields.Count: > 0 } shape
                || shape.Fields.Count + 1 != output.Items.Count || output.Items.Count >= FirstReservedXRegister
                || shape.Fields.Keys.Any(name => name == input.Name || reserved.Contains(name)
                    || selector is Erlang.Pattern.Variable binding && binding.Name == name))
            {
                return null;
            }

            var fields = shape.Fields.OrderBy(pair => pair.Value).ToArray();
            if (!output.Items.Skip(1).Select(item => (item as Expr.Variable)?.Name).SequenceEqual(fields.Select(pair => pair.Key)))
            {
                return null;
            }

            return (match, bad =>
            {
                owner.EmitRecordTest(
                    bad,
                    XRegisterTag,
                    1,
                    shape.Tag,
                    shape.Count
                );
                EmitOwnedRecordHeap(output.Items.Count + 1, 2);
                for (int index = 0; index < fields.Length; index++)
                {
                    owner.EmitTuplePart(1, fields[index].Value, Register(index));
                }

                owner.EmitTupleHeader(XRegisterTag, output.Items.Count);
                owner.LiteralOperand(tag.Value);
                for (int index = 0; index < fields.Length; index++)
                {
                    owner.Operand(XRegisterTag, Register(index));
                }

                owner.instructions.WriteByte(Return);
            }
            );

            int Register(int index) => index == fields.Length - 1 ? 1 : index == 0 ? 0 : index + 1;
        }

        private bool TryEmitCaughtRecordApply(Clause entry, EventRecord record, int failure)
        {
            if (entry.Body is not Expr.Catch { Operand: Expr.Call call }
                || ReadFixedApply(call) is not { Module: Expr.Variable module, Function: Expr.Literal { Value: Atom method } } apply
                || !record.Fields.ContainsKey(module.Name)
                || !IndependentVariables(entry.Patterns.Skip(1))
                || apply.Arguments.Count + 2 != entry.Patterns.Count + record.Fields.Count)
            {
                return false;
            }

            // All call operands are a permutation of checked fields and
            // incoming arguments. None of them survives the catch landing.
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < entry.Patterns.Count; i++)
            {
                var variable = (Erlang.Pattern.Variable)entry.Patterns[i];
                if (IsWildcard(variable) || !inputs.TryAdd(variable.Name, i))
                {
                    return false;
                }
            }

            int next = entry.Patterns.Count;
            foreach (var (name, _) in record.Fields.OrderBy(pair => pair.Value))
            {
                if (!inputs.TryAdd(name, next == apply.Arguments.Count + 1 ? 0 : next++))
                {
                    return false;
                }
            }

            var moves = new List<(int Destination, int Source)>();
            foreach (var argument in apply.Arguments.Append(module).Select((arg, i) => (Value: arg, Index: i)))
            {
                if (argument.Value is not Expr.Variable variable || !inputs.Remove(variable.Name, out int source))
                {
                    return false;
                }

                if (argument.Index != source)
                {
                    moves.Add((argument.Index, source));
                }
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            next = entry.Patterns.Count;
            foreach (int field in record.Fields.Values.Order())
            {
                owner.EmitTuplePart(0, field, next == apply.Arguments.Count + 1 ? 0 : next++);
            }

            int handler = Label();
            EmitFrameAllocation(apply.Arguments.Count + 1, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.EmitOrderedTailMoves(moves, [(apply.Arguments.Count + 1, method)]);
            owner.EmitCallLine(call, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, apply.Arguments.Count);
            EndCatch(0, handler);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitNestedRecordResult(Clause entry, EventRecord record, int failure)
        {
            // A final assignment followed by its result is transparent
            // only for a fresh name. A repeated binding is an exact test.
            if (entry.Body is Expr.Sequence
                {
                    Items: [var read, var construct,
                Expr.Match { Pattern: Erlang.Pattern.Variable alias, Value: var expression },
                Expr.Variable returned]
                } sequence
                && alias.Name == returned.Name && !IsWildcard(alias)
                && !record.Fields.ContainsKey(alias.Name)
                && !entry.Patterns.OfType<Erlang.Pattern.Variable>().Any(input => input.Name == alias.Name)
                && read is Expr.Match { Pattern: Erlang.Pattern.Variable head } && head.Name != alias.Name
                && construct is Expr.Match { Pattern: Erlang.Pattern.Variable innerName } && innerName.Name != alias.Name)
            {
                entry = entry with { Body = sequence with { Items = [read, construct, expression] } };
            }

            if (entry is not
                {
                    Patterns: [_, Erlang.Pattern.Variable first, Erlang.Pattern.Variable last],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable field,
                            Value: Expr.RecordAccess { Value: Expr.Variable source } access
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable product, Value: var nested },
                    var result]
                    }
                }
                || record.Fields.Count != 2 || !record.Fields.TryGetValue(source.Name, out int checkedField)
                || !DistinctBindings(
                    first,
                    last,
                    field,
                    product
                )
                || new[] { first, last, field, product }.Any(variable => record.Fields.ContainsKey(variable.Name))
                || ReadFoldTuple(nested) is not { Items: [Expr.Literal innerTag, ..] } inner
                || !MatchesVariables(
                    inner.Items.Skip(1).ToArray(),
                    first,
                    field,
                    last
                )
                || ReadFoldTuple(result) is not { Items: [Expr.Literal outerTag, Expr.Variable sibling, Expr.Variable value] } outer
                || value.Name != product.Name || source.Name == sibling.Name
                || !record.Fields.TryGetValue(sibling.Name, out int remaining))
            {
                return false;
            }

            // Keep the failing carrier intact until the nested access has
            // succeeded. The two last projections can each reuse their input.
            int bad = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            owner.EmitTuplePart(0, checkedField, 3);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                3,
                Term.A(access.Name),
                access.Arity
            );
            EmitOwnedRecordHeap(inner.Items.Count + outer.Items.Count + 2, 4);
            owner.EmitTuplePart(3, access.Index, 3);
            owner.EmitTuplePart(0, remaining, 0);
            owner.EmitTupleHeader(XRegisterTag, inner.Items.Count, 1);
            owner.LiteralOperand(innerTag.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, outer.Items.Count);
            owner.LiteralOperand(outerTag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            EmitColumnRecordFailure(
                bad,
                access,
                XRegisterTag,
                3
            );

            return true;
        }

        private bool TryEmitCapturedApplyPermutation(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: > 0 } closure
                || closure.CaptureCount + 1 != function.Arity
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input, ..], Body: Expr.Call target } row]
                || !HasUnconditionalParameters(row) || row.Patterns.Any(IsWildcard)
                || ReadFixedApply(target) is not { Module: Expr.Variable module, Function: Expr.Literal name } call
                || module.Name != input.Name || call.Arguments.Count != closure.CaptureCount)
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var moves = new List<(int Destination, int Source)> { (call.Arguments.Count, 0) };
            var used = new HashSet<int>();
            for (int index = 0; index < call.Arguments.Count; index++)
            {
                int source = call.Arguments[index] is Expr.Variable variable ? Array.IndexOf(parameters, variable.Name) : -1;
                if (source < 1 || !used.Add(source))
                {
                    return false;
                }

                if (index != source)
                {
                    moves.Add((index, source));
                }
            }

            EmitFrameAllocation(function.Arity, 0);
            owner.EmitOrderedTailMoves(moves, [(function.Arity, name.Value)]);
            owner.EmitCallLine(target, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, 0);

            return true;
        }
    }
}
