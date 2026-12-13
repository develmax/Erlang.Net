using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private bool ReturnsRecursivePair(string name, int arity)
    {
        var producer = sourceModule?.Functions.FirstOrDefault(f => f.Name == name && f.Arity == arity);

        return producer is not null && producer.Clauses.Any(c => c.Body is Expr.Tuple { Items.Count: 2 })
            && producer.Clauses.All(c => c.Body is Expr.Tuple { Items.Count: 2 }
                || c.Body is Expr.Call { Module: null, DynamicRemote: false } recurse
                    && recurse.Arguments.Count == arity && recurse.Function == name);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDirectGuardedRecordAccess(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Patterns: [Pattern.Variable input], Guard: { } guard, Body: Expr.Literal accepted },
                { Patterns: [Pattern.Variable { }], Guard: null, Body: Expr.Literal rejected }
            ])
            {
                return false;
            }

            var (access, expected) = guard switch
            {
                Expr.RecordAccess field => (field, "true"),
                Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.RecordAccess field,
                    Right: Expr.Literal { Value: Atom atom }
                } => (field, atom.Name),
                _ => (null, null)
            };
            if (access?.Value is not Expr.Variable source || source.Name != input.Name)
            {
                return false;
            }

            int failure = Label();
            EmitDetailRecordTest(
                0,
                access.Arity,
                Term.A(access.Name),
                failure
            );
            owner.EmitTuplePart(0, access.Index, 0);
            owner.EmitAtomTest(0, expected!, failure);
            owner.EmitConstant(accepted.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(rejected.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Dictionary<string, (int Slot, string Tag, int Arity)> checkedRecordBindings = new(StringComparer.Ordinal);

        private void RememberCheckedRecord(Pattern pattern)
        {
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape)
                && shape is Erlang.Pattern.Tuple tuple)
            {
                if (HasTupleTag(tuple, out Atom tag) && variables.TryGetValue(binding.Name, out int slot))
                {
                    checkedRecordBindings[binding.Name] = (slot, tag.Name, tuple.Items.Count);
                }

                pattern = tuple;
            }

            // Pattern emission has already checked every member on this edge.
            // Keep the nested aliases in the same arm-local record scope.
            if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled && pattern is Erlang.Pattern.Tuple matched)
            {
                foreach (Pattern field in matched.Items)
                {
                    if (field is AliasPattern or Erlang.Pattern.Tuple)
                    {
                        RememberCheckedRecord(field);
                    }
                }
            }
        }

        private void RememberRecordGuard(Expr? guard)
        {
            if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled && guard is not null
                && owner.ReadRecordTest(guard) is { Value: Expr.Variable variable } record
                && SavedRecordSlot(variable) is not null)
            {
                RememberRecordShape(variable.Name, record.Name.Name, record.Arity);
            }
        }

        private void RememberRecordAccesses(Expr expression)
        {
            switch (expression)
            {
                case Expr.RecordAccess access:
                    RememberRecordAccesses(access.Value);
                    if (access.Value is Expr.Variable record)
                    {
                        RememberRecordShape(record.Name, access.Name, access.Arity);
                    }

                    break;
                case Expr.Match match:
                    RememberRecordAccesses(match.Value);
                    break;
                case Expr.Block block:
                    RememberRecordAccesses(block.Body);
                    break;
                case Expr.Call call:
                    foreach (Expr argument in call.Arguments)
                    {
                        RememberRecordAccesses(argument);
                    }

                    break;
            }
        }

        private void RememberRecordShape(string name, string tag, int arity)
        {
            if (variables.TryGetValue(name, out int slot)
                && (!checkedRecordBindings.TryGetValue(name, out var proof) || proof != (slot, tag, arity)))
            {
                checkedRecordBindings = new(checkedRecordBindings, StringComparer.Ordinal) { [name] = (slot, tag, arity) };
            }
        }

        private int? CheckedRecordSlot(Expr source, string tag, int arity) =>
            source is Expr.Variable variable
            && checkedRecordBindings.TryGetValue(variable.Name, out var proof)
            && proof.Tag == tag && proof.Arity == arity
            && variables.TryGetValue(variable.Name, out int slot) && slot == proof.Slot
                ? slot
                : null;

        private int? SavedRecordSlot(Expr source) => source is Expr.Variable variable
            && !deferredPairMembers.ContainsKey(variable.Name)
            && variables.TryGetValue(variable.Name, out int slot)
                ? slot : null;

        private int? PrepareRecordOperand(Expr value, int? guardFailure)
        {
            int? slot = SavedRecordSlot(value);
            if (slot is null)
            {
                Expression(value, guardFailure);
            }

            return slot;
        }

        private void EmitRecordAccess(Expr.RecordAccess access, int destination, int? guardFailure = null)
        {
            if (CheckedRecordSlot(access.Value, access.Name, access.Arity) is int recordSlot)
            {
                EmitSavedRecordField(recordSlot, access.Index, destination);

                return;
            }

            int? savedRecord = PrepareRecordOperand(access.Value, guardFailure);

            if (guardFailure is int failure)
            {
                owner.EmitRecordTest(
                    failure,
                    savedRecord.HasValue ? YRegisterTag : XRegisterTag,
                    savedRecord.GetValueOrDefault(),
                    Term.A(access.Name),
                    access.Arity
                );
            }
            else
            {
                EmitCheckedRecord(
                    access.Name,
                    access.Arity,
                    savedRecord,
                    new(access.PreprocessorFile, access.SourceLine)
                );
            }

            if (savedRecord is int savedSlot)
            {
                EmitSavedRecordField(savedSlot, access.Index, destination);
            }
            else
            {
                owner.EmitTuplePart(0, access.Index, destination);
            }
        }

        private bool TryLoadComputedCheckedRecordArguments(
            IReadOnlyList<Expr> expressions,
            out BeamSourceLocation previous
        )
        {
            previous = location;
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || owner.receiveScratchRegisters is not null
                || expressions.Count >= FirstReservedXRegister || expressions.FirstOrDefault() is not Expr.RecordAccess)
            {
                return false;
            }

            Expr.Call? producer = null;
            Expr.RecordAccess? producerField = null;
            int computed = -1;
            var fields = new List<(int Destination, int Slot, Expr.RecordAccess Field)>();
            var stack = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            for (int destination = 0; destination < expressions.Count; destination++)
            {
                Expr expression = expressions[destination];
                if (expression is Expr.RecordAccess field
                    && CheckedRecordSlot(field.Value, field.Name, field.Arity) is int fieldSlot)
                {
                    fields.Add((destination, fieldSlot, field));
                }
                else if (expression is Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.RecordAccess input]
                } unary && producer is null && entries.ContainsKey((unary.Function, 1))
                    && CheckedRecordSlot(input.Value, input.Name, input.Arity) is not null)
                {
                    producer = unary;
                    producerField = input;
                    computed = destination;
                }
                else if (SavedRecordSlot(expression) is int saved)
                {
                    stack.Add((destination, saved));
                }
                else if (AttributeLiteral.TryNormalizeConstant(expression, out Term value))
                {
                    constants.Add((destination, value));
                }
                else
                {
                    return false;
                }
            }

            if (producer is null || producerField is null || computed <= 0 || fields.Count != 2
                || producerField.Value is not Expr.Variable record || fields.Any(projection =>
                    projection.Field.Value is not Expr.Variable alias || alias.Name != record.Name
                    || projection.Field.Name != producerField.Name || projection.Field.Arity != producerField.Arity)
                || CheckedRecordSlot(record, producerField.Name, producerField.Arity) is not int carrier)
            {
                return false;
            }

            // All other operands are already bound or checked. Project the unary
            // input at its original call and leave the other two reads until return.
            EmitSavedRecordField(carrier, producerField.Index, 0);
            owner.EmitCallLine(producer, location);
            Call(null, producer.Function, 1);
            previous = CallLocation(producer, location);
            int scratch = stack.Count == 0 ? expressions.Count : stack[0].Destination;
            foreach (var (destination, slot, field) in fields)
            {
                EmitSavedRecordField(slot, field.Index, destination == 0 ? scratch : destination);
            }

            owner.EmitOrderedTailMoves([(0, scratch), (computed, 0)], constants, stack);

            return true;
        }

        private bool TryLoadRecordFieldArguments(IReadOnlyList<Expr> expressions)
        {
            if (owner.receiveScratchRegisters is not null || expressions.Count > FirstReservedXRegister
                || expressions.Count(expression => expression is Expr.RecordAccess) < 2)
            {
                return false;
            }

            var operands = new (int Slot, Term? Constant, Expr.RecordAccess? Field)[expressions.Count];
            for (int index = 0; index < expressions.Count; index++)
            {
                Expr expression = expressions[index];
                var field = expression as Expr.RecordAccess;
                if ((field?.Value ?? expression) is Expr.Variable variable
                    && variables.TryGetValue(variable.Name, out int slot)
                    && !deferredPairMembers.ContainsKey(variable.Name))
                {
                    operands[index] = (slot, null, field);
                }
                else if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    operands[index] = (0, constant, null);
                }
                else
                {
                    return false;
                }
            }

            // Only record checks can fail here. Keep their order and read from the saved
            // inputs so checks and projections leave earlier X arguments intact.
            var incomingRecords = checkedRecordBindings;
            for (int index = 0; index < operands.Length; index++)
            {
                if (operands[index] is not (var slot, _, { } field))
                {
                    continue;
                }

                if (CheckedRecordSlot(field.Value, field.Name, field.Arity) is null)
                {
                    EmitCheckedRecord(
                        field.Name,
                        field.Arity,
                        slot,
                        new(field.PreprocessorFile, field.SourceLine)
                    );
                    RememberRecordAccesses(field);
                }

                EmitSavedRecordField(slot, field.Index, index);
            }
            checkedRecordBindings = incomingRecords;

            for (int index = 0; index < operands.Length; index++)
            {
                var (slot, constant, field) = operands[index];
                if (constant is not null)
                {
                    owner.EmitConstant(constant, index);
                }
                else if (field is null)
                {
                    Load(slot, index);
                }
            }

            return true;
        }

        private void EmitSavedRecordField(int slot, int field, int destination)
        {
            owner.Op(GetTupleElement, YRegisterTag, slot);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(XRegisterTag, destination);
        }

        private void EmitCheckedRecord(
            string name,
            int arity,
            int? slot,
            BeamSourceLocation? failureLocation = null
        )
        {
            int failure = Label();
            int valid = Label();
            int tag = slot.HasValue ? YRegisterTag : XRegisterTag;
            int source = slot.GetValueOrDefault();
            owner.EmitRecordTest(
                failure,
                tag,
                source,
                Term.A(name),
                arity
            );
            JumpTo(valid);
            Mark(failure);
            if (failureLocation is { Line: > 0 } at)
            {
                BeamSourceLocation previous = owner.lastEmittedLine;
                owner.EmitLine(at);
                owner.lastEmittedLine = previous;
            }

            owner.Op(BadRecord, tag, source);
            Mark(valid);
        }

        private const int RecordUpdateArityLimit = 512;

        // Sort disjoint request shapes before placing frames. Each branch
        // sees the incoming arguments, and only the selected branch allocates.
        private bool TryEmitRecordRequestBranches(FunctionDefinition function, int failure)
        {
            if (function.Arity < 2 || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is not null || function.Clauses.Count < 3)
            {
                return false;
            }

            var tuples = new SortedDictionary<int, (Atom Tag, Action<int, int> Emit, Expr.Case? Choice)>();
            var atoms = new SortedDictionary<Atom, Action<int, int>>(Comparer<Atom>.Create(CompareAtoms));
            int stateRegister = function.Arity - 1;
            foreach (var clause in function.Clauses)
            {
                if (clause.Guard is not null || clause.Patterns[^1] is not AliasPattern alias
                    || !TryReadPatternAlias(alias, out var state, out var shape)
                    || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom record }, ..] } product
                    || state.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                var bound = new HashSet<string>(StringComparer.Ordinal) { state.Name };
                var fields = new Dictionary<string, int>(StringComparer.Ordinal);
                int width = product.Items.Count;
                for (int i = 1; i < width; i++)
                {
                    if (product.Items[i] is not Pattern.Variable variable)
                    {
                        return false;
                    }

                    if (variable.Name != VariableScopeNames.Wildcard)
                    {
                        if (!bound.Add(variable.Name))
                        {
                            return false;
                        }

                        fields.Add(variable.Name, i);
                    }
                }

                foreach (var pattern in clause.Patterns.Skip(1).SkipLast(1))
                {
                    if (pattern is not Pattern.Variable ignored || ignored.Name != VariableScopeNames.Wildcard && !bound.Add(ignored.Name))
                    {
                        return false;
                    }
                }

                if (clause.Patterns[0] is Pattern.Literal { Value: Atom key })
                {
                    var emit = PlanStateRead(
                        clause.Body,
                        state.Name,
                        fields,
                        bound,
                        record,
                        width,
                        function.Arity
                    );
                    if (emit is null || !atoms.TryAdd(key, WithStateTest(emit)))
                    {
                        return false;
                    }

                    continue;
                }

                if (clause.Patterns[0] is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } request)
                {
                    return false;
                }

                var args = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 1; i < request.Items.Count; i++)
                {
                    if (request.Items[i] is not Pattern.Variable arg || arg.Name == VariableScopeNames.Wildcard || !bound.Add(arg.Name))
                    {
                        return false;
                    }

                    args.Add(arg.Name, i);
                }

                var branch = PlanStateQuery(
                    clause.Body,
                    state.Name,
                    args,
                    fields,
                    function.Arity
                );
                var choice = clause.Body as Expr.Case;
                branch ??= PlanLookupInsert(
                    clause.Body,
                    state.Name,
                    args,
                    fields,
                    bound,
                    record,
                    width,
                    function.Arity
                );
                if (branch is null || !tuples.TryAdd(request.Items.Count, (tag, WithStateTest(branch), choice)))
                {
                    return false;
                }

                Action<int, int> WithStateTest(Action<int, int> action) => (alternate, invalid) =>
                {
                    owner.EmitRecordTest(
                        failure,
                        XRegisterTag,
                        stateRegister,
                        record,
                        width
                    );
                    action(alternate, invalid);
                };
            }

            if (tuples.Count < 2 || atoms.Count < 2)
            {
                return false;
            }

            var labels = new Dictionary<int, (int Start, int Other)>();
            foreach (var (size, arm) in tuples.Reverse())
            {
                labels[size] = (Label(), arm.Choice is not null ? Label() : 0);
            }

            int nonTuple = Label();
            var atomLabels = atoms.Keys.Reverse().ToDictionary(key => key, _ => Label());
            var invalid = tuples.Where(item => item.Value.Choice is not null).ToDictionary(item => item.Key, _ => Label());
            owner.EmitTupleArityDispatch(failure, tuples.Keys.Select(size => (size, labels[size].Start)).ToArray(), typeFailure: nonTuple);
            foreach (var (size, arm) in tuples.Reverse())
            {
                Mark(labels[size].Start);
                owner.EmitTuplePart(0, 0, function.Arity);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, function.Arity);
                owner.LiteralOperand(arm.Tag);
                arm.Emit(labels[size].Other, invalid.GetValueOrDefault(size));
            }

            Mark(nonTuple);
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, atoms.Count * 2);
            foreach (var key in atoms.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, atomLabels[key]);
            }

            foreach (var (key, emit) in atoms.Reverse())
            {
                Mark(atomLabels[key]);
                emit(0, 0);
            }

            foreach (var (size, label) in invalid)
            {
                EmitBooleanCaseFailure(label, CaseSourceLocation(tuples[size].Choice!));
            }

            return true;
        }

        private Action<int, int>? PlanStateQuery(
            Expr body,
            string state,
            Dictionary<string, int> args,
            Dictionary<string, int> fields,
            int live
        )
        {
            if (body is not Expr.Tuple
                {
                    Items: [Expr.Literal reply,
                Expr.Call { Arguments: [Expr.Variable key, Expr.Variable collection] } query, Expr.Variable kept]
                }
                || kept.Name != state || !args.TryGetValue(key.Name, out int keyIndex) || !fields.TryGetValue(collection.Name, out int index)
                || !TryResolveOrdinaryCallTarget(query, out var module))
            {
                return null;
            }

            return (_, _) =>
            {
                EmitFrameAllocation(live, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    live - 1,
                    YRegisterTag,
                    0
                );
                owner.EmitTuplePart(live - 1, index, 1);
                owner.EmitTuplePart(0, keyIndex, 0);
                owner.EmitCallLine(query, location);
                Call(module, query.Function, 2);
                EmitStateReply(
                    reply.Value,
                    1,
                    4,
                    false
                );
            };
        }

        private Action<int, int>? PlanStateRead(
            Expr body,
            string state,
            Dictionary<string, int> fields,
            HashSet<string> bound,
            Atom record,
            int width,
            int live
        )
        {
            if (body is Expr.Tuple
                {
                    Items: [Expr.Literal tag, Expr.Literal status,
                    Expr.Call { Arguments: [Expr.Variable field] } read, Expr.Variable kept]
                }
                && kept.Name == state && fields.TryGetValue(field.Name, out int fieldIndex)
                && TryResolveOrdinaryCallTarget(read, out var module))
            {
                return (_, _) =>
                {
                    EmitFrameAllocation(live, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        live - 1,
                        YRegisterTag,
                        0
                    );
                    owner.EmitTuplePart(live - 1, fieldIndex, 0);
                    owner.EmitCallLine(read, location);
                    Call(module, read.Function, 1);
                    owner.Op(TestHeap, BeamWire.UnsignedTag, 5);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.EmitTupleHeader(XRegisterTag, 4);
                    owner.LiteralOperand(tag.Value);
                    owner.LiteralOperand(status.Value);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                };
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable output, Pattern.Variable data] },
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Call { Arguments: [Expr.Variable source] } extract, var left, var right]
                        } partition
                    },
                    Expr.Tuple
                    {
                        Items: [Expr.Literal reply, Expr.Variable value, Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable input] } build } change]
                        } update]
                    }
                ]
                }
                || !DistinctBindings(output, data) || bound.Contains(output.Name) || bound.Contains(data.Name)
                || output.Name == state || data.Name == state || value.Name != output.Name || input.Name != data.Name
                || !fields.TryGetValue(source.Name, out int index) || target.Name != state || update.Name != record.Name || update.Arity != width
                || !TryResolveOrdinaryCallTarget(extract, out var extractModule) || !TryResolveOrdinaryCallTarget(build, out var buildModule)
                || !AttributeLiteral.TryNormalizeConstant(left, out var initialLeft) || !AttributeLiteral.TryNormalizeConstant(right, out var initialRight)
                || !entries.ContainsKey((partition.Function, 3))
                || !owner.ReturnsRecursivePair(partition.Function, partition.Arguments.Count))
            {
                return null;
            }

            // Every normal exit from the recursive worker constructs a pair.
            return (_, _) =>
            {
                EmitFrameAllocation(live, 2);
                EmitFrameInitialization(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    live - 1,
                    YRegisterTag,
                    1
                );
                owner.EmitTuplePart(live - 1, index, 0);
                owner.EmitCallLine(extract, location);
                Call(extractModule, extract.Function, 1);
                owner.EmitConstant(initialRight, 2);
                owner.EmitConstant(initialLeft, 1);
                owner.EmitCallLine(partition, CallLocation(extract, location));
                Call(null, partition.Function, 3);
                SaveRequestField(0, 0, 0);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitCallLine(build, CallLocation(partition, location));
                Call(buildModule, build.Function, 1);
                owner.Op(TestHeap, BeamWire.UnsignedTag, width + 1 + 4);
                owner.Operand(BeamWire.UnsignedTag, 1);
                EmitOwnedRecordUpdate(
                    width,
                    YRegisterTag,
                    1,
                    0,
                    [(change.Index, XRegisterTag, 0, null)]
                );
                EmitStateReply(
                    reply.Value,
                    2,
                    0,
                    true
                );
            };
        }

        private void SaveRequestField(int source, int index, int slot)
        {
            owner.Op(GetTupleElement, XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, slot);
        }

        private void EmitStateReply(
            Term reply,
            int frame,
            int heap,
            bool updated
        )
        {
            if (heap != 0)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, heap);
                owner.Operand(BeamWire.UnsignedTag, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(reply);
            owner.Operand(updated ? YRegisterTag : XRegisterTag, 0);
            owner.Operand(updated ? XRegisterTag : YRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private Action<int, int>? PlanLookupInsert(
            Expr body,
            string state,
            Dictionary<string, int> args,
            Dictionary<string, int> fields,
            HashSet<string> bound,
            Atom record,
            int width,
            int live
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable key, Expr.Variable table] } lookup,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable name, Value: Expr.Call
                                {
                                    Module: null or ErlangModuleNames.Module, Function: AutoImportNames.ListToAtom, DynamicRemote: false,
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                                        Right: Expr.Call
                                        {
                                            Module: null or ErlangModuleNames.Module, Function: AutoImportNames.IntegerToList,
                                            DynamicRemote: false, Arguments: [Expr.Variable number]
                                        } format
                                    }]
                                } convert
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable next, Value: Expr.Binary
                                { Operator: ErlangOperators.Plus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer step } } add
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable changed, Value: Expr.Call
                                { Arguments: [Expr.Variable index, Expr.Tuple { Items: [Expr.Variable id, Expr.Variable payload] }, Expr.Variable old] } insert
                            },
                                Expr.Tuple
                            {
                                Items: [Expr.Literal created, Expr.Variable returned,
                                    Expr.RecordUpdate
                                {
                                    Value: Expr.Variable target, Fields: [
                                    { Value: Expr.Variable newTable } tableField, { Value: Expr.Variable newCounter } counterField
                                    ]
                                } update]
                            }
                            ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom present },
                            Pattern.Tuple { Items: [Pattern.Variable found, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }]
                        }],
                        Body: Expr.Tuple { Items: [Expr.Literal existing, Expr.Variable result, Expr.Variable kept] }
                    }
                    ]
                } || bound.Contains(found.Name) || found.Name == VariableScopeNames.Wildcard
                || !DistinctBindings(name, next, changed) || bound.Contains(name.Name) || bound.Contains(next.Name) || bound.Contains(changed.Name)
                || found.Name != result.Name || kept.Name != state || target.Name != state || update.Name != record.Name || update.Arity != width
                || index.Name != key.Name || table.Name != old.Name || name.Name != id.Name || returned.Name != name.Name
                || newTable.Name != changed.Name || newCounter.Name != next.Name || current.Name != number.Name
                || tableField.Index >= counterField.Index || !fields.TryGetValue(table.Name, out int tableIndex)
                || !fields.TryGetValue(number.Name, out int counterIndex) || !args.TryGetValue(key.Name, out int keyIndex)
                || !args.TryGetValue(prefix.Name, out int prefixIndex) || !args.TryGetValue(payload.Name, out int payloadIndex)
                || !TryResolveOrdinaryCallTarget(lookup, out var lookupModule) || !TryResolveOrdinaryCallTarget(insert, out var insertModule)
                || !owner.ResolvesErlangBif(format) || !owner.ResolvesErlangBif(convert))
            {
                return null;
            }

            return (absent, failed) =>
            {
                // The request itself survives until its final projection.
                // Defer both the counter and the payload to the insertion path.
                EmitFrameAllocation(live, 5);
                EmitFrameInitialization(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    live - 1,
                    YRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    4
                );
                SaveRequestField(live - 1, tableIndex, 2);
                SaveRequestField(0, keyIndex, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitCallLine(lookup, location);
                Call(lookupModule, lookup.Function, 2);
                owner.Op(IsTuple, LabelTag, absent);
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsTaggedTuple, LabelTag, failed);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(present);
                owner.EmitTuplePart(0, 1, 1);
                EmitTupleShapeTest(
                    XRegisterTag,
                    1,
                    2,
                    failed
                );
                owner.Op(TestHeap, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(1, 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(existing.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 3);
                owner.EmitFrameReturn(5);

                Mark(absent);
                owner.Op(ExactEqualTest, LabelTag, failed);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(missing);
                owner.Op(GetTupleElement, YRegisterTag, 3);
                owner.Operand(BeamWire.UnsignedTag, counterIndex);
                owner.Operand(YRegisterTag, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                owner.EmitCallLine(format, CallLocation(lookup, location));
                Call(ErlangModuleNames.Module, format.Function, 1);
                owner.EmitTuplePart(
                    4,
                    prefixIndex,
                    1,
                    YRegisterTag
                );
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.EmitCallLine(convert, CallLocation(format, location));
                Call(ErlangModuleNames.Module, convert.Function, 1);
                var line = CallLocation(convert, location);
                var arithmetic = add.SourceLine == 0 ? line : new BeamSourceLocation(line.File, add.SourceLine);
                if (arithmetic != line)
                {
                    owner.EmitLine(arithmetic);
                }

                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, add.Operator, 2));
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(step);
                owner.Operand(YRegisterTag, 0);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTuplePart(
                    4,
                    payloadIndex,
                    1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    4
                );
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                owner.EmitCallLine(insert, arithmetic);
                Call(insertModule, insert.Function, 3);
                owner.Op(TestHeap, BeamWire.UnsignedTag, width + 1 + 4);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, tableField.Index + 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, counterField.Index + 1);
                owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(created.Value);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(3);
            };
        }

        private bool TryEmitConditionalFieldUpdate(FunctionDefinition function, int failure)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable key] }, AliasPattern alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable old] } test,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Pattern.Variable updated, Value: Expr.Call
                                    { Arguments: [Expr.Call { Arguments: [Expr.Variable item] } wrap, Expr.Variable prior] } combine
                                },
                                    Expr.Tuple
                                {
                                    Items: [Expr.Literal changed, Expr.RecordUpdate
                                    { Value: Expr.Variable target, Fields: [{ Value: Expr.Variable result } field] } update]
                                }
                                ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Tuple { Items: [Expr.Literal unchanged, Expr.Variable same] }
                        }
                        ]
                    } decision
                }] || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom record }, ..] } tuple
                || record.Name != update.Name || tuple.Items.Count != update.Arity || field.Index <= 0 || field.Index >= update.Arity
                || tuple.Items[field.Index] is not Pattern.Variable bound || bound.Name != old.Name || prior.Name != old.Name
                || tuple.Items.Skip(1).Where((_, i) => i + 1 != field.Index).Any(value =>
                    value is not Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard })
                || !DistinctBindings(
                    key,
                    state,
                    bound,
                    updated
                )
                || key.Name != input.Name || key.Name != item.Name || updated.Name != result.Name
                || target.Name != state.Name || same.Name != state.Name
                || !TryResolveOrdinaryCallTarget(test, out var testModule)
                || !TryResolveOrdinaryCallTarget(wrap, out var wrapModule)
                || !TryResolveOrdinaryCallTarget(combine, out var combineModule))
            {
                return false;
            }

            int keep = Label();
            int modify = Label();
            int failed = Label();
            TestInput(0, 2, tag);
            TestInput(1, update.Arity, record);
            EmitFrameAllocation(2, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                2
            );
            // Allocate from the end in order of last use. The unchanged
            // branch only needs the state. On update both fields expire
            // in order and can be trimmed without copying the state.
            SaveField(1, field.Index, 1);
            SaveField(0, 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(test, location);
            Call(testModule, test.Function, 2);
            owner.EmitAtomSelection(
                0,
                failed,
                ErlangBooleanAtoms.False,
                modify,
                ErlangBooleanAtoms.True,
                keep
            );
            Mark(keep);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(unchanged.Value);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            Mark(modify);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            TrimConsumedInput(2);
            owner.EmitCallLine(wrap, CallLocation(test, location));
            Call(wrapModule, wrap.Function, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            TrimConsumedInput(1);
            owner.EmitCallLine(combine, CallLocation(wrap, location));
            Call(combineModule, combine.Function, 2);
            owner.Op(TestHeap, BeamWire.UnsignedTag, update.Arity + 1 + 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(field.Index, XRegisterTag, 0, null)]
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(changed.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(failed, CaseSourceLocation(decision));

            return true;

            void TestInput(int register, int arity, Atom expected)
            {
                owner.Op(IsTaggedTuple, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, arity);
                owner.LiteralOperand(expected);
            }

            void SaveField(int register, int index, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, slot);
            }
        }

        private bool TryEmitWrappedCheckedRecordUpdate(Expr.Tuple tuple)
        {
            if (tuple.Items.Count < 2 || tuple.Items[^1] is not Expr.RecordUpdate update
                || update.Fields.Count == 0
                || CheckedRecordSlot(update.Value, update.Name, update.Arity) is null)
            {
                return false;
            }

            var prefix = new Term[tuple.Items.Count - 1];
            for (int index = 0; index < prefix.Length; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(tuple.Items[index], out prefix[index]))
                {
                    return false;
                }
            }

            EmitCheckedRecordUpdate(update, prefix);

            return true;
        }

        private void EmitCheckedRecordUpdate(Expr.RecordUpdate update, Term[]? tuplePrefix = null)
        {
            int operandBase = nextSlot;
            Expr? lastValue = update.Fields.Count == 0 ? null : update.Fields[^1].Value;
            bool nestedReplacement = tuplePrefix is not null && !owner.ModuleOptimizationDisabled
                && owner.SsaTypeInferenceEnabled && lastValue is Expr.RecordUpdate nested
                // Emitting the inner update checks a saved source before it returns the resulting tuple.
                && SavedRecordSlot(nested.Value) is not null;
            bool registerReplacement = tuplePrefix is not null && (lastValue is Expr.Call || nestedReplacement);
            int?[] values = new int?[update.Fields.Count];
            for (int index = 0; index < values.Length; index++)
            {
                if (registerReplacement && index == values.Length - 1)
                {
                    Expression(update.Fields[index].Value);
                }
                else
                {
                    values[index] = GuardSlot(update.Fields[index].Value, null);
                }
            }
            var source = ReadRecordUpdateSource(update);
            int? checkedSlot = CheckedRecordSlot(update.Value, update.Name, update.Arity);
            int? sourceSlot = checkedSlot ?? SavedRecordSlot(update.Value);

            var fields = update.Fields
                .Select((field, index) => (Field: field, Slot: values[index], Equal: ReadRecordFieldEquality(source, field)))
                .Where(entry => entry.Equal != true)
                .OrderBy(entry => entry.Field.Index)
                .ToArray();
            if (sourceSlot is null)
            {
                Expression(update.Value);
            }

            if (source is null && checkedSlot is null)
            {
                EmitCheckedRecord(
                    update.Name,
                    update.Arity,
                    sourceSlot,
                    new(update.FailureSourceFile, update.FailureSourceLine)
                );
            }

            if (fields.Length != 0)
            {
                string hint = fields.Length == 1 && fields[0].Equal != false && update.Arity < RecordUpdateArityLimit
                    && !PrefersCopyRecordOperand(fields[0].Field)
                    ? "reuse"
                    : "copy";
                owner.Op(TestHeap, BeamWire.UnsignedTag, update.Arity + 1 + (tuplePrefix is null ? 0 : tuplePrefix.Length + 2));
                owner.Operand(
                    BeamWire.UnsignedTag,
                    Math.Max(sourceSlot.HasValue && !registerReplacement ? 0 : 1, tuplePrefix is null ? 0 : ReceiveGuardLiveRegisters)
                );
                owner.Op(UpdateRecord, AtomTag, owner.Intern(hint));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(sourceSlot ?? 0, TupleTypeBits, registerTag: sourceSlot.HasValue ? YRegisterTag : XRegisterTag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
                foreach (var entry in fields)
                {
                    owner.Operand(BeamWire.UnsignedTag, entry.Field.Index + 1);
                    if (nestedReplacement && ReferenceEquals(entry.Field, update.Fields[^1]))
                    {
                        owner.EmitTypedRegister(0, TupleTypeBits);
                    }
                    else if (registerReplacement && ReferenceEquals(entry.Field, update.Fields[^1]))
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        GuardOperand(entry.Field.Value, entry.Slot);
                    }
                }
            }
            else if (sourceSlot is int slot)
            {
                Load(slot);
            }

            if (tuplePrefix is not null)
            {
                EmitRecordUpdateWrapper(tuplePrefix);
            }

            ReleaseOperandSlots(operandBase);
        }

        private void EmitRecordUpdateWrapper(Term[] prefix)
        {
            owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1);
            foreach (Term item in prefix)
            {
                owner.LiteralOperand(item);
            }

            owner.Operand(XRegisterTag, 0);
        }


        private static IReadOnlyList<Expr>? ReadRecordUpdateSource(Expr.RecordUpdate update)
        {
            var items = update.Value switch
            {
                Expr.RecordConstruction record => RecordExpressions.Create(record).Items,
                Expr.Tuple tuple => tuple.Items,
                Expr.Literal { Value: TupleTerm tuple } => tuple.Items.Select(item => (Expr)new Expr.Literal(item)).ToArray(),
                _ => null
            };

            return items?.Count == update.Arity && items[0] is Expr.Literal { Value: Atom tag } && tag.Name == update.Name
                ? items
                : null;
        }

        private static bool? ReadRecordFieldEquality(IReadOnlyList<Expr>? source, RecordUpdateField field)
        {
            if (source is null)
            {
                return null;
            }

            Expr original = source[field.Index];
            if (original is Expr.Variable originalName && field.Value is Expr.Variable replacementName
                && originalName.Name == replacementName.Name)
            {
                return true;
            }

            return AttributeLiteral.TryNormalizeConstant(original, out Term oldValue)
                && AttributeLiteral.TryNormalizeConstant(field.Value, out Term newValue)
                ? oldValue.Equals(newValue)
                : null;
        }
    }
}
