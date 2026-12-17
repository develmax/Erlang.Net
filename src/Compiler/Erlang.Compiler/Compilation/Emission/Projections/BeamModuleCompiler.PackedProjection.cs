using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PackedProjection(
            Atom Tag,
            int Width,
            int Heap,
            int Next,
            Dictionary<string, int> Registers,
            Action Read,
            Action Build
        );

        // Project in field order, reusing the record register only at the last read.
        // The nested tuple can then occupy the lowest register killed by its operands.
        private PackedProjection? ReadPackedProjection(
            Erlang.Pattern.Tuple tuple,
            Expr.RecordConstruction record,
            int arity,
            bool keepInput,
            bool keepFirst,
            int destination,
            Dictionary<string, int> incoming
        )
        {
            if (record.Wildcard != null || tuple.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                || !IndependentVariables(tuple.Items.Skip(1))
                || record.Fields.Select(field => field.Name).Distinct(StringComparer.Ordinal).Count() != record.Fields.Count
                || record.Fields.Any(field => !record.Definition.Fields.Any(item => item.Name == field.Name)))
            {
                return null;
            }

            var reads = tuple.Items.Select((field, index) => (field, index)).Skip(1)
                .Where(pair => !IsWildcard(pair.field)).Select(pair => ((Erlang.Pattern.Variable)pair.field, pair.index)).ToArray();
            if (reads.Length < 2)
            {
                return null;
            }

            int next = arity;
            var registers = new Dictionary<string, int>(incoming, StringComparer.Ordinal);
            for (int i = 0; i < reads.Length; i++)
            {
                int target = i == 0 && !keepFirst ? 0 : !keepInput && i == reads.Length - 1 ? 1 : next++;
                if (!registers.TryAdd(reads[i].Item1.Name, target))
                {
                    return null;
                }
            }

            var used = new HashSet<string>(StringComparer.Ordinal);
            var nested = new List<int>();
            var fields = new List<(Term? Literal, int Index)>();
            foreach (var field in record.Definition.Fields)
            {
                Expr expression = record.Fields.FirstOrDefault(item => item.Name == field.Name)?.Value ?? field.Value;
                if (AttributeLiteral.TryNormalizeConstant(expression, out var literal))
                {
                    fields.Add((literal, 0));
                }
                else if (expression is Expr.Variable variable && registers.TryGetValue(variable.Name, out int index)
                    && used.Add(variable.Name))
                {
                    fields.Add((null, index));
                }
                else if (expression is Expr.Tuple { Items.Count: > 1 } inner && nested.Count == 0)
                {
                    foreach (var element in inner.Items)
                    {
                        if (element is not Expr.Variable part || !used.Add(part.Name) || incoming.ContainsKey(part.Name)
                            || !registers.TryGetValue(part.Name, out int source))
                        {
                            return null;
                        }

                        nested.Add(source);
                    }
                    fields.Add((null, nested.Min()));
                }
                else
                {
                    return null;
                }
            }

            if (nested.Count == 0 || used.Count != registers.Count)
            {
                return null;
            }

            return new PackedProjection(
                tag,
                tuple.Items.Count,
                fields.Count + 2 + nested.Count + 1,
                next,
                registers,
                Read,
                Build
            );

            void Read()
            {
                foreach (var (variable, index) in reads)
                {
                    owner.EmitTuplePart(1, index, registers[variable.Name]);
                }
            }

            void Build()
            {
                owner.EmitTupleHeader(XRegisterTag, nested.Count, nested.Min());
                foreach (int input in nested)
                {
                    owner.Operand(XRegisterTag, input);
                }
                owner.EmitTupleHeader(XRegisterTag, fields.Count + 1, destination);
                owner.LiteralOperand(Term.A(record.Definition.Name));
                foreach (var (literal, input) in fields)
                {
                    if (literal is not null)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, input);
                    }
                }
            }
        }

        private bool TryEmitPackedRows(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity is not (2 or 3)
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 3)
            {
                return TryEmitPackedStack(function, failure);
            }

            var rows = new List<(Atom Key, Action<int> Emit, Expr.Match Match)>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [var selector, Erlang.Pattern.Variable source],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple pattern, Value: Expr.Variable input } match,
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable stream, Value: Expr.List
                                {
                                    Items: [
                                Expr.RecordConstruction record], Tail: Expr.Call
                                {
                                    Function: AutoImportNames.Get,
                                    Arguments: [Expr.Literal key]
                                } lookup
                                }
                            }, ..]
                        } body
                    }
                    || !DistinctBindings(source, stream) || source.Name != input.Name || !owner.ResolvesErlangBif(lookup)
                    || !IndependentVariables(pattern.Items.Skip(1), source, stream))
                {
                    return false;
                }

                if (selector is Erlang.Pattern.Literal { Value: Atom name }
                    && body.Items is [_, _, Expr.Fun { SelfName: null } closure]
                    && !rows.Any(entry => entry.Key.Name == name.Name)
                    && ReadPackedProjection(
                        pattern,
                        record,
                        2,
                        false,
                        false,
                        0,
                        []
                    ) is { } packed)
                {
                    var available = packed.Registers.Keys.Append(source.Name).Append(stream.Name)
                        .ToDictionary(variable => variable, _ => (Term)Nil.Value, StringComparer.Ordinal);
                    try
                    {
                        var captures = ClosureCaptures.Capture(closure, available);
                        if (captures.Count != 1 || !captures.ContainsKey(stream.Name))
                        {
                            return false;
                        }
                    }
                    catch (NotSupportedException)
                    {
                        return false;
                    }

                    rows.Add((name, failed =>
                    {
                        owner.EmitRecordTest(
                            failed,
                            XRegisterTag,
                            1,
                            packed.Tag,
                            packed.Width
                        );
                        owner.EmitClosureAllocation(packed.Heap + ConsHeapWords + 1, 2, 1);
                        packed.Read();
                        owner.EmitDictionaryLookup(packed.Next, key.Value);
                        packed.Build();
                        EmitRecordCons(XRegisterTag, packed.Next);
                        var previous = variables;
                        variables = new Dictionary<string, int>(StringComparer.Ordinal);
                        EmitGeneralClosure(closure, heapChecked: true,
                            captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [stream.Name] = 0 });
                        variables = previous;
                        owner.instructions.WriteByte(Return);
                    }, match));
                }
                else if (function.Clauses.Count == 1 && selector is Erlang.Pattern.Variable limit
                    && body.Items is [_, _, Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable selected,
                        Value: Expr.Case
                        {
                            Value: Expr.Variable size, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom all }], Body: Expr.Variable keep },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable count], Body: Expr.Call take }]
                        }
                    }, Expr.Call map]
                    && DistinctBindings(
                        limit,
                        source,
                        stream,
                        selected,
                        count
                    )
                    && IndependentVariables(
                        pattern.Items.Skip(1),
                        limit,
                        source,
                        stream,
                        selected,
                        count
                    )
                    && size.Name == limit.Name && keep.Name == stream.Name && MatchesVariables(take.Arguments, stream, count)
                    && MatchesVariables(map.Arguments, selected) && TryResolveOrdinaryCallTarget(map, out _)
                    && TryResolveOrdinaryCallTarget(take, out _)
                    && ReadPackedProjection(
                        pattern,
                        record,
                        2,
                        false,
                        true,
                        1,
                        []
                    ) is { } plan)
                {
                    int limited = Label();
                    int join = Label();
                    int bad = Label();
                    owner.EmitRecordTest(
                        bad,
                        XRegisterTag,
                        1,
                        plan.Tag,
                        plan.Width
                    );
                    EmitFrameAllocation(2, 1, plan.Heap + ConsHeapWords);
                    EmitFrameInitialization(0, 1);
                    plan.Read();
                    owner.EmitDictionaryLookup(plan.Next, key.Value);
                    plan.Build();
                    owner.Op(PutList, XRegisterTag, 1);
                    owner.Operand(XRegisterTag, plan.Next);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitAtomTest(0, all.Name, limited);
                    ReloadOutgoingY(0, 0);
                    JumpTo(join);
                    Mark(limited);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    owner.EmitSlotKills([0]);
                    var at = EmitBranchCall(take, location);
                    Mark(join);
                    EmitBranchTail(map, 1, at);
                    EmitRowFailure(
                        bad,
                        match,
                        XRegisterTag,
                        1
                    );

                    return true;
                }
                else
                {
                    return false;
                }
            }

            if (rows.Count < 2)
            {
                return false;
            }

            var ordered = rows.OrderByDescending(row => row.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(row => (row.Key, row.Emit, row.Match, Entry: Label())).ToArray();
            var failures = ordered.Select(_ => Label()).ToArray();
            owner.EmitMembershipSelect(0, failure, ordered.Reverse().Select(row => ((Term)row.Key, row.Entry)));
            for (int i = 0; i < ordered.Length; i++)
            {
                Mark(ordered[i].Entry);
                ordered[i].Emit(failures[i]);
            }
            for (int i = 0; i < ordered.Length; i++)
            {
                EmitRowFailure(
                    failures[i],
                    ordered[i].Match,
                    XRegisterTag,
                    1
                );
            }

            return true;
        }

        private bool TryEmitPackedStack(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable value, AliasPattern alias, Erlang.Pattern.Variable guard],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable entry, Value: Expr.RecordConstruction record },
                        Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom direct }], Body: Expr.RecordUpdate immediate },
                            { Guard: Expr.Variable test, Patterns: [Erlang.Pattern.Literal { Value: Atom conditional }], Body: Expr.Variable unchanged },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Call
                                    {
                                        Function: AutoImportNames.Put, Arguments: [Expr.Literal target, Expr.List
                                        {
                                            Items: [
                                        Expr.Variable item], Tail: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal from] } read
                                        }]
                                    } save,
                                    Expr.RecordUpdate delayed]
                                }
                            }]
                        }]
                    }
                }]
                || !TryReadPatternAlias(alias, out var state, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || !DistinctBindings(
                    value,
                    state,
                    guard,
                    entry
                ) || !IndependentVariables(
                    tuple.Items.Skip(1),
                    value,
                    state,
                    guard,
                    entry
                )
                || guard.Name != test.Name || state.Name != unchanged.Name || entry.Name != item.Name || !IsWildcard(any)
                || direct.Name == conditional.Name || !owner.ResolvesErlangBif(lookup) || !owner.ResolvesErlangBif(save)
                || !owner.ResolvesErlangBif(read)
                || ReadPackedProjection(
                    tuple,
                    record,
                    3,
                    true,
                    true,
                    0,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [value.Name] = 0, [guard.Name] = 2 }
                ) is not { } plan
                || ReadStep(immediate) is not { } first || ReadStep(delayed) is not { } last
                || immediate.Name != plan.Tag.Name || delayed.Name != plan.Tag.Name
                || immediate.Fields[0].Index != delayed.Fields[0].Index)
            {
                return false;
            }

            int field = immediate.Fields[0].Index;
            int input = plan.Registers[((Erlang.Pattern.Variable)tuple.Items[field]).Name];
            int selector = input == 3 ? 4 : 3;
            var exits = new[] { (Key: direct, Guard: false), (Key: conditional, Guard: true) }
                .OrderByDescending(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(arm => (arm.Key, arm.Guard, Target: Label())).ToArray();
            int fallback = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                plan.Tag,
                plan.Width
            );
            EmitOwnedRecordHeap(plan.Heap, 3);
            plan.Read();
            plan.Build();
            owner.EmitDictionaryLookup(selector, key.Value);
            owner.EmitMembershipSelect(selector, fallback, exits.Reverse().Select(arm => ((Term)arm.Key, arm.Target)));
            foreach (var arm in exits)
            {
                Mark(arm.Target);
                if (arm.Guard)
                {
                    owner.EmitAtomTest(2, ErlangBooleanAtoms.True, fallback);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(Return);
                }
                else
                {
                    Increment(first, location, false);
                }
            }

            Mark(fallback);
            EmitFrameAllocation(input + 1, 2, ConsHeapWords);
            SaveOutgoingX(input, 0);
            SaveOutgoingX(1, 1);
            owner.EmitDictionaryLookup(1, from.Value);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(target.Value, 0);
            Increment(last, EmitBranchCall(save, location), true);

            return true;

            Expr.Binary? ReadStep(Expr.RecordUpdate update)
            {
                if (update.Value is not Expr.Variable source || source.Name != state.Name || update.Arity != tuple.Items.Count
                    || update.Fields is not [
                        {
                            Index: var index, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable current, Right: Expr.Literal { Value: Integer delta }
                            } operation
                        }]
                    || index <= 0 || index >= tuple.Items.Count || delta.Value == 0
                    || tuple.Items[index] is not Erlang.Pattern.Variable item || item.Name != current.Name
                    || !record.Fields.Any(field => field.Value is Expr.Variable copy && copy.Name == current.Name))
                {
                    return null;
                }

                return operation;
            }

            void Increment(Expr.Binary step, BeamSourceLocation at, bool framed)
            {
                int tag = framed ? YRegisterTag : XRegisterTag;
                owner.EmitArithmeticLine(step.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, framed ? 0 : input + 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, step.Operator, 2));
                owner.Operand(tag, framed ? 0 : input);
                owner.LiteralOperand(((Expr.Literal)step.Right).Value);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(plan.Width + 1, framed ? 1 : 2);
                if (framed)
                {
                    EmitStackRecordUpdate(
                        plan.Width,
                        1,
                        false,
                        (field, XRegisterTag, 0, NumberTypeBits)
                    );
                    owner.EmitFrameReturn(2);
                }
                else
                {
                    owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
                    owner.Operand(BeamWire.UnsignedTag, plan.Width);
                    owner.EmitTypedRegister(1, TupleTypeBits);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, field + 1);
                    owner.EmitTypedRegister(0, NumberTypeBits);
                    owner.instructions.WriteByte(Return);
                }
            }
        }
    }
}
