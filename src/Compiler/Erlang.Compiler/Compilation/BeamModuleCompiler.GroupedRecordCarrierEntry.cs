using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDeferredRecordFields(
            Clause clause,
            int input,
            int failure,
            List<(int Label, BeamSourceLocation? Location)> cold
        )
        {
            if (input != 0 || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || owner.receiveScratchRegisters is not null || clause.Guard is not null
                || clause.Patterns is not [Pattern.Tuple request, AliasPattern alias]
                || !ReadVariableTupleShape(request, out var tag)
                || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Pattern.Tuple record || !HasTupleTag(record, out var recordTag))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < request.Items.Count; i++)
            {
                if (request.Items[i] is not Pattern.Variable variable)
                {
                    return false;
                }

                if (variable.Name != VariableScopeNames.Wildcard)
                {
                    if (!names.Add(variable.Name))
                    {
                        return false;
                    }

                    fields.Add(variable.Name, i);
                }
            }

            if (state.Name == VariableScopeNames.Wildcard || !names.Add(state.Name))
            {
                return false;
            }

            var plan = clause.Body switch
            {
                Expr.Sequence sequence => PlanRetainedRecordConstruction(
                    sequence,
                    state.Name,
                    record,
                    recordTag,
                    fields,
                    names,
                    cold
                ),
                Expr.Case decision => PlanNestedRecordFold(
                    decision,
                    state.Name,
                    record,
                    recordTag,
                    fields,
                    names
                ),
                _ => null
            };
            if (plan is null)
            {
                return false;
            }

            owner.EmitTuplePart(0, 0, 2);
            if (plan.Value.EarlyField is int early)
            {
                owner.EmitTuplePart(0, early, 3);
            }

            owner.EmitAtomTest(2, tag.Name, failure);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                recordTag,
                record.Items.Count
            );
            plan.Value.Emit(failure);

            return true;
        }

        private void EmitStackRecordUpdate(
            int width,
            int slot,
            bool reuse,
            params (int Field, int Tag, int Register, int Type)[] changes
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(reuse ? "reuse" : "copy"));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTypedRegister(slot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, changes.Length * 2);
            foreach (var (field, tag, register, type) in changes)
            {
                owner.Operand(BeamWire.UnsignedTag, field + 1);
                if (type == 0)
                {
                    owner.Operand(tag, register);
                }
                else
                {
                    owner.EmitTypedRegister(register, type, registerTag: tag);
                }
            }
        }

        private void EmitRecordCons(int tag, int tail)
        {
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(tag, tail);
            owner.Operand(XRegisterTag, 0);
        }

        private static bool BindOnce(HashSet<string> names, params Pattern.Variable[] variables) =>
            variables.All(variable => variable.Name != VariableScopeNames.Wildcard && names.Add(variable.Name));

        private static bool HasOnlyRecordBindings(Pattern.Tuple tuple, params int[] indexes) =>
            tuple.Items.Skip(1).Select((field, i) => indexes.Contains(i + 1)
                || field is Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any).All(valid => valid);

        private (int? EarlyField, Action<int> Emit)? PlanRetainedRecordConstruction(
            Expr.Sequence sequence,
            string state,
            Pattern.Tuple record,
            Atom recordTag,
            Dictionary<string, int> fields,
            HashSet<string> names,
            List<(int Label, BeamSourceLocation? Location)> cold
        )
        {
            if (sequence.Items is not [
                    Expr.Match { Pattern: Pattern.Tuple { Items: [Pattern.Variable index, Pattern.Variable counters] }, Value: Expr.Case counter },
                    Expr.Match { Pattern: Pattern.Variable normalized, Value: Expr.Case normalize },
                    Expr.Match { Pattern: Pattern.Variable name, Value: Expr.Call { Arguments: [Expr.Variable input] } convert },
                    Expr.Match { Pattern: Pattern.Variable expanded, Value: Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right] } combine },
                    Expr.Match { Pattern: Pattern.Variable selected, Value: Expr.Case lookup },
                    Expr.Match
                {
                    Pattern: Pattern.Variable filtered, Value: Expr.Call
                    { Arguments: [Expr.Fun { SelfName: null } predicate, Expr.Variable all] } filter
                },
                    Expr.Match { Pattern: Pattern.Variable pair, Value: Expr.RecordConstruction { Wildcard: null } pairRecord },
                    Expr.Match
                {
                    Pattern: Pattern.Variable linked, Value: Expr.List
                    { Items: [Expr.Tuple { Items: [Expr.Variable label, Expr.Variable position] }], Tail: Expr.Variable path }
                },
                    Expr.Match
                {
                    Pattern: Pattern.Variable result, Value: Expr.Call
                    { Arguments: [Expr.Variable payload, Expr.Variable retained, Expr.Variable info, Expr.Variable list] } build
                },
                    Expr.RecordUpdate
                {
                    Value: Expr.Variable target, Fields: [
                    { Value: Expr.Variable newPath } first, { Value: Expr.Variable newCounters } second,
                    { Value: Expr.List { Items: [Expr.RecordConstruction { Wildcard: null } row], Tail: Expr.Variable tail } } last
                    ]
                } update
                ]
                || target.Name != state || update.Name != recordTag.Name || update.Arity != record.Items.Count
                || first.Index >= second.Index || second.Index >= last.Index
                || newPath.Name != linked.Name || newCounters.Name != counters.Name
                || !fields.TryGetValue(input.Name, out int normalizeField) || !fields.TryGetValue(left.Name, out int leftField)
                || !fields.TryGetValue(right.Name, out int rightField) || !fields.TryGetValue(payload.Name, out int finalField)
                || label.Name != name.Name || position.Name != index.Name || retained.Name != right.Name
                || info.Name != pair.Name || list.Name != linked.Name || pairRecord.Definition.Fields.Count != 2
                || !TryResolveOrdinaryCallTarget(convert, out var convertModule) || !TryResolveOrdinaryCallTarget(combine, out var combineModule)
                || !TryResolveOrdinaryCallTarget(filter, out var filterModule) || !TryResolveOrdinaryCallTarget(build, out var buildModule)
                || predicate.Clauses.Any(c => c.Guard is not null || c.Body is not Expr.Literal
                    || c.Patterns.SelectMany(LocalFunctionEntries.PatternExpressions).Any())
                || counter is not
                {
                    Value: Expr.Variable stack,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.List { Items: [], Tail: null }], Body: Expr.Tuple { Items: [Expr.Literal seed, var singleton] } },
                    {
                        Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                        Body: Expr.Tuple
                        {
                            Items: [Expr.Variable current, Expr.List
                            {
                                Items: [Expr.Literal start,
                              Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable number, Right: Expr.Literal { Value: Integer step } } increment],
                                Tail: Expr.Variable previous
                            }]
                        }
                    }
                    ]
                } || head.Name != current.Name || number.Name != head.Name || rest.Name != previous.Name
                || !AttributeLiteral.TryNormalizeConstant(singleton, out var initial) || initial is not Cons
                || normalize is not
                {
                    Value: Expr.Variable subject,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.List { Items: [], Tail: null },
                            Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                        }], Body: var defaultValue
                    },
                    { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable original }
                    ]
                } || subject.Name != input.Name || other.Name != original.Name
                || !AttributeLiteral.TryNormalizeConstant(defaultValue, out var fallback)
                || lookup is not
                {
                    Value: Expr.Call
                    {
                        Module: "lists", Function: "keyfind", DynamicRemote: false,
                        Arguments: [var key, Expr.Literal { Value: Integer keyPosition }, Expr.Variable values]
                    } find,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var missing },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable found] }],
                        Body: Expr.Variable returned
                    }
                    ]
                } || !AttributeLiteral.TryNormalizeConstant(key, out var keyValue)
                || !AttributeLiteral.TryNormalizeConstant(missing, out var absent) || found.Name != returned.Name || all.Name != values.Name)
            {
                return null;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < record.Items.Count; i++)
            {
                if (record.Items[i] is not Pattern.Variable variable)
                {
                    return null;
                }

                if (variable.Name != VariableScopeNames.Wildcard)
                {
                    if (!names.Add(variable.Name))
                    {
                        return null;
                    }

                    slots.Add(variable.Name, i);
                }
            }

            if (!slots.TryGetValue(stack.Name, out int stackField) || !slots.TryGetValue(all.Name, out int sourceField)
                || !slots.TryGetValue(path.Name, out int pathField) || !slots.TryGetValue(tail.Name, out int tailField)
                || !BindOnce(
                    names,
                    head,
                    rest,
                    index,
                    counters,
                    other,
                    normalized,
                    name,
                    expanded,
                    found,
                    selected,
                    filtered,
                    pair,
                    linked,
                    result
                )
                || ClosureCaptures.Capture(predicate, names.ToDictionary(n => n, _ => (Term)Nil.Value)).Count != 0)
            {
                return null;
            }

            // Resolve defaults in declaration order. A single call supplies
            // the final computed field. Other expressions must be available
            // without further effects or failures.
            var sources = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [name.Name] = 2,
                [expanded.Name] = 0,
                [normalized.Name] = 4,
                [pair.Name] = 3,
                [path.Name] = 1,
                [index.Name] = 6
            };
            var operands = new List<(int Slot, Term? Constant)>();
            Expr.Call? finish = null;
            foreach (var field in row.Definition.Fields)
            {
                var value = row.Fields.FirstOrDefault(f => f.Name == field.Name)?.Value ?? field.Value;
                if (value is Expr.Variable variable && sources.TryGetValue(variable.Name, out int slot))
                {
                    operands.Add((slot, null));
                }
                else if (value is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable computed] } call
                    && computed.Name == result.Name && finish is null)
                {
                    finish = call;
                    operands.Add((-1, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(value, out var literal))
                {
                    operands.Add((-1, literal));
                }
                else
                {
                    return null;
                }
            }

            var pairValues = pairRecord.Definition.Fields.Select(field =>
                pairRecord.Fields.FirstOrDefault(f => f.Name == field.Name)?.Value ?? field.Value).ToArray();
            if (pairValues is not [Expr.Variable x, Expr.Variable y] || x.Name != selected.Name || y.Name != filtered.Name
                || finish is null || !TryResolveOrdinaryCallTarget(finish, out var finishModule))
            {
                return null;
            }

            return (null, _ =>
            {
                // Keep the two products as GC roots. Project at the first
                // consumer, in the block that dominates every subsequent use.
                int empty = Label();
                int counted = Label();
                int identity = Label();
                int ready = Label();
                int absentKey = Label();
                int joined = Label();
                int badLookup = Label();
                int badStack = Label();
                cold.Add((badLookup, CaseSourceLocation(lookup)));
                cold.Add((badStack, CaseSourceLocation(counter)));
                EmitFrameAllocation(2, 11);
                EmitFrameInitialization(0, 9);
                Save(1, 9);
                Save(0, 10);
                owner.EmitTuplePart(1, stackField, 0);
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                if (increment.SourceLine != 0)
                {
                    owner.EmitLine(new BeamSourceLocation(location.File, increment.SourceLine));
                }

                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(step);
                owner.Operand(XRegisterTag, 2);
                Heap(2 * ConsHeapWords, 3);
                owner.Op(PutList, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(start.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                Save(0, 7);
                Save(1, 8);
                JumpTo(counted);
                Mark(empty);
                owner.EmitNilTest(XRegisterTag, 0, badStack);
                owner.EmitConstant(initial, 7, YRegisterTag);
                owner.EmitConstant(seed.Value, 8, YRegisterTag);
                Mark(counted);
                owner.EmitTuplePart(
                    10,
                    normalizeField,
                    0,
                    YRegisterTag
                );
                EmitTupleShapeTest(
                    XRegisterTag,
                    0,
                    2,
                    identity
                );
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitNilTest(XRegisterTag, 1, identity);
                owner.EmitConstant(fallback, 6, YRegisterTag);
                JumpTo(ready);
                Mark(identity);
                Save(0, 6);
                Mark(ready);
                var at = location;
                Invoke(convert, convertModule);
                owner.EmitTuplePart(
                    10,
                    leftField,
                    1,
                    YRegisterTag
                );
                Project(10, rightField, 5);
                Save(0, 4);
                Restore(5, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                Invoke(combine, combineModule);
                Project(9, sourceField, 3);
                Save(0, 2);
                Restore(3, 2);
                owner.EmitConstant(keyPosition, 1);
                owner.EmitConstant(keyValue, 0);
                Invoke(find, find.Module);
                owner.Op(IsTuple, LabelTag, absentKey);
                owner.EmitTypedRegister(0, LocalAtomOrTupleType);
                owner.Op(TestArity, LabelTag, badLookup);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 1, 0);
                Save(0, 1);
                JumpTo(joined);
                Mark(absentKey);
                owner.EmitConstant(absent, 1, YRegisterTag);
                Mark(joined);
                EmitGeneralClosure(predicate);
                Restore(3, 1);
                EmitFrameInitialization(3, 4);
                Invoke(filter, filterModule);

                // The source field is dead. Reuse its slot for the spine,
                // and build both retained arguments in their final homes.
                Heap(4 + 3 + ConsHeapWords, 1);
                Project(9, pathField, 3);
                owner.EmitTupleHeader(YRegisterTag, 3, 1);
                owner.LiteralOperand(Term.A(pairRecord.Definition.Name));
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 4);
                owner.Operand(YRegisterTag, 8);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(
                    10,
                    finalField,
                    0,
                    YRegisterTag
                );
                Restore(0, 3);
                Restore(1, 2);
                Restore(5, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    10
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    5
                );
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 9);
                Invoke(build, buildModule);
                Invoke(finish, finishModule);
                Heap(operands.Count + 2 + ConsHeapWords + update.Arity + 1, 1);
                owner.EmitTuplePart(
                    7,
                    tailField,
                    1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, operands.Count + 1);
                owner.LiteralOperand(Term.A(row.Definition.Name));
                foreach (var (slot, literal) in operands)
                {
                    if (literal is not null)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(slot < 0 ? XRegisterTag : YRegisterTag, Math.Max(slot, 0));
                    }
                }

                EmitRecordCons(XRegisterTag, 1);
                EmitStackRecordUpdate(
                    update.Arity,
                    7,
                    false,
                    (first.Index, YRegisterTag, 8, ConsTypeBits),
                    (second.Index, YRegisterTag, 5, ConsTypeBits),
                    (last.Index, XRegisterTag, 0, ConsTypeBits)
                );
                owner.EmitFrameReturn(9);

                void Save(int register, int slot) => owner.MoveRegister(
                    XRegisterTag,
                    register,
                    YRegisterTag,
                    slot
                );

                void Restore(int slot, int register) => owner.MoveRegister(
                    YRegisterTag,
                    slot,
                    XRegisterTag,
                    register
                );

                void Project(int source, int field, int destination)
                {
                    owner.Op(GetTupleElement, YRegisterTag, source);
                    owner.Operand(BeamWire.UnsignedTag, field);
                    owner.Operand(YRegisterTag, destination);
                }

                void Invoke(Expr.Call call, string? module)
                {
                    owner.EmitCallLine(call, at);
                    Call(module, call.Function, call.Arguments.Count);
                    at = CallLocation(call, at);
                }

                void Heap(int words, int live)
                {
                    owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                    owner.Operand(BeamWire.UnsignedTag, live);
                }
            }
            );
        }

        private (int? EarlyField, Action<int> Emit)? PlanNestedRecordFold(
            Expr.Case decision,
            string state,
            Pattern.Tuple record,
            Atom recordTag,
            Dictionary<string, int> fields,
            HashSet<string> names
        )
        {
            if (decision is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable argument] } inspect,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Variable expected], Body: Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [
                            { Value: Expr.Variable firstTail } first, { Value: Expr.Variable secondTail } second,
                            {
                                Value: Expr.List
                                {
                                    Items: [Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable parent, Fields: [
                                        {
                                            Value: Expr.List
                                            {
                                                Items: [Expr.RecordUpdate
                                                {
                                                    Value: Expr.Variable child, Fields: [
                                                    { Value: Expr.Call { Module: "lists", Function: "reverse", DynamicRemote: false, Arguments: [Expr.Variable contents] } reverse } inner
                                    ]
                                                } childUpdate], Tail: Expr.Variable previous
                                            }
                                        } outer
                                ]
                                    } parentUpdate], Tail: Expr.Variable remainder
                                }
                            } stack
                            ]
                        } update
                    },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Throw,
                            Arguments: [Expr.Tuple
                            {
                                Items: [Expr.Literal reason, Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable context, Right: Expr.Binary
                                        { Operator: ErlangOperators.Append, Left: Expr.Literal separator, Right: Expr.RecordAccess { Value: Expr.Variable actual } access }
                                    }
                                }]
                            }]
                        } error
                    }
                    ]
                } || !TryResolveOrdinaryCallTarget(inspect, out var module) || !owner.ResolvesErlangBif(error)
                || !fields.TryGetValue(argument.Name, out int selector) || !fields.TryGetValue(context.Name, out int diagnostic)
                || target.Name != state || recordTag.Name != update.Name || update.Arity != record.Items.Count
                || first.Index >= second.Index || second.Index >= stack.Index || !HasOnlyRecordBindings(
                    record,
                    first.Index,
                    second.Index,
                    stack.Index
                )
                || record.Items[first.Index] is not Pattern.List { Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Tail: Pattern.Variable a }
                || record.Items[second.Index] is not Pattern.List { Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Tail: Pattern.Variable b }
                || record.Items[stack.Index] is not Pattern.List { Items: [AliasPattern top, AliasPattern below], Tail: Pattern.Variable tail }
                || a.Name != firstTail.Name || b.Name != secondTail.Name || tail.Name != remainder.Name
                || !TryReadPatternAlias(top, out var active, out var topShape) || !TryReadPatternAlias(below, out var next, out var belowShape)
                || topShape is not Pattern.Tuple childTuple || !HasTupleTag(childTuple, out var childTag)
                || belowShape is not Pattern.Tuple parentTuple || !HasTupleTag(parentTuple, out var parentTag)
                || active.Name != child.Name || actual.Name != child.Name || next.Name != parent.Name
                || childUpdate.Name != childTag.Name || childUpdate.Arity != childTuple.Items.Count
                || parentUpdate.Name != parentTag.Name || parentUpdate.Arity != parentTuple.Items.Count
                || access.Name != childTag.Name || access.Arity != childUpdate.Arity
                || !HasOnlyRecordBindings(childTuple, access.Index, inner.Index) || !HasOnlyRecordBindings(parentTuple, outer.Index)
                || childTuple.Items[access.Index] is not Pattern.Variable key || key.Name != expected.Name
                || childTuple.Items[inner.Index] is not Pattern.Variable value || contents.Name != value.Name
                || parentTuple.Items[outer.Index] is not Pattern.Variable list || previous.Name != list.Name
                || !BindOnce(
                    names,
                    a,
                    b,
                    tail,
                    active,
                    next,
                    key,
                    value,
                    list
                ))
            {
                return null;
            }

            return (diagnostic, failure =>
            {
                // A failed pattern still needs both incoming arguments. The
                // frame begins only after both list prefixes and record tags.
                ReadSpine(first.Index, 2);
                owner.EmitTuplePart(1, second.Index, 4);
                DropHead(2);
                owner.EmitNonemptyList(4, failure);
                owner.EmitTuplePart(1, stack.Index, 5);
                DropHead(4);
                TakeRecord(6, childTag, childUpdate.Arity);
                TakeRecord(7, parentTag, parentUpdate.Arity);
                EmitFrameAllocation(8, 7);
                int[] saved = [7, 5, 6, 4, 2, 3, 1];
                for (int i = 0; i < saved.Length; i++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        saved[i],
                        YRegisterTag,
                        i
                    );
                }

                owner.EmitTuplePart(0, selector, 0);
                owner.EmitCallLine(inspect, location);
                Call(module, inspect.Function, 1);
                owner.EmitTuplePart(
                    2,
                    access.Index,
                    1,
                    YRegisterTag
                );
                int mismatch = Label();
                owner.Op(ExactEqualTest, LabelTag, mismatch);
                if (ReadResultType(inspect, []) == AtomTypeBits)
                {
                    owner.EmitTypedRegister(0, AtomTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 1);
                owner.EmitTuplePart(
                    2,
                    inner.Index,
                    0,
                    YRegisterTag
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    5
                );
                TrimConsumedInput(6);
                owner.EmitCallLine(reverse, CallLocation(inspect, location));
                Call(reverse.Module, reverse.Function, 1);
                int words = childUpdate.Arity + parentUpdate.Arity + update.Arity + 3 + 2 * ConsHeapWords;
                owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                owner.Operand(BeamWire.UnsignedTag, 1);
                EmitStackRecordUpdate(
                    childUpdate.Arity,
                    1,
                    true,
                    (inner.Index, XRegisterTag, 0, ProperListTypeBits)
                );
                owner.EmitTuplePart(
                    4,
                    outer.Index,
                    1,
                    YRegisterTag
                );
                EmitRecordCons(XRegisterTag, 1);
                EmitStackRecordUpdate(
                    parentUpdate.Arity,
                    4,
                    false,
                    (outer.Index, XRegisterTag, 0, ConsTypeBits)
                );
                EmitRecordCons(YRegisterTag, 0);
                EmitStackRecordUpdate(
                    update.Arity,
                    5,
                    false,
                    (first.Index, YRegisterTag, 3, 0),
                    (second.Index, YRegisterTag, 2, 0),
                    (stack.Index, XRegisterTag, 0, ConsTypeBits)
                );
                owner.EmitFrameReturn(6);

                // Only the diagnostic field survives the first append.
                Mark(mismatch);
                owner.MoveRegister(
                    YRegisterTag,
                    5,
                    YRegisterTag,
                    6
                );
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 6);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitConstant(separator.Value, 0);
                owner.EmitCallLine(error, CallLocation(inspect, location));
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                TrimConsumedInput(0);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(prefix.Value, 0);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, error.Function, 1));
                owner.Operand(BeamWire.UnsignedTag, 0);

                void ReadSpine(int field, int dest)
                {
                    owner.EmitTuplePart(1, field, dest);
                    owner.EmitNonemptyList(dest, failure);
                }

                void DropHead(int register)
                {
                    owner.Op(GetTail, XRegisterTag, register);
                    owner.Operand(XRegisterTag, register);
                }

                void TakeRecord(int dest, Atom tag, int width)
                {
                    owner.EmitNonemptyList(5, failure);
                    owner.EmitListParts(
                        5,
                        XRegisterTag,
                        dest,
                        XRegisterTag,
                        5
                    );
                    owner.EmitRecordTest(
                        failure,
                        XRegisterTag,
                        dest,
                        tag,
                        width
                    );
                }
            }
            );
        }

        private bool TryEmitGroupedRecordCarrierEntry(
            Clause clause,
            int input,
            int failure,
            int baseSlot
        )
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || owner.receiveScratchRegisters is not null || input != 0 || clause.Guard is not null
                || clause.Patterns is not [Pattern.Tuple eventShape, var carrier]
                || !ReadVariableTupleShape(eventShape, out Atom eventTag)
                || EntryShape(carrier) is not Pattern.Tuple carrierShape || !HasTupleTag(carrierShape, out _)
                || carrierShape.Items.Skip(1).Any(field => field is not
                    (Erlang.Pattern.Variable or Erlang.Pattern.Any
                    or Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable }))
                || LocalFunctionEntries.Walk(clause.Body).Any(expression =>
                    expression is Expr.Try or Expr.Receive or Expr.Catch or Expr.Maybe or Expr.Fun))
            {
                return false;
            }

            // The surrounding group owns the event arity. Check its remaining
            // tag in X before the ordinary entry planner checks the state shape.
            var context = new SharedNestedEntryContext(
                null,
                null,
                failure,
                CheckedListPrefixInput: 1
            );
            HashSet<int> checkedEventArity = [];
            if (!TryEmitPlannedTupleEntry(
                clause,
                failure,
                checkedRootFields: checkedEventArity,
                validateOnly: true,
                sharedEntry: context
            ))
            {
                return false;
            }

            owner.EmitTuplePart(0, 0, clause.Patterns.Count);
            owner.EmitAtomTest(clause.Patterns.Count, eventTag.Name, failure);

            int savedSlot = nextSlot;
            var incoming = variables;
            nextSlot = baseSlot;
            bool emitted = TryEmitPlannedTupleEntry(
                clause,
                failure,
                checkedRootFields: checkedEventArity,
                sharedEntry: context
            );
            nextSlot = savedSlot;
            variables = incoming;

            return emitted;
        }

        private bool TryEmitCheckedPeerTagGroup(
            IReadOnlyList<Clause> clauses,
            int input,
            int failure,
            Clause? fallback,
            Dictionary<int, int> frames,
            ref int nextFrameKey
        )
        {
            if (input != 0 || clauses.Count < 2 || !owner.SsaTypeInferenceEnabled
                || owner.ModuleOptimizationDisabled || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            const int payloadField = 1;
            bool carryPayload = CanCarryCheckedPeerPayload(clauses, fallback);
            var context = new SharedNestedEntryContext(
                null,
                null,
                failure,
                CheckedListPrefixInput: 1,
                MatchRepeatedRootFields: true,
                CarriedRootField: carryPayload ? (payloadField, input) : null
            );
            HashSet<int> checkedEventArity = [];
            var order = Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true));
            var members = new SortedDictionary<Atom, Clause>(order);
            bool hasListPrefix = false;
            foreach (Clause clause in clauses)
            {
                if (clause.Guard is not null || clause.Patterns is not [Pattern.Tuple eventShape, var carrier]
                    || !ReadVariableTupleShape(eventShape, out Atom tag)
                    || carrier is not AliasPattern alias || !TryReadPatternAlias(alias, out _, out var carrierShape)
                    || carrierShape is not Pattern.Tuple tuple || !HasTupleTag(tuple, out _)
                    || tuple.Items.Skip(1).Any(field => field is not
                        (Erlang.Pattern.Variable or Erlang.Pattern.Any
                        or Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable }))
                    || !HasOwnedPeerBody(clause.Body, carrier) || !members.TryAdd(tag, clause)
                    || !TryEmitPlannedTupleEntry(
                        clause,
                        failure,
                        checkedRootFields: checkedEventArity,
                        validateOnly: true,
                        sharedEntry: context
                    ))
                {
                    return false;
                }

                hasListPrefix |= tuple.Items.Any(field => field is Erlang.Pattern.List);
            }

            if (!hasListPrefix)
            {
                return false;
            }

            // The arity edge owns the primary tuple. Once the tag is
            // available, the payload may replace the unused fallback input.
            var branches = members.Reverse().Select(member => (member.Key, member.Value, Label: Label())).ToArray();
            int selector = clauses[0].Patterns.Count;
            owner.EmitTuplePart(input, 0, selector);
            if (carryPayload)
            {
                owner.EmitTuplePart(input, payloadField, input);
            }

            EmitAritySelect(selector, branches.Length, failure);
            foreach (var (tag, _, label) in branches.Reverse())
            {
                owner.Operand(AtomTag, owner.Intern(tag.Name));
                owner.Operand(LabelTag, label);
            }

            int priorFrame = frameSize;
            int priorSlot = nextSlot;
            int functionPeak = peakSlot;
            var priorBindings = variables;
            foreach (var (_, clause, label) in branches)
            {
                int key = nextFrameKey--;
                frameSize = plannedTupleFrames?.GetValueOrDefault(key, priorFrame) ?? priorFrame;
                nextSlot = 0;
                peakSlot = 0;
                Mark(label);
                TryEmitPlannedTupleEntry(
                    clause,
                    failure,
                    checkedRootFields: checkedEventArity,
                    sharedEntry: context
                );
                frames.Add(key, peakSlot);
                functionPeak = Math.Max(functionPeak, peakSlot);
            }

            variables = priorBindings;
            frameSize = priorFrame;
            nextSlot = priorSlot;
            peakSlot = functionPeak;

            return true;
        }

        private static bool CanCarryCheckedPeerPayload(IReadOnlyList<Clause> clauses, Clause? fallback)
        {
            if (fallback is not { Guard: null, Patterns: [Erlang.Pattern.Variable discarded, Erlang.Pattern.Variable] }
                || discarded.Name != VariableScopeNames.Wildcard
                    && ReadUsedEntryParameters(fallback)?.Contains(discarded.Name) != false)
            {
                return false;
            }

            return clauses.All(clause => clause.Patterns is
                [Erlang.Pattern.Tuple
                {
                    Items: [_, Erlang.Pattern.Variable { Name: not VariableScopeNames.Wildcard } payload]
                }, var peer]
                && (Semantics.Variables(peer).Contains(payload.Name)
                    || ReadUsedEntryParameters(new Clause([payload], null, clause.Body))?.Contains(payload.Name) == true));
        }

        private static bool HasOwnedPeerBody(Expr body, Pattern peer)
        {
            var aliases = new HashSet<(string Name, string Tag, int Arity)>();
            ReadAliases(peer);

            return LocalFunctionEntries.Walk(body).All(expression => expression switch
            {
                Expr.Fun or Expr.FunctionReference or Expr.Try or Expr.Receive or Expr.Catch or Expr.Maybe
                    or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension => false,
                Expr.RecordUpdate { Value: Expr.Variable source } update =>
                    aliases.Contains((source.Name, update.Name, update.Arity)),
                Expr.RecordUpdate => false,
                _ => true
            });

            void ReadAliases(Pattern pattern)
            {
                if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var source, out var shape))
                {
                    if (shape is Pattern.Tuple tuple && HasTupleTag(tuple, out Atom tag))
                    {
                        aliases.Add((source.Name, tag.Name, tuple.Items.Count));
                    }

                    ReadAliases(shape);

                    return;
                }

                if (pattern is Erlang.Pattern.Tuple carrier)
                {
                    foreach (Pattern field in carrier.Items)
                    {
                        ReadAliases(field);
                    }
                }
                else if (pattern is Erlang.Pattern.List list)
                {
                    foreach (Pattern head in list.Items)
                    {
                        ReadAliases(head);
                    }
                }
            }
        }

        private static bool ReadVariableTupleShape(Pattern pattern, out Atom tag)
        {
            if (pattern is Pattern.Tuple tuple && HasTupleTag(tuple, out tag)
                && tuple.Items.Skip(1).All(field => field is Erlang.Pattern.Variable or Erlang.Pattern.Any))
            {
                return true;
            }

            tag = null!;

            return false;
        }
    }
}
