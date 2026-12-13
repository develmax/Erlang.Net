using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    internal static bool ProveInlineRecordShape(
        ModuleDefinition module,
        IReadOnlySet<(string Name, int Arity)> exports,
        FunctionDefinition function,
        Expr.RecordAccess access
    )
    {
        if (module.OnLoadFunction is not null)
        {
            return false;
        }

        return GeneralEmitter.ProveRecordShape(
            function,
            0,
            access.Name,
            access.Arity,
            exports,
            module.DeclaredFunctions.ToDictionary(item => (item.Name, item.Arity)),
            key => module.DeclaredNifs?.Contains(key) == true,
            _ => false
        );
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedRecordBranches(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitProjectedMembershipChain(function) || TryEmitEmptyRecordForward(function),
                2 => TryEmitProjectedRecordPipeline(function) || TryEmitRecordConsUpdates(function),
                3 => TryEmitSavedListPrefixes(function) || TryEmitMappedListEffects(function) || TryEmitRecordScans(function),
                _ => false
            };
        }

        private EntryCall? ReadProjectedMembership(
            FunctionDefinition function,
            int index,
            Pattern.Variable input,
            Expr value
        )
        {
            if (value is not Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                    Arguments: [Expr.Literal, Expr.RecordAccess { Value: Expr.Variable source } field]
                } call || input.Name != source.Name || IsWildcard(input)
                || !HasProvenRecordInput(
                    function,
                    index,
                    field.Name,
                    field.Arity
                ))
            {
                return null;
            }

            return new EntryCall(
                call,
                call.Module,
                [],
                []
            );
        }

        private void EmitProjectedMembership(EntryCall check, int source, bool saved)
        {
            int field = ((Expr.RecordAccess)check.Call.Arguments[1]).Index;
            if (saved)
            {
                EmitSavedRecordField(source, field, 1);
            }
            else
            {
                owner.EmitTuplePart(source, field, 1);
            }
            owner.EmitConstant(((Expr.Literal)check.Call.Arguments[0]).Value, 0);
        }

        private bool TryEmitProjectedMembershipChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Binary { Operator: ErlangOperators.OrElse } choice
                }] || ReadProjectedMembership(
                    function,
                    0,
                    input,
                    choice.Left
                ) is not { } first
                || ReadProjectedMembership(
                    function,
                    0,
                    input,
                    choice.Right
                ) is not { } second)
            {
                return false;
            }

            int next = Label();
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitProjectedMembership(first, 0, false);
            EmitEntryCall(first);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, next);
            owner.EmitFrameReturn(1);
            Mark(next);
            EmitProjectedMembership(second, 0, true);
            EmitPreparedFrameTail(second, CallLocation(first.Call, location), 1);

            return true;
        }

        private bool TryEmitSavedListPrefixes(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call predicate, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Call
                            {
                                Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable input } append,
                            Expr.List { Items: [Expr.Literal head], Tail: Expr.Variable tail }
                        ]
                            } action
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal other }
                ]
                    }
                }] || !DistinctBindings(left, right, state) || input.Name != left.Name || tail.Name != right.Name
                || !TryResolveOrdinaryCallTarget(action, out var module)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var literal) || literal is not Cons)
            {
                return false;
            }

            var check = ReadProjectedMembership(
                function,
                2,
                state,
                predicate
            );
            bool projected = check is not null;
            if (check is null)
            {
                if (predicate is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg] }
                    || arg.Name != state.Name || !localFunctions.TryGetValue((predicate.Function, 1), out var helper)
                    || owner.IsDeclaredNative((predicate.Function, 1)) || helper.Clauses is not [
                        {
                            Guard: null, Patterns: [Pattern.Variable variable],
                            Body: Expr.Binary { Operator: ErlangOperators.OrElse } choice
                        }] || ReadProjectedMembership(
                            helper,
                            0,
                            variable,
                            choice.Left
                        ) is null
                    || ReadProjectedMembership(
                        helper,
                        0,
                        variable,
                        choice.Right
                    ) is null)
                {
                    return false;
                }
                check = new EntryCall(
                    predicate,
                    null,
                    [],
                    []
                );
            }

            int reject = Label();
            EmitFrameAllocation(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            if (projected)
            {
                EmitProjectedMembership(check, 2, false);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 2);
            }
            EmitEntryCall(check);
            var previous = CallLocation(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
            if (AppendPrefix(new Expr.Literal(literal)) is { } items)
            {
                EmitOwnedRecordHeap((items.Count + 1) * ConsHeapWords, 0);
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(((Expr.Literal)items[i]).Value);
                    owner.Operand(i == items.Count - 1 ? YRegisterTag : XRegisterTag, i == items.Count - 1 ? 1 : 0);
                    owner.Operand(XRegisterTag, 0);
                }
            }
            else
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
                EmitFrameInitialization(1, 2);
                owner.EmitConstant(literal, 0);
                owner.EmitArithmeticLine(append.SourceLine, ref previous);
                EmitAppend();
                EmitOwnedRecordHeap(ConsHeapWords, 1);
            }
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(head.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedFrameTail(new EntryCall(
                action,
                module,
                [],
                []
            ), previous, 2);
            Mark(reject);
            owner.EmitConstant(other.Value, 0);
            owner.EmitFrameReturn(2);

            return true;
        }


        private bool TryEmitMappedListEffects(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil, var ignore, var unused]
                } empty || !IsEmptyListPattern(nil) || !IsWildcard(ignore) || !IsWildcard(unused) || !IsNilExpression(empty.Body))
            {
                return false;
            }

            var labels = new RewriteLabels(owner.nextLabel) { Failure = owner.nextLabel - 2 };
            var rows = new List<(Atom Tag, Action Body)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List
                        {
                            Items: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom tag }, Pattern.Variable a, Pattern.Variable b
                    ]
                            }], Tail: Pattern.Variable tail
                        }, Pattern.Variable carried, Pattern.Variable state
                ], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [var message, Expr.List { Items: [Expr.Variable first, Expr.Variable second], Tail: null }, Expr.Variable context] } effect,
                    Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal result, Expr.Variable kept, Expr.Variable key, Expr.Variable value
                    ]
                        }], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable rest, Expr.Variable forwarded, Expr.Variable same
                    ]
                        } next
                    }
                ]
                }
                    } || !DistinctBindings(
                        a,
                        b,
                        tail,
                        carried,
                        state
                    ) || first.Name != a.Name || second.Name != b.Name
                    || context.Name != state.Name || kept.Name != carried.Name || key.Name != a.Name || value.Name != b.Name
                    || rest.Name != tail.Name || forwarded.Name != carried.Name || same.Name != state.Name || next.Function != function.Name
                    || !TryResolveOrdinaryCallTarget(effect, out var module) || !AttributeLiteral.TryNormalizeConstant(message, out var literal))
                {
                    return false;
                }

                rows.Add((tag, () =>
                {
                    EmitFrameAllocation(7, 5, 2 * ConsHeapWords);
                    int slot = 0;
                    foreach (int register in new[] { 6, 3, 4, 2, 1 })
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            register,
                            YRegisterTag,
                            slot++
                        );
                    }
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 6), 0, 1);
                    owner.EmitConstant(literal, 0);
                    EmitEntryCall(new EntryCall(
                        effect,
                        module,
                        [],
                        []
                    ));
                    owner.EmitOrderedTailMoves([], [], [(0, 2), (1, 4), (2, 3)]);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        3
                    );
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(2, 3);
                    EmitEntryCall(new EntryCall(
                        next,
                        null,
                        [],
                        []
                    ), CallLocation(effect, location));
                    EmitOwnedRecordHeap(5 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, 4, 1);
                    owner.LiteralOperand(result.Value);
                    for (int i = 2; i >= 0; i--)
                    {
                        owner.Operand(YRegisterTag, i);
                    }
                    ReturnCons(() => owner.Operand(XRegisterTag, 1), 3);
                }
                ));
            }
            if (ReadRewriteKeys(
                labels,
                5,
                rows.GroupBy(row => row.Tag),
                group =>
                group.Length == 1 ? group[0].Body : null
            ) is not { } dispatch)
            {
                return false;
            }

            int done = labels.Reserve();
            owner.nextLabel = labels.Next;
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(IsTuple, LabelTag, labels.Failure);
            owner.Operand(XRegisterTag, 3);
            owner.Op(TestArity, LabelTag, labels.Failure);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(3, 0, 5);
            owner.EmitTuplePart(3, 1, 6);
            owner.EmitTuplePart(3, 2, 3);
            dispatch();
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, labels.Failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitProjectedRecordPipeline(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable seed, Value: Expr.RecordConstruction { Wildcard: null } initial },
                    Expr.Match { Pattern: Pattern.Variable record, Value: Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable input] } start },
                    .., Expr.RecordAccess { Value: Expr.Variable output } result
                ]
                    } sequence
                }
            ] || !DistinctBindings(
                a,
                b,
                seed,
                record
            ) || arg.Name != b.Name || input.Name != seed.Name
                || initial.Definition.Name != result.Name || initial.Definition.Fields.Count + 1 != result.Arity
                || ReadEntryConstructedArgument(RecordExpressions.Create(initial), 0, [a.Name, b.Name]) is not { } header
                || !ReturnsShape(start))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { a.Name, b.Name, seed.Name, record.Name };
            var actions = new List<(int Field, Term Prefix, EntryCall Call)>();
            var stages = new List<Expr.Call>();
            string current = record.Name;
            foreach (var step in sequence.Items.Skip(2).SkipLast(1))
            {
                if (stages.Count == 0 && step is Expr.Call
                    {
                        Arguments: [
                    var prefix, Expr.List { Items: [Expr.RecordAccess { Value: Expr.Variable source } access], Tail: null },
                    Expr.Variable context
                ]
                    } action && source.Name == current && context.Name == current && access.Name == result.Name && access.Arity == result.Arity
                    && AttributeLiteral.TryNormalizeConstant(prefix, out var constant) && TryResolveOrdinaryCallTarget(action, out var module))
                {
                    actions.Add((access.Index, constant, new EntryCall(
                        action,
                        module,
                        [],
                        []
                    )));
                }
                else if (step is Expr.Match
                {
                    Pattern: Pattern.Variable next, Value: Expr.Call { Arguments: [Expr.Variable previous] } call
                } && previous.Name == current && BindOnce(names, next) && ReturnsShape(call))
                {
                    stages.Add(call);
                    current = next.Name;
                }
                else
                {
                    return false;
                }
            }
            if (current != output.Name || stages.Count == 0 || actions.Count == 0)
            {
                return false;
            }

            EmitFrameAllocation(2, 1, header.HeapWords);
            EmitFrameInitialization(0, 1);
            EmitEntryConstruction(header);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            EmitEntryCall(new EntryCall(
                start,
                null,
                [],
                []
            ));
            var at = CallLocation(start, location);
            bool first = true;
            foreach (var (field, prefixValue, action) in actions)
            {
                EmitOwnedRecordHeap(ConsHeapWords, first ? 1 : 0);
                if (first)
                {
                    owner.EmitTuplePart(0, field, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    first = false;
                }
                else
                {
                    EmitSavedRecordField(0, field, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }
                owner.EmitConstant(prefixValue, 0);
                EmitEntryCall(action, at);
                at = CallLocation(action.Call, at);
            }
            owner.MoveToX0(YRegisterTag, 0);
            EmitRangeTrim(1, 0);
            foreach (var stage in stages)
            {
                EmitEntryCall(new EntryCall(
                    stage,
                    null,
                    [],
                    []
                ), at);
                at = CallLocation(stage, at);
            }
            owner.EmitTuplePart(0, result.Index, 0);
            owner.EmitFrameReturn(0);

            return true;

            bool ReturnsShape(Expr.Call call) =>
                call is { Module: null, DynamicRemote: false }
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                && ProveRecordShape(
                    target,
                    -1,
                    result.Name,
                    result.Arity,
                    owner.exportedFunctions,
                    localFunctions,
                    owner.IsDeclaredNative,
                    owner.ResolvesErlangBif
                );
        }

        private bool TryEmitEmptyRecordForward(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable unchanged },
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Call
                    {
                        Arguments: [
                    Expr.RecordAccess { Value: Expr.Variable value } access, var seed, Expr.Variable forwarded
                ]
                    } tail
                }
            ] || !TryReadPatternAlias(alias, out var current, out var shape) || shape is not Pattern.Tuple tuple
                || !ReadOnlyField(tuple, out int field, out var tag) || !IsEmptyListPattern(tuple.Items[field])
                || !IsNilExpression(seed) || !DistinctBindings(input) || !DistinctBindings(current)
                || unchanged.Name != current.Name || value.Name != input.Name || forwarded.Name != input.Name
                || access.Arity != tuple.Items.Count || access.Name != tag.Name || !TryResolveOrdinaryCallTarget(tail, out var target)
                || !HasProvenRecordInput(
                    function,
                    0,
                    tag.Name,
                    tuple.Items.Count
                ))
            {
                return false;
            }

            bool proper = HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
                ResolveBinding(caller, call, call.Arguments[0]) is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } producer
                && localFunctions.TryGetValue((producer.Function, 2), out var builder)
                && ReadConsBuilder(
                    builder,
                    out var recordName,
                    out var fields,
                    out _
                ) is not null
                && recordName == tag.Name && fields.Contains(field)
            );
            int next = Label();
            owner.EmitTuplePart(0, field, 1);
            if (proper)
            {
                owner.Op(IsNil, LabelTag, next);
                owner.EmitTypedRegister(1, ProperListTypeBits);
            }
            else
            {
                owner.EmitNilTest(XRegisterTag, 1, next);
            }
            owner.instructions.WriteByte(Return);
            Mark(next);
            owner.EmitTuplePart(0, access.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(Nil.Value, 1);
            EmitRegisterTailTarget(tail with { Module = target }, 3);

            return true;
        }

        private sealed record RecordConsStep(
            Atom Key,
            int[] Fields,
            Expr.Call Next,
            int Arity,
            Term Tag
        );
        private const string UniqueRecordUpdateHint = "inplace";

        private Dictionary<Clause, RecordConsStep>? ReadConsBuilder(
            FunctionDefinition function,
            out string recordName,
            out HashSet<int> fields,
            out Expr.Call fallback
        )
        {
            recordName = string.Empty;
            fields = [];
            fallback = null!;
            if (function.Clauses.Count < 4 || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses[^1] is not { Guard: null, Patterns: [var nil, Pattern.Variable final], Body: Expr.Variable returned }
                || !IsEmptyListPattern(nil) || IsWildcard(final) || returned.Name != final.Name
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [
                    Pattern.List { Items: [var ignore], Tail: Pattern.Variable tail }, Pattern.Variable previous
                ], Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Variable retained] } other
                }
                || !IsWildcard(ignore) || !DistinctBindings(tail, previous) || rest.Name != tail.Name || retained.Name != previous.Name
                || other.Function != function.Name)
            {
                return null;
            }

            var plans = new Dictionary<Clause, RecordConsStep>(ReferenceEqualityComparer.Instance);
            int arity = -1;
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List
                        {
                            Items: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom }, Pattern.Literal { Value: Atom key }, _, ..
                    ]
                            } tuple], Tail: Pattern.Variable next
                        }, Pattern.Variable state
                ], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable item, Value: Expr.Tuple { Items: [Expr.Literal tag, ..] } payload },
                    .., Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable forwarded, Expr.RecordUpdate { Value: Expr.Variable input } update
                    ]
                    } recurse
                ]
                } sequence
                    } || forwarded.Name != next.Name || input.Name != state.Name || recurse.Function != function.Name
                    || update.Fields.Count == 0 || update.Fields.Count + 2 != sequence.Items.Count
                    || update.Fields.Count + 3 >= FirstReservedXRegister || update.Arity >= RecordUpdateArityLimit
                    || arity != -1 && (update.Arity != arity || update.Name != recordName))
                {
                    return null;
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                var args = tuple.Items.Skip(2).OfType<Pattern.Variable>().ToArray();
                if (args.Length != tuple.Items.Count - 2 || !BindOnce(names, [state, next, item, .. args])
                    || !payload.Items.Skip(1).SequenceEqual(args.Select(arg => (Expr)new Expr.Variable(arg.Name))))
                {
                    return null;
                }

                int last = 0;
                foreach (var field in update.Fields)
                {
                    if (field.Index <= last || field.Index >= update.Arity || field.Value is not Expr.Variable)
                    {
                        return null;
                    }
                    last = field.Index;
                }
                for (int i = 0; i < update.Fields.Count; i++)
                {
                    if (sequence.Items[i + 1] is not Expr.Match
                        {
                            Pattern: Pattern.Variable bound,
                            Value: Expr.List { Items: [Expr.Variable value], Tail: Expr.RecordAccess { Value: Expr.Variable original } old }
                        } || !BindOnce(names, bound) || value.Name != item.Name || original.Name != state.Name
                        || old.Name != update.Name || old.Arity != update.Arity || old.Index != update.Fields[i].Index
                        || bound.Name != ((Expr.Variable)update.Fields[i].Value).Name)
                    {
                        return null;
                    }
                    fields.Add(old.Index);
                }
                arity = update.Arity;
                recordName = update.Name;
                plans.Add(clause, new(
                    key,
                    update.Fields.Select(field => field.Index).ToArray(),
                    recurse,
                    arity,
                    tag.Value
                ));
            }

            var initialized = fields;
            string record = recordName;
            fallback = other;
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(other, call) || plans.Values.Any(plan => ReferenceEquals(call, plan.Next)))
                {
                    return true;
                }

                // In-place updates are legal only when no root aliases the initial tuple. Require a fresh
                // nonconstant construction and exactly one use of its new binding, in the tail loop input.
                if (call.Arguments[1] is not Expr.Variable actual)
                {
                    return false;
                }
                foreach (var clause in caller.Clauses)
                {
                    if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                        || clause.Patterns.Cast<Pattern.Variable>().Any(v => v.Name == actual.Name)
                        || clause.Body is not Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable created, Value: Expr.RecordConstruction { Wildcard: null } initial },
                            Expr.Match { Value: var invocation }, ..
                        ]
                        } body || !ReferenceEquals(invocation, call) || created.Name != actual.Name
                        || initial.Definition.Name != record || initial.Definition.Fields.Count + 1 != arity
                        || LocalFunctionEntries.Walk(body).OfType<Expr.Variable>().Count(v => v.Name == actual.Name) != 1)
                    {
                        continue;
                    }

                    var tuple = RecordExpressions.Create(initial);
                    if (tuple.Items.All(value => value is not Expr.Variable)
                        || tuple.Items.Any(value => value is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(value, out _))
                        || !initialized.All(index => IsNilExpression(tuple.Items[index])))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }

                return false;
            }
            ) || !seeded)
            {
                return null;
            }

            return plans;
        }

        private bool TryEmitRecordConsUpdates(FunctionDefinition function)
        {
            if (ReadConsBuilder(
                function,
                out _,
                out _,
                out var fallback
            ) is not { } plans)
            {
                return false;
            }

            var rows = plans.Keys.Select(clause =>
            {
                var tuple = (Pattern.Tuple)((Pattern.List)clause.Patterns[0]).Items[0];

                return new RewriteRow(clause, tuple, (Atom)((Pattern.Literal)tuple.Items[0]).Value);
            }).ToList();

            return EmitRewriteWidths(
                rows,
                2,
                ReadWidth,
                () => EmitRegisterTailTarget(fallback, 2),
                complete: () => owner.MoveToX0(XRegisterTag, 1)
            );

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                int width = group[0].Tuple.Items.Count;
                if (group.Any(row => !row.Tag.Equals(group[0].Tag))
                    || ReadRewriteKeys(
                        labels,
                        3,
                        group.GroupBy(row => plans[row.Clause].Key),
                        arms => arms.Length == 1 ? ReadStep(plans[arms[0].Clause]) : null
                    ) is not { } choose)
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitTuplePart(2, 0, 3);
                    owner.EmitAtomTest(3, group[0].Tag.Name, labels.Failure);
                    owner.EmitTuplePart(2, 1, 3);
                    if (group.Length > 1)
                    {
                        Project();
                    }
                    choose();
                };

                void Project()
                {
                    for (int i = 2; i < width; i++)
                    {
                        owner.EmitTuplePart(2, i, i == width - 1 ? 2 : i + 2);
                    }
                }

                Action ReadStep(RecordConsStep step) => () =>
                {
                    EmitOwnedRecordHeap(width + step.Fields.Length * ConsHeapWords + step.Arity + 1,
                        group.Length == 1 ? 3 : width + 1);
                    if (group.Length == 1)
                    {
                        Project();
                    }
                    owner.EmitTupleHeader(XRegisterTag, width - 1, 2);
                    owner.LiteralOperand(step.Tag);
                    for (int i = 2; i < width; i++)
                    {
                        owner.Operand(XRegisterTag, i == width - 1 ? 2 : i + 2);
                    }
                    for (int i = 0; i < step.Fields.Length; i++)
                    {
                        owner.EmitTuplePart(1, step.Fields[i], i + 3);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 2), i + 3, i == step.Fields.Length - 1 ? 2 : i + 3);
                    }
                    owner.Op(UpdateRecord, AtomTag, owner.Intern(UniqueRecordUpdateHint));
                    owner.Operand(BeamWire.UnsignedTag, step.Arity);
                    owner.EmitTypedRegister(1, TupleTypeBits);
                    owner.Operand(XRegisterTag, 1);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, step.Fields.Length * 2);
                    for (int i = 0; i < step.Fields.Length; i++)
                    {
                        owner.Operand(BeamWire.UnsignedTag, step.Fields[i] + 1);
                        owner.EmitTypedRegister(i == step.Fields.Length - 1 ? 2 : i + 3, ConsTypeBits);
                    }
                    EmitRegisterTailTarget(step.Next, 2);
                };
            }
        }


        private sealed record RecordScan(
            string Head,
            string Tail,
            string Acc,
            string State,
            Expr.RecordUpdate End,
            Expr.Call Recur,
            IReadOnlyList<Pattern.Variable> Parameters
        );

        private bool TryEmitRecordScans(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                        Pattern.Variable acc, Pattern.Variable state
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [
                        { Guard: null, Patterns: [var shape] } matched,
                        {
                            Guard: null, Patterns: [Pattern.Variable any], Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous },
                                Expr.Variable preserved
                            ]
                            } recur
                        }
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [var empty, Pattern.Variable list, Pattern.Variable final],
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable target, Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                                    Arguments: [Expr.Variable reversed]
                                } finish
                            }]
                    } end
                }
            ] || !DistinctBindings(
                head,
                tail,
                acc,
                state
            ) || !DistinctBindings(list, final)
                || !IsEmptyListPattern(empty) || !IsWildcard(any) && !DistinctBindings(
                    any,
                    head,
                    tail,
                    acc,
                    state
                )
                || head.Name != source.Name || head.Name != item.Name || rest.Name != tail.Name || previous.Name != acc.Name
                || preserved.Name != state.Name || recur.Function != function.Name || reversed.Name != list.Name || target.Name != final.Name
                || !HasProvenRecordInput(
                    function,
                    2,
                    end.Name,
                    end.Arity
                ))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            var labels = new RewriteLabels(owner.nextLabel);
            var scan = new RecordScan(
                head.Name,
                tail.Name,
                acc.Name,
                state.Name,
                end,
                recur,
                [head, tail, acc, state]
            );
            Action? body = shape is AliasPattern alias
                ? ReadReverseAppendScan(
                    labels,
                    scan,
                    alias,
                    matched.Body
                )
                : ReadKeyedRecordScan(
                    labels,
                    scan,
                    shape,
                    matched.Body
                );
            if (body is null)
            {
                return false;
            }

            labels.Failure = labels.Reserve();
            int done = labels.Reserve();
            int rejected = matched.Body is Expr.Case ? labels.Reserve() : -1;
            owner.nextLabel = labels.Next;
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            body();
            Mark(labels.Failure);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 1);
            EmitRegisterTailTarget(recur, 3);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, info);
            EmitFrameAllocation(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                finish,
                finish.Module,
                [],
                []
            ));
            EmitOwnedRecordHeap(end.Arity + 1, 1);
            EmitTypedReplacement(
                end.Arity,
                end.Fields[0].Index,
                0,
                XRegisterTag,
                0,
                ProperListTypeBits
            );
            owner.EmitFrameReturn(1);
            if (matched.Body is Expr.Case decision)
            {
                EmitBinaryCaseFailure(decision, rejected, 0);
            }

            return true;
        }

        private static bool SameScanRecord(RecordScan scan, Expr.RecordAccess access) =>
            access.Name == scan.End.Name && access.Arity == scan.End.Arity
            && access.Value is Expr.Variable source && source.Name == scan.State;

        private static bool SameScanUpdate(RecordScan scan, Expr.RecordUpdate update, string source) =>
            update.Name == scan.End.Name && update.Arity == scan.End.Arity
            && update.Value is Expr.Variable input && input.Name == source;

        private void EmitScanReplacement(
            int width,
            int slot,
            int field,
            int? clear = null,
            bool unique = false
        )
        {
            EmitOwnedRecordHeap(width + 1, 1);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(unique ? UniqueRecordUpdateHint : RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTypedRegister(slot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, clear is null ? 2 : 4);
            owner.Operand(BeamWire.UnsignedTag, field + 1);
            owner.Operand(XRegisterTag, 0);
            if (clear is int index)
            {
                owner.Operand(BeamWire.UnsignedTag, index + 1);
                owner.LiteralOperand(Nil.Value);
            }
            owner.EmitFrameReturn(1);
        }

        private Action? ReadReverseAppendScan(
            RewriteLabels labels,
            RecordScan scan,
            AliasPattern alias,
            Expr body
        )
        {
            if (!TryReadPatternAlias(alias, out var whole, out var shape) || shape is not Pattern.Tuple
                {
                    Items: [
                Pattern.Literal { Value: Atom tag }, Pattern.Variable carried, Pattern.Literal key, Pattern.Variable ignored
            ]
                } || !DistinctBindings([.. scan.Parameters, whole, carried])
                || !IsWildcard(ignored) && !DistinctBindings([.. scan.Parameters, whole, carried, ignored])
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable front, Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false, Arguments: [
                            Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable prior }
                        ]
                        } reverse
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable result, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Call
                                {
                                    Arguments: [Expr.RecordAccess field, Expr.Variable value, Expr.Variable state]
                                } middle, Right: Expr.Variable tail
                            } second
                        } first
                    },
                    Expr.RecordUpdate
                    {
                        Fields: [
                        { Value: Expr.Variable output } set, { Value: var nil } clear
                    ]
                    } update
                ]
                } || !DistinctBindings([.. scan.Parameters, whole, carried, front, result])
                || !IsWildcard(ignored) && (ignored.Name == front.Name || ignored.Name == result.Name)
                || current.Name != whole.Name || prior.Name != scan.Acc || prefix.Name != front.Name
                || value.Name != carried.Name || tail.Name != scan.Tail || state.Name != scan.State
                || output.Name != result.Name || !SameScanRecord(scan, field) || !IsNilExpression(nil)
                || set.Index >= clear.Index || !SameScanUpdate(scan, update, scan.State)
                || !TryResolveOrdinaryCallTarget(middle, out var module))
            {
                return null;
            }

            return () =>
            {
                owner.EmitRecordTest(
                    labels.Failure,
                    XRegisterTag,
                    3,
                    tag,
                    4
                );
                owner.EmitTuplePart(3, 1, 4);
                owner.EmitTuplePart(3, 2, 5);
                CheckRewriteLiteral(5, key.Value, labels.Failure);
                EmitFrameAllocation(5, 3, ConsHeapWords);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    YRegisterTag,
                    2
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 0);
                EmitEntryCall(new EntryCall(
                    reverse,
                    reverse.Module,
                    [],
                    []
                ));
                EmitSavedRecordField(2, field.Index, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                EmitEntryCall(new EntryCall(
                    middle,
                    module,
                    [],
                    []
                ), CallLocation(reverse, location));
                var previous = CallLocation(middle, location);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
                EmitFrameInitialization(1, 2);
                owner.EmitArithmeticLine(second.SourceLine, ref previous);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(YRegisterTag, 0);
                EmitRangeTrim(2, 1);
                owner.EmitArithmeticLine(first.SourceLine, ref previous);
                EmitAppend();
                EmitScanReplacement(
                    update.Arity,
                    0,
                    set.Index,
                    clear.Index
                );
            };
        }


        private Action? ReadKeyedRecordScan(
            RewriteLabels labels,
            RecordScan scan,
            Pattern shape,
            Expr body
        )
        {
            if (shape is not Pattern.Tuple
                {
                    Items: [
                Pattern.Literal { Value: Atom tag }, Pattern.Variable annotation, Pattern.Variable key, Pattern.Variable old
            ]
                } || !DistinctBindings([.. scan.Parameters, annotation, key, old])
                || body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.KeyFind, Arguments: [
                        Expr.Variable needle, Expr.Literal { Value: Integer position }, Expr.RecordAccess lookup
                    ]
                    } find,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                        Body: Expr.Call missing
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom replace }, Pattern.Variable repeated, Pattern.Variable fresh
                            ]
                        }], Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Call report,
                                Expr.Match
                            {
                                Pattern: Pattern.Variable row, Value: Expr.Tuple
                                {
                                    Items: [
                                    Expr.Literal replacement, Expr.Variable meta, Expr.Variable id, Expr.Variable value
                                ]
                                }
                            },
                                Expr.Match { Pattern: Pattern.Variable remaining, Value: Expr.Call removeFirst },
                                Expr.Match { Pattern: Pattern.Variable pending, Value: Expr.Call removeSecond },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable updated, Value: Expr.RecordUpdate
                                {
                                    Fields: [
                                    { Value: Expr.Variable a } first, { Value: Expr.Variable b } second
                                ]
                                } update
                            },
                                Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Variable check, Right: var nil
                                    },
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match
                                        {
                                            Pattern: Pattern.Variable result, Value: Expr.Call
                                            {
                                                Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                                                Arguments: [Expr.Variable prefix, Expr.List
                                                {
                                                    Items: [Expr.Variable output], Tail: Expr.Variable suffix
                                                }]
                                            } reverse
                                        },
                                            Expr.RecordUpdate { Fields: [{ Value: Expr.Variable carried } changed] } commit
                                        ]
                                    }
                                },
                                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call keep }
                                ]
                            }
                            ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom delete }, Pattern.Variable same
                            ]
                        }], Body: Expr.Sequence { Items: [Expr.Call warn, Expr.Call skip] }
                    }
                    ]
                } || !DistinctBindings([.. scan.Parameters, annotation, key, old, fresh, row, remaining, pending, updated, result])
                || needle.Name != key.Name || repeated.Name != key.Name || same.Name != key.Name || !SameScanRecord(scan, lookup)
                || !Continues(missing, scan.Head, scan.State) || !Continues(keep, row.Name, updated.Name) || !Continues(skip, null, scan.State)
                || !ReadMessage(
                    report,
                    [key.Name, old.Name, fresh.Name],
                    out var rewriteMessage,
                    out var rewriteTarget
                )
                || !ReadMessage(
                    warn,
                    [key.Name, old.Name],
                    out var dropMessage,
                    out var dropTarget
                )
                || meta.Name != annotation.Name || id.Name != key.Name || value.Name != fresh.Name
                || ReadDeletion(removeFirst, key.Name) is not { } fieldA || ReadDeletion(removeSecond, key.Name) is not { } fieldB
                || !SameScanUpdate(scan, update, scan.State) || first.Index >= second.Index
                || remaining.Name != a.Name || pending.Name != b.Name || check.Name != remaining.Name || !IsNilExpression(nil)
                || prefix.Name != scan.Acc || output.Name != row.Name || suffix.Name != scan.Tail
                || !SameScanUpdate(scan, commit, updated.Name) || carried.Name != result.Name)
            {
                return null;
            }

            int updateLabel = labels.Reserve();
            int deleteLabel = labels.Reserve();
            int continueLabel = labels.Reserve();

            return () =>
            {
                // The original head, actual tail and accumulator stay available on every non-matching edge.
                int rejected = labels.Next - 1;
                owner.EmitRecordTest(
                    labels.Failure,
                    XRegisterTag,
                    3,
                    tag,
                    4
                );
                EmitGeneralFrame(4, 5, 6);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    YRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    5
                );
                owner.EmitTuplePart(2, lookup.Index, 2);
                EmitRangeProjection(3, 2, 1);
                owner.EmitConstant(position, 1);
                owner.MoveToX0(YRegisterTag, 1);
                EmitEntryCall(new EntryCall(
                    find,
                    find.Module,
                    [],
                    []
                ));
                owner.EmitTupleArityDispatch(
                    rejected,
                    [(2, deleteLabel), (3, updateLabel)],
                    typeFailure: continueLabel,
                    selectorType: AtomTypeBits | TupleTypeBits,
                    project: () => EmitSavedRecordField(2, 3, 1)
                );

                Mark(updateLabel);
                MatchKey(replace, rejected);
                EmitOwnedRecordHeap(3 * ConsHeapWords, 2);
                EmitRangeProjection(0, 2, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(rewriteMessage, 0);
                var previous = CallLocation(find, location);
                EmitEntryCall(new EntryCall(
                    report,
                    rewriteTarget,
                    [],
                    []
                ), previous);
                previous = CallLocation(report, previous);
                EmitOwnedRecordHeap(5, 0);
                EmitSavedRecordField(2, 1, 0);
                owner.EmitTupleHeader(YRegisterTag, 4, 2);
                owner.LiteralOperand(replacement.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                EmitSavedRecordField(4, fieldA.Index, 2);
                owner.EmitConstant(((Expr.Literal)removeFirst.Arguments[1]).Value, 1);
                EmitFrameInitialization(0, 1);
                owner.MoveToX0(YRegisterTag, 1);
                EmitEntryCall(new EntryCall(
                    removeFirst,
                    removeFirst.Module,
                    [],
                    []
                ), previous);
                previous = CallLocation(removeFirst, previous);
                EmitSavedRecordField(4, fieldB.Index, 2);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(((Expr.Literal)removeSecond.Arguments[1]).Value, 1);
                EmitEntryCall(new EntryCall(
                    removeSecond,
                    removeSecond.Module,
                    [],
                    []
                ), previous);
                previous = CallLocation(removeSecond, previous);
                EmitOwnedRecordHeap(update.Arity + 1, 1);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(RecordCopyHint));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(4, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(YRegisterTag, 4);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, first.Index + 1);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, second.Index + 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitNilTest(YRegisterTag, 1, continueLabel);
                PushSaved(3);
                owner.MoveToX0(YRegisterTag, 5);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    YRegisterTag,
                    5
                );
                EmitRangeTrim(5, 1);
                EmitEntryCall(new EntryCall(
                    reverse,
                    reverse.Module,
                    [],
                    []
                ), previous);
                EmitScanReplacement(
                    commit.Arity,
                    0,
                    changed.Index,
                    unique: true
                );

                Mark(deleteLabel);
                MatchKey(delete, rejected);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                EmitRangeTrim(3, 3);
                owner.EmitConstant(dropMessage, 0);
                EmitEntryCall(new EntryCall(
                    warn,
                    dropTarget,
                    [],
                    []
                ), CallLocation(find, location));
                owner.EmitOrderedTailMoves([], [], [(0, 0), (1, 2), (2, 1)]);
                EmitPreparedFrameTail(new EntryCall(
                    skip,
                    null,
                    [],
                    []
                ), CallLocation(warn, location), 3);

                Mark(continueLabel);
                PushSaved(5);
                owner.EmitOrderedTailMoves([], [], [(0, 3), (2, 4)]);
                EmitPreparedFrameTail(new EntryCall(
                    missing,
                    null,
                    [],
                    []
                ), location, 6);
            };

            void PushSaved(int tail)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.instructions.WriteByte(PutList);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, tail);
                owner.Operand(XRegisterTag, 1);
            }

            void MatchKey(Atom name, int failure)
            {
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, name.Name, failure);
                owner.EmitTuplePart(0, 1, 2);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
            }

            Expr.RecordAccess? ReadDeletion(Expr.Call call, string keyName) =>
                call is
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.KeyDelete, DynamicRemote: false,
                    Arguments: [Expr.Variable input, Expr.Literal { Value: Integer }, Expr.RecordAccess field]
                }
                && input.Name == keyName && SameScanRecord(scan, field) ? field : null;

            bool ReadMessage(
                Expr.Call call,
                string[] arguments,
                out Term message,
                out string? module
            )
            {
                message = null!;
                module = null;

                return call.Arguments is [var format, Expr.List { Tail: null } items, Expr.Variable state]
                    && state.Name == scan.State && items.Items.SequenceEqual(arguments.Select(name => (Expr)new Expr.Variable(name)))
                    && AttributeLiteral.TryNormalizeConstant(format, out message) && TryResolveOrdinaryCallTarget(call, out module);
            }

            bool Continues(Expr.Call call, string? head, string state) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable tail, var list, Expr.Variable source] }
                && call.Function == scan.Recur.Function && tail.Name == scan.Tail && source.Name == state
                && (head is null ? list is Expr.Variable same && same.Name == scan.Acc
                    : list is Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable rest }
                        && current.Name == head && rest.Name == scan.Acc);
        }

        private sealed record RecordProofScope(FunctionDefinition Function, Clause Clause, IReadOnlyList<Expr> Prefix);

        private bool HasProvenRecordInput(
            FunctionDefinition function,
            int input,
            string recordName,
            int recordArity
        ) => ProveRecordShape(
            function,
            input,
            recordName,
            recordArity,
            owner.exportedFunctions,
            localFunctions,
            owner.IsDeclaredNative,
            owner.ResolvesErlangBif
        );

        internal static bool ProveRecordShape(
            FunctionDefinition function,
            int input,
            string recordName,
            int recordArity,
            IReadOnlySet<(string Name, int Arity)> exports,
            IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
            Func<(string Name, int Arity), bool> native,
            Func<Expr.Call, bool> resolvesBif
        )
        {
            var active = new HashSet<(string Function, int Arity, int? Parameter, int? Field)>();

            return input < 0 ? ProveResult(function, null) : ProveParameter(function, input);

            bool ProveParameter(FunctionDefinition target, int parameter)
            {
                if (native((target.Name, target.Arity)))
                {
                    return false;
                }

                var key = (target.Name, target.Arity, (int?)parameter, (int?)null);
                if (!active.Add(key))
                {
                    // Every caller on the cycle must preserve the shape on successful return.
                    return true;
                }

                bool proven = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    exports,
                    localFunctions,
                    (caller, invocation) =>
                {
                    Clause? clause = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, invocation));
                    if (clause is null)
                    {
                        return false;
                    }

                    var prefix = new List<Expr>();
                    foreach (var sequence in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Sequence>())
                    {
                        int position = Array.FindIndex(sequence.Items.ToArray(),
                            item => LocalFunctionEntries.Walk(item).Any(child => ReferenceEquals(child, invocation)));
                        if (position > 0)
                        {
                            // The binding dominates the use only inside this sequence, never in a sibling alternative.
                            prefix.AddRange(sequence.Items.Take(position));
                        }
                    }

                    return ProveValue(invocation.Arguments[parameter], null, new(caller, clause, prefix));
                }
                );
                active.Remove(key);

                return proven;
            }

            bool ProveResult(FunctionDefinition target, int? field)
            {
                if (native((target.Name, target.Arity)))
                {
                    return false;
                }

                var key = (target.Name, target.Arity, (int?)null, field);
                if (!active.Add(key))
                {
                    return true;
                }

                bool proven = target.Clauses.All(clause => ProveValue(clause.Body, field, new(target, clause, [])));
                active.Remove(key);

                return proven;
            }

            bool ProveValue(Expr expression, int? field, RecordProofScope scope)
            {
                switch (expression)
                {
                    case Expr.RecordConstruction record when field is null:
                        return record.Definition.Name == recordName && record.Definition.Fields.Count + 1 == recordArity;
                    case Expr.RecordUpdate update when field is null:
                        return update.Name == recordName && update.Arity == recordArity;
                    case Expr.Tuple tuple:
                        return field is int index
                            ? index < tuple.Items.Count && ProveValue(tuple.Items[index], null, scope)
                            : tuple.Items.Count == recordArity
                                && tuple.Items[0] is Expr.Literal { Value: Atom tag } && tag.Name == recordName;
                    case Expr.Match match:
                        return ProveValue(match.Value, field, scope);
                    case Expr.Sequence sequence:
                        return ProveValue(sequence.Items[^1], field, scope with { Prefix = [.. scope.Prefix, .. sequence.Items.SkipLast(1)] });
                    case Expr.Block block:
                        return ProveValue(block.Body, field, scope);
                    case Expr.Case decision:
                        return decision.Clauses.All(branch => ProveValue(branch.Body, field, scope));
                    case Expr.If decision:
                        return decision.Clauses.All(branch => ProveValue(branch.Body, field, scope));
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target):
                        return ProveResult(target, field);
                    case Expr.Call call when IsControlTransfer(call.Function, call.Arguments.Count) && resolvesBif(call):
                        return true;
                    case Expr.Variable variable:
                        return ProveVariable(variable.Name, field, scope);
                    default:
                        return false;
                }
            }

            bool ProveVariable(string name, int? field, RecordProofScope scope)
            {
                for (int index = scope.Prefix.Count - 1; index >= 0; index--)
                {
                    if (scope.Prefix[index] is not Expr.Match match)
                    {
                        continue;
                    }

                    if (match.Pattern is Pattern.Variable variable && variable.Name == name)
                    {
                        return ProveValue(match.Value, field, scope with { Prefix = scope.Prefix.Take(index).ToArray() });
                    }

                    if (field is null && match.Pattern is Pattern.Tuple tuple)
                    {
                        int element = tuple.Items.ToList().FindIndex(pattern => pattern is Pattern.Variable item && item.Name == name);
                        if (element >= 0)
                        {
                            return ProveValue(match.Value, element, scope with { Prefix = scope.Prefix.Take(index).ToArray() });
                        }
                    }
                }

                for (int index = 0; index < scope.Clause.Patterns.Count; index++)
                {
                    Pattern pattern = scope.Clause.Patterns[index];
                    if (pattern is Pattern.Variable parameter && parameter.Name == name)
                    {
                        return field is null && ProveParameter(scope.Function, index);
                    }

                    if (field is null && pattern is AliasPattern alias
                        && TryReadPatternAlias(alias, out var binding, out var shape) && binding.Name == name
                        && shape is Pattern.Tuple tuple && tuple.Items.Count == recordArity
                        && tuple.Items[0] is Pattern.Literal { Value: Atom tag } && tag.Name == recordName)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
