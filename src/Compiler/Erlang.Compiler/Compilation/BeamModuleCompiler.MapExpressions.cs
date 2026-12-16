using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static bool ContainsComputedMap(Expr expression) =>
        expression is Expr.MapComprehension
        || expression is Expr.Map map && !AttributeLiteral.TryNormalizeConstant(map, out _)
        || expression is not Expr.Fun { SelfName: not null }
            && LocalFunctionEntries.Children(expression).Any(ContainsComputedMap);

    private static readonly Comparer<Term> MapExpressionKeyOrder =
        Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true));

    private sealed partial class GeneralEmitter
    {
        private sealed record SelectedMapField(Atom Key, string[] Names);

        private sealed record SelectedMapArm(
            Atom Selector,
            List<Atom> Keys,
            SelectedMapField? Extra,
            Expr.Match Match,
            List<SelectedMapField> Fields,
            Expr.Call? Conversion,
            string TagName,
            Term Prefix,
            List<(string? Name, Term? Constant)> Items
        );

        private SelectedMapArm? ReadSelectedMapArm(Clause clause)
        {
            if (clause.Patterns is not [AliasPattern alias]
                || !TryReadPatternAlias(alias, out var input, out var shape)
                || shape is not MapPattern { Fields.Count: 1 or 2 } header
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: MapPattern { Fields.Count: > 0 } body, Value: Expr.Variable source } match,
                        Expr.Tuple { Items: [var prefix, Expr.List { Tail: null, Items.Count: > 0 } list] }
                    ]
                }
                || source.Name != input.Name || !DistinctBindings(input)
                || !TryFoldSourceConstant(prefix, out var literal))
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { input.Name };
            var keys = new List<Atom>();
            Atom? selector = null;
            string? tagName = null;
            SelectedMapField? extra = null;
            foreach (var member in header.Fields)
            {
                if (member.Key is not Expr.Literal { Value: Atom atom })
                {
                    return null;
                }

                if (member.Value is AliasPattern bound && clause.Guard is null && selector is null
                    && TryReadPatternAlias(bound, out var tag, out var test) && Bind(tag)
                    && test is Pattern.Literal { Value: Atom value })
                {
                    selector = atom;
                    tagName = tag.Name;
                    keys.Add(value);
                }
                else if (member.Value is Pattern.Variable binding && Bind(binding))
                {
                    if (clause.Guard is not null && header.Fields.Count == 1)
                    {
                        selector = atom;
                        tagName = binding.Name;
                        if (!ReadAtomGuardKeys(clause.Guard, binding.Name, keys))
                        {
                            return null;
                        }
                    }
                    else if (extra is null)
                    {
                        extra = new(atom, [binding.Name]);
                    }
                    else
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }
            }

            if (selector is null || tagName is null || keys.Count == 0 || keys.Distinct().Count() != keys.Count)
            {
                return null;
            }

            var occupied = new HashSet<Atom> { selector };
            if (extra is not null && !occupied.Add(extra.Key))
            {
                return null;
            }

            var fields = new List<SelectedMapField>();
            foreach (var member in body.Fields)
            {
                if (member.Key is not Expr.Literal { Value: Atom key } || !occupied.Add(key))
                {
                    return null;
                }

                if (member.Value is Pattern.Variable scalar && Bind(scalar))
                {
                    fields.Add(new(key, [scalar.Name]));
                }
                else if (member.Value is Pattern.Tuple { Items.Count: >= 2 } tuple
                    && tuple.Items.All(item => item is Pattern.Variable field && Bind(field)))
                {
                    fields.Add(new(key, tuple.Items.Cast<Pattern.Variable>().Select(field => field.Name).ToArray()));
                }
                else
                {
                    return null;
                }
            }

            // A single-use projection expires at its cons. Reject repeated
            // names, unused fields, dependent matches and other computations.
            names.Remove(input.Name);
            names.Remove(tagName);
            if (names.Count + 3 >= FirstReservedXRegister)
            {
                return null;
            }

            var items = new List<(string? Name, Term? Constant)>();
            Expr.Call? conversion = null;
            foreach (Expr item in list.Items)
            {
                if (item is Expr.Variable variable && names.Remove(variable.Name))
                {
                    items.Add((variable.Name, null));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    items.Add((null, constant));
                }
                else if (item is Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, Function: AutoImportNames.AtomToList, DynamicRemote: false,
                    Arguments: [Expr.Variable argument]
                } call && argument.Name == tagName && owner.ResolvesErlangBif(call) && conversion is null)
                {
                    if (keys.Count == 1)
                    {
                        items.Add((null, Term.String(keys[0].Name)));
                    }
                    else
                    {
                        conversion = call;
                        items.Add((tagName, null));
                    }
                }
                else
                {
                    return null;
                }
            }

            if (names.Count != 0 || items[^1].Name is null || conversion is not null && extra is not null)
            {
                return null;
            }

            fields.Sort((a, b) => TermOrder.Compare(a.Key, b.Key, exact: true));

            return new(
                selector,
                keys,
                extra,
                match,
                fields,
                conversion,
                tagName,
                literal,
                items
            );

            bool Bind(Pattern.Variable variable) =>
                variable.Name != VariableScopeNames.Wildcard && names.Add(variable.Name);
        }

        private bool TryEmitSelectedMapResults(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity != 1 || function.Clauses.Count < 2 || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            // Keys sharing a guard go to a single arm. A more specific
            // header for the same key precedes its unconditional fallback.
            var arms = new List<SelectedMapArm>();
            var initial = new Dictionary<Atom, int>();
            var fallback = new Dictionary<int, int>();
            foreach (var clause in function.Clauses)
            {
                if (ReadSelectedMapArm(clause) is not { } arm || arms.Count > 0 && !arm.Selector.Equals(arms[0].Selector))
                {
                    return false;
                }

                foreach (var key in arm.Keys)
                {
                    if (initial.TryGetValue(key, out int previous))
                    {
                        if (arm.Keys.Count != 1 || arms[previous].Extra is null || arm.Extra is not null
                            || !fallback.TryAdd(previous, arms.Count))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        initial.Add(key, arms.Count);
                    }
                }

                arms.Add(arm);
            }

            if (initial.Count < 2)
            {
                return false;
            }

            var keys = initial.Keys.ToList();
            keys.Sort((a, b) => TermOrder.Compare(a, b, exact: true));
            var order = new List<int>();
            foreach (int first in keys.Select(key => initial[key]).Reverse().Distinct())
            {
                order.Add(first);
                if (fallback.TryGetValue(first, out int other))
                {
                    order.Add(other);
                }
            }

            var targets = order.ToDictionary(index => index, _ => Label());
            var errors = new List<(int Label, BeamSourceLocation Location)>();
            EmitMapTest(0, failure);
            EmitSelectedMapLookup([(arms[0].Selector, 1)], failure);
            owner.EmitMembershipSelect(1, failure, keys.Select(key => ((Term)key, targets[initial[key]])));
            foreach (int index in order)
            {
                var arm = arms[index];
                Mark(targets[index]);
                if (arm.Extra is { } extra)
                {
                    int next = fallback.TryGetValue(index, out int other) ? targets[other] : failure;
                    EmitSelectedMapLookup([(extra.Key, 1)], next);
                }

                // Header failures try another clause. Body failures always
                // report the original map and the location of the body match.
                var at = arm.Match.SourceLine == 0 ? location
                    : new BeamSourceLocation(arm.Match.PreprocessorFile ?? location.File, arm.Match.SourceLine);
                int bad = Label();
                errors.Add((bad, at));
                EmitSelectedMapResult(arm, bad);
            }

            foreach (var (label, at) in errors)
            {
                Mark(label);
                owner.EmitLine(at);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private void EmitSelectedMapLookup(IReadOnlyList<(Atom Key, int Register)> fields, int failure)
        {
            owner.Op(GetMapElements, LabelTag, failure);
            owner.EmitTypedRegister(0, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Count * 2);
            foreach (var (key, register) in fields.Reverse())
            {
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, register);
            }
        }

        private void EmitSelectedMapResult(SelectedMapArm arm, int failure)
        {
            var values = new Dictionary<string, (int Tag, int Register)>(StringComparer.Ordinal);
            var live = new HashSet<int>();
            bool framed = arm.Conversion is not null;
            int first = framed || arm.Extra is not null ? 2 : 1;
            int count = arm.Fields.Count;
            int width = first + count;
            EmitSelectedMapLookup(arm.Fields.Select((field, i) => (field.Key, first + i)).ToArray(), failure);
            for (int i = 0; i < count; i++)
            {
                var field = arm.Fields[i];
                if (field.Names.Length > 1)
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        first + i,
                        field.Names.Length,
                        failure
                    );
                }
            }

            // Place the frame only after the last failing shape test. The
            // returned value replaces X0. Every map field crosses the call,
            // but its tuple members need not be projected until afterwards.
            if (arm.Conversion is { } call)
            {
                EmitFrameAllocation(width, count);
                for (int i = 0; i < count; i++)
                {
                    SaveOutgoingX(first + i, i);
                }

                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(call, location);
                live.Add(0);
                values.Add(arm.TagName, (XRegisterTag, 0));
            }
            else
            {
                if (arm.Extra is { } extra)
                {
                    values.Add(extra.Names[0], (XRegisterTag, 1));
                }

                live.UnionWith(Enumerable.Range(1, width - 1));
            }

            int heap = arm.Items.Count * ConsHeapWords + 3;
            EmitOwnedRecordHeap(heap, framed ? 1 : width);
            int sourceTag = framed ? YRegisterTag : XRegisterTag;
            for (int i = count - 1; i >= 0; i--)
            {
                var names = arm.Fields[i].Names;
                int input = framed ? i : first + i;
                if (names.Length == 1)
                {
                    values.Add(names[0], (sourceTag, input));
                    continue;
                }

                for (int index = 0; index < names.Length; index++)
                {
                    if (!framed && index == names.Length - 1)
                    {
                        live.Remove(input);
                    }

                    int destination = AllocateX();
                    owner.EmitTuplePart(
                        input,
                        index,
                        destination,
                        sourceTag
                    );
                    values.Add(names[index], (XRegisterTag, destination));
                }
            }

            int? tail = null;
            for (int i = arm.Items.Count - 1; i >= 0; i--)
            {
                var item = arm.Items[i];
                Action head;
                if (item.Name is { } name)
                {
                    var value = values[name];
                    if (value.Tag == XRegisterTag)
                    {
                        live.Remove(value.Register);
                    }

                    head = () => owner.Operand(value.Tag, value.Register);
                }
                else
                {
                    head = () => owner.LiteralOperand(item.Constant!);
                }

                if (tail is int previous)
                {
                    live.Remove(previous);
                }

                int result = AllocateX();
                EmitBranchCons(head, tail, result);
                tail = result;
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(arm.Prefix);
            owner.Operand(XRegisterTag, tail!.Value);
            if (framed)
            {
                owner.EmitFrameReturn(count);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }

            int AllocateX()
            {
                int next = 0;
                while (!live.Add(next))
                {
                    next++;
                }

                return next;
            }
        }

        private bool TryEmitRecordMapJoin(FunctionDefinition function, int failure)
        {
            if (owner.OnLoadFunction is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Pattern.Variable produced,
                            Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Literal parameter] } producer
                        },
                                Expr.Match { Pattern: Pattern.Variable original, Value: Expr.Map { Base: null } initial },
                                Expr.Match
                        {
                            Pattern: Pattern.Variable joined,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable optional,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }],
                                    Body: Expr.Variable unchanged
                                },
                                {
                                    Guard: null, Patterns: [var fallback],
                                    Body: Expr.Map
                                    {
                                        Base: Expr.Variable previous,
                                        Fields: [{ Exact: false, Key: var addedKey, Value: Expr.Variable added }]
                                    }
                                }]
                            }
                        },
                                Expr.Case
                        {
                            Value: Expr.Variable selector,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom selected }],
                                Body: Expr.Map
                                {
                                    Base: Expr.Variable selectedBase,
                                    Fields: [
                                    {
                                        Exact: false, Key: var resultKey,
                                        Value: Expr.Call { Arguments: [Expr.Variable argument] } transform
                                    }]
                                }
                            },
                            { Guard: null, Patterns: [var other], Body: Expr.Variable returned }]
                        }]
                    }
                } clause]
                || !IsWildcard(fallback) || !IsWildcard(other)
                || unchanged.Name != original.Name || previous.Name != original.Name || added.Name != optional.Name
                || selectedBase.Name != joined.Name || returned.Name != joined.Name
                || !AttributeLiteral.TryNormalizeConstant(addedKey, out Term key)
                || !AttributeLiteral.TryNormalizeConstant(resultKey, out Term finalKey)
                || !TryResolveOrdinaryCallTarget(producer, out _) || !TryResolveOrdinaryCallTarget(transform, out _))
            {
                return false;
            }

            // Match the entire head before any side effect. A nested tagged tuple needs a register
            // of its own for the second check. Retain both sources when multiple projections cross the call.
            var bindings = new List<Pattern.Variable> { produced, original, joined };
            var values = new Dictionary<string, (int Tag, int Register)>(StringComparer.Ordinal);
            int nestedRegister = function.Arity;
            int frame = nestedRegister + 1;
            int root = -1;
            for (int index = 0; index < function.Arity; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable variable)
                {
                    bindings.Add(variable);
                    if (!values.TryAdd(variable.Name, (YRegisterTag, frame - index - 1)))
                    {
                        return false;
                    }
                }
                else if (root < 0 && clause.Patterns[index] is Pattern.Tuple)
                {
                    root = index;
                }
                else
                {
                    return false;
                }
            }

            if (root < 0 || clause.Patterns[root] is not Pattern.Tuple record
                || !ReadRecordColumns(record, out Atom tag, out var columns)
                || columns.Length != 4 || columns.Count(column => column.Value is Pattern.Tuple) != 1
                || !values.TryGetValue(selector.Name, out var condition))
            {
                return false;
            }

            var child = columns.Single(column => column.Value is Pattern.Tuple);
            var nested = (Pattern.Tuple)child.Value;
            if (!ReadRecordColumns(nested, out Atom childTag, out var projections) || projections.Length < 2 || projections.Length + 2 >= BeamOperandParameters.MaximumRegister
                || projections.Any(field => field.Value is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var column in columns)
            {
                if (column.Index == child.Index)
                {
                    continue;
                }

                if (column.Value is not Pattern.Variable variable || !positions.TryAdd(variable.Name, column.Index))
                {
                    return false;
                }

                bindings.Add(variable);
            }

            bindings.AddRange(projections.Select(field => (Pattern.Variable)field.Value));
            if (!DistinctBindings(bindings.ToArray()) || !positions.TryGetValue(input.Name, out int firstField)
                || !positions.TryGetValue(optional.Name, out int testField) || !positions.TryGetValue(argument.Name, out int finalField)
                || firstField == testField || firstField == finalField || testField == finalField)
            {
                return false;
            }

            // Only literal-key associative updates may be combined. The later value wins on an exact key match.
            values.Add(produced.Name, (XRegisterTag, 0));
            int next = 1;
            foreach (var projection in projections)
            {
                values.Add(((Pattern.Variable)projection.Value).Name, (XRegisterTag, next++));
            }

            var fields = new SortedDictionary<Term, string>(MapExpressionKeyOrder);
            foreach (MapField field in initial.Fields)
            {
                if (field.Exact || field.Value is not Expr.Variable value || !values.ContainsKey(value.Name)
                    || !AttributeLiteral.TryNormalizeConstant(field.Key, out Term mapKey))
                {
                    return false;
                }

                fields[mapKey] = value.Name;
            }

            if (values.Keys.Any(name => name != selector.Name && !fields.Values.Contains(name)))
            {
                return false;
            }

            int testRegister = next++;
            values.Add(optional.Name, (XRegisterTag, testRegister));
            var combined = new SortedDictionary<Term, string>(fields, MapExpressionKeyOrder) { [key] = optional.Name };

            // Linear scan assigns Y slots in reverse frame order. On both incoming edges the map inputs
            // are dead. Only the second selector and the record for the final projection remain live.
            int rootSlot = frame - root - 1;
            const int producerCall = 0;
            const int construction = 1;
            const int selection = 2;
            const int projectionUse = 3;
            const int transformCall = 4;
            int[] lastUse = Enumerable.Repeat(construction, frame).ToArray();
            lastUse[condition.Register] = selection;
            lastUse[rootSlot] = projectionUse;
            int joinSlot = Array.LastIndexOf(lastUse, construction);
            lastUse[joinSlot] = transformCall;
            if (PlanCallFrameTrim(
                Enumerable.Range(0, frame).ToArray(),
                lastUse,
                Enumerable.Repeat(true, frame).ToArray(),
                producerCall,
                transformCall,
                false,
                Array.Empty<int>()
            ) is not { } trim || trim.Removed != frame - 1 || trim.Kills.Length != 0)
            {
                return false;
            }

            int extend = Label();
            int join = Label();
            int done = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                root,
                tag,
                record.Items.Count
            );
            owner.EmitTuplePart(root, child.Index, nestedRegister);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                nestedRegister,
                childTag,
                nested.Items.Count
            );
            EmitBranchFrame(frame, 0);
            owner.EmitTuplePart(root, firstField, 0);
            owner.EmitConstant(parameter.Value, 1);
            var at = EmitBranchCall(producer, location);
            foreach (var field in projections)
            {
                var destination = values[((Pattern.Variable)field.Value).Name];
                owner.EmitTuplePart(
                    0,
                    field.Index,
                    destination.Register,
                    YRegisterTag
                );
            }

            owner.EmitTuplePart(
                rootSlot,
                testField,
                testRegister,
                YRegisterTag
            );
            EmitFreshMap(fields, next);
            owner.EmitAtomTest(testRegister, absent.Name, extend);
            SaveOutgoingX(next, joinSlot);
            JumpTo(join);
            Mark(extend);
            EmitFreshMap(combined, 0);
            SaveOutgoingX(0, joinSlot);
            Mark(join);
            owner.Op(ExactEqualTest, LabelTag, done);
            owner.Operand(condition.Tag, condition.Register);
            owner.LiteralOperand(selected);
            owner.EmitTuplePart(
                rootSlot,
                finalField,
                0,
                YRegisterTag
            );
            foreach (var move in trim.Moves)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    move.Source,
                    YRegisterTag,
                    move.Destination
                );
            }

            EmitRangeTrim(trim.Removed, frame - trim.Removed);
            EmitBranchCall(transform, at);
            EmitMapInstruction(
                false,
                0,
                0,
                1,
                1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(finalKey);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame - trim.Removed);
            Mark(done);
            ReloadOutgoingY(joinSlot, 0);
            owner.EmitFrameReturn(frame);

            return true;

            void EmitFreshMap(SortedDictionary<Term, string> entriesByKey, int destination)
            {
                EmitMapInstruction(
                    false,
                    0,
                    null,
                    next,
                    entriesByKey.Count,
                    destination
                );
                foreach (var entry in entriesByKey)
                {
                    owner.LiteralOperand(entry.Key);
                    var value = values[entry.Value];
                    owner.Operand(value.Tag, value.Register);
                }
            }
        }

        private void EmitMap(Expr.Map map, int? guardFailure)
        {
            int operandBase = nextSlot;
            int? baseSlot = map.Base is null ? null : GuardSlot(map.Base, guardFailure);
            var fields = new List<(MapField Field, Term? Key, int? KeySlot, int? ValueSlot)>();
            foreach (MapField field in map.Fields)
            {
                int? keySlot = GuardSlot(field.Key, guardFailure);
                int? valueSlot = GuardSlot(field.Value, guardFailure);
                AttributeLiteral.TryNormalizeConstant(field.Key, out Term key);
                fields.Add((field, keySlot is null ? key : null, keySlot, valueSlot));
            }

            bool useProvenBase = fields.Count > 0 && baseSlot.HasValue && owner.entryMatchedMapUpdates.Contains(map);
            int? invalidMap = null;
            if (!useProvenBase && map.Base is { } source)
            {
                if (baseSlot is int register)
                {
                    Load(register);
                }
                else
                {
                    Expression(source, guardFailure);
                }

                invalidMap = guardFailure ?? Label();
                EmitMapTypeTest(0, invalidMap.Value);
            }

            int index = 0;
            while (index < fields.Count)
            {
                var first = fields[index];
                var batch = new List<(MapField Field, Term? Key, int? KeySlot, int? ValueSlot)> { first };
                int end = index + 1;
                if (first.Key is not null)
                {
                    while (end < fields.Count && fields[end].Key is not null && fields[end].Field.Exact == first.Field.Exact)
                    {
                        batch.Add(fields[end++]);
                    }
                    batch = batch.GroupBy(field => field.Key!).Select(group => group.Last())
                        .OrderBy(field => field.Key!, MapExpressionKeyOrder).ToList();
                }

                bool emptySource = map.Base is null && index == 0;
                bool fromEntry = useProvenBase && index == 0;
                EmitMapInstruction(
                    first.Field.Exact,
                    guardFailure ?? 0,
                    emptySource ? null : fromEntry ? baseSlot : 0,
                    emptySource || fromEntry ? 0 : 1,
                    batch.Count,
                    sourceTag: fromEntry ? YRegisterTag : XRegisterTag
                );
                foreach (var field in batch)
                {
                    GuardOperand(field.Field.Key, field.KeySlot);
                    GuardOperand(field.Field.Value, field.ValueSlot);
                }
                index = end;
            }

            if (invalidMap is int invalid && guardFailure is null)
            {
                int done = Label();
                JumpTo(done);
                Mark(invalid);
                EmitBadMapTuple(0);
                Call(ErlangModuleNames.Module, ErlangModuleNames.Error, 1);
                Mark(done);
            }
            ReleaseOperandSlots(operandBase);
        }

        private bool TryEmitMapAcrossCall(Clause clause)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call producer },
                            Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Map { Base: null } map },
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Call inner, Expr.Variable mapArgument] } tail
                        ]
                    }
                }
                || !DistinctBindings(input, value, saved)
                || mapArgument.Name != saved.Name
                || inner.Arguments is not [Expr.Variable first, Expr.Variable second]
                || first.Name != input.Name || second.Name != value.Name
                || !entries.TryGetValue((tail.Function, 2), out int entry)
                || ReadEntryCall(producer, [input.Name]) is not { } produce
                || ReadEntryCall(inner, [input.Name, value.Name]) is not { } invoke)
            {
                return false;
            }

            var fields = new SortedDictionary<Term, Expr>(MapExpressionKeyOrder);
            foreach (MapField field in map.Fields)
            {
                if (field.Exact || !AttributeLiteral.TryNormalizeConstant(field.Key, out Term key)
                    || field.Value is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(field.Value, out _)
                    || field.Value is Expr.Variable variable && variable.Name != value.Name)
                {
                    return false;
                }
                fields[key] = field.Value;
            }

            if (!fields.Values.Any(field => field is Expr.Variable))
            {
                return false;
            }

            owner.Op(Allocate, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(InitYRegisters);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitEntryCall(produce);

            EmitMapInstruction(
                false,
                0,
                null,
                1,
                fields.Count,
                destinationTag: YRegisterTag
            );
            foreach (var (key, field) in fields)
            {
                owner.LiteralOperand(key);
                if (field is Expr.Variable)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(field, out Term literal);
                    owner.LiteralOperand(literal);
                }
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitEntryCall(invoke, CallLocation(produce.Call, location));
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 1);

            return true;
        }

        private bool TryEmitDirectMap(Clause clause)
        {
            if (clause.Body is not Expr.Map map || !HasUnconditionalParameters(clause)
                || AttributeLiteral.TryNormalizeConstant(map, out _)
                || map.Base is not (null or Expr.Variable)
                || map.Fields.Select(field => field.Exact).Distinct().Skip(1).Any())
            {
                return false;
            }

            if (ReadDirectMapFields(map) is not { } fields)
            {
                return false;
            }

            int? source = map.Base is Expr.Variable variable ? ArgumentRegister(clause, variable.Name) : null;
            int? failure = null;
            if (source is int register)
            {
                failure = Label();
                EmitMapTypeTest(register, failure.Value);
            }

            if (fields.Count != 0)
            {
                int live = Math.Max(
                    source ?? -1,
                    fields.Values.OfType<Expr.Variable>()
                    .Select(value => ArgumentRegister(clause, value.Name)).DefaultIfEmpty(-1).Max()
                ) + 1;
                EmitMapInstruction(
                    map.Fields[0].Exact,
                    0,
                    source,
                    live,
                    fields.Count
                );
                foreach (var (key, value) in fields)
                {
                    owner.LiteralOperand(key);
                    EmitDirectOperand(clause, value);
                }
            }
            else if (source is int forwarded && forwarded != 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    forwarded,
                    XRegisterTag,
                    0
                );
            }

            owner.instructions.WriteByte(Return);
            if (failure is int invalid)
            {
                Mark(invalid);
                EmitBadMapTuple(source!.Value);
                if (map.FailureSourceLine > 0)
                {
                    owner.EmitLine(new BeamSourceLocation(map.FailureSourceFile ?? location.File, map.FailureSourceLine));
                }

                owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            }

            return true;
        }

        private bool TryEmitMapTailAfterCall(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Body: Expr.Call tail } clause]
                || tail.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(tail, out string? target)
                || target is null or ErlangModuleNames.Module
                || IsTrappingTailBif(target, tail.Function, tail.Arguments.Count))
            {
                return false;
            }

            // v3_core:expr_map evaluates pre-expressions before the is_map guard.
            // Admit one ordered call, followed by a saved base and only non-throwing
            // constructor operands. Other effects must stay on the generic path.
            int result = -1;
            Expr.Map? update = null;
            for (int index = 0; index < tail.Arguments.Count; index++)
            {
                Expr argument = tail.Arguments[index];
                if (argument is Expr.Call && result < 0)
                {
                    result = index;
                }
                else if (argument is Expr.Map { Base: Expr.Variable, Fields.Count: > 0 } map
                    && result >= 0 && update is null)
                {
                    update = map;
                }
                else if (argument is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(argument, out _))
                {
                    return false;
                }
            }

            if (update is null || update.FailureSourceLine <= 0 || result < 0
                || tail.Arguments[result] is not Expr.Call producer || producer.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var projection = ReadEntryMapProjection(clause);
            if (projection is null && !HasUnconditionalParameters(clause))
            {
                return false;
            }

            string[] inputs = projection?.Parameters
                ?? clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (ReadEntryCall(producer, inputs) is not { } first || first.Module == ErlangModuleNames.Module)
            {
                return false;
            }

            var survivors = tail.Arguments.Where((_, index) => index != result)
                .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Variable>()
                .Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            int live = EntryCallLiveCount(first, inputs);
            for (int index = inputs.Length - 1; index >= 0; index--)
            {
                if (inputs[index] != VariableScopeNames.Wildcard && survivors.Contains(inputs[index]))
                {
                    saved.Add(inputs[index], saved.Count);
                    live = Math.Max(live, index + 1);
                }
            }

            if (ReadCallArgumentConstructions(
                tail.Arguments,
                result,
                saved,
                savedMapUpdate: update
            ) is not { MapSourceSlot: int source, Moves.Count: 0 } plan)
            {
                return false;
            }

            if (projection is not null)
            {
                EmitEntryMapProjection(projection, function.Arity, owner.nextLabel - 2);
            }

            EmitFrameAllocation(live, saved.Count);
            for (int index = inputs.Length - 1; index >= 0; index--)
            {
                if (saved.TryGetValue(inputs[index], out int slot))
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        YRegisterTag,
                        slot
                    );
                }
            }

            EmitEntryCall(first);
            int? badMap = null;
            if (!owner.entryMatchedMapUpdates.Contains(update))
            {
                badMap = Label();
                owner.Op(IsMap, LabelTag, badMap.Value);
                owner.Operand(YRegisterTag, source);
            }

            // The call result in X0 stays live across the constructor heap check.
            // The map GC point additionally retains all constructed field values.
            EmitCallArgumentConstructions(plan, result);
            EmitPreparedFrameTail(
                new EntryCall(
                    tail,
                    target,
                    [],
                    []
                ),
                CallLocation(producer, location),
                saved.Count
            );

            if (badMap is int failure)
            {
                Mark(failure);
                EmitBadMapTuple(source, YRegisterTag);
                owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, saved.Count);
            }

            return true;
        }

        private bool TryEmitDirectMapTailArgument(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.Clauses is not [{ Guard: null, Body: Expr.Call { DynamicRemote: false } call } clause]
                || !HasUnconditionalParameters(clause) || call.Arguments.Count != function.Arity
                || !TryResolveOrdinaryCallTarget(call, out string? module) || module is null
                || IsTrappingTailBif(module, call.Function, call.Arguments.Count))
            {
                return false;
            }

            int updated = -1;
            SortedDictionary<Term, Expr>? operands = null;
            for (int index = 0; index < call.Arguments.Count; index++)
            {
                Expr argument = call.Arguments[index];
                if (argument is Expr.Map { Base: Expr.Variable mapInput, Fields.Count: > 0 } map && updated < 0
                    && ArgumentRegister(clause, mapInput.Name) == index
                    && !map.Fields.Any(field => field.Exact)
                    && ReadDirectMapFields(map) is { } fields
                    && fields.Values.OfType<Expr.Variable>().All(value => ArgumentRegister(clause, value.Name) >= 0))
                {
                    updated = index;
                    operands = fields;
                }
                else if (argument is not Expr.Variable variable || ArgumentRegister(clause, variable.Name) != index)
                {
                    return false;
                }
            }

            if (operands is null)
            {
                return false;
            }

            int badMap = Label();
            EmitMapTypeTest(updated, badMap);
            EmitMapInstruction(
                exact: false,
                failure: 0,
                source: updated,
                live: function.Arity,
                count: operands.Count,
                destination: updated
            );
            foreach (var (key, value) in operands)
            {
                owner.LiteralOperand(key);
                EmitDirectOperand(clause, value);
            }

            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module, call.Function, function.Arity));
            Mark(badMap);
            EmitBadMapTuple(updated);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));

            return true;
        }

        private static SortedDictionary<Term, Expr>? ReadDirectMapFields(Expr.Map map)
        {
            var fields = new SortedDictionary<Term, Expr>(MapExpressionKeyOrder);
            foreach (MapField field in map.Fields)
            {
                if (!AttributeLiteral.TryNormalizeConstant(field.Key, out Term key) || !IsCallOperand(field.Value))
                {
                    return null;
                }

                fields[key] = field.Value;
            }

            return fields;
        }

        private void EmitMapTypeTest(int register, int failure)
        {
            owner.Op(IsMap, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
        }

        private void EmitMapInstruction(
            bool exact,
            int failure,
            int? source,
            int live,
            int count,
            int destination = 0,
            int destinationTag = XRegisterTag,
            int sourceTag = XRegisterTag
        )
        {
            owner.Op(exact ? PutMapExact : PutMapAssoc, LabelTag, exact ? failure : 0);
            if (source is int register)
            {
                owner.Operand(sourceTag, register);
            }
            else
            {
                owner.LiteralOperand(new MapTerm([]));
            }
            owner.Operand(destinationTag, destination);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, count * 2);
        }

        private void EmitBadMapTuple(int register, int registerTag = XRegisterTag)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, registerTag == XRegisterTag ? register + 1 : 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangErrorReasons.BadMap)), (registerTag, register));
        }
    }
}
