using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Functions whose single protected region unconditionally rejoins at catch_end.
    private readonly HashSet<(string Name, int Arity)> closedCatchFrames = [];

    private bool ModuleOptimizationDisabled => sourceModule?.DisableModuleOptimization == true;

    private sealed partial class GeneralEmitter
    {
        private static IReadOnlyList<Expr>? ProperItems(Expr expression)
        {
            var result = new List<Expr>();
            Expr? tail = expression;
            while (tail is Expr.List list)
            {
                result.AddRange(list.Items);
                tail = list.Tail;
            }

            return tail is null or Expr.Literal { Value: Nil } ? result : null;
        }

        private bool TryEmitGuardedRecordAlternatives(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not [
                {
                    Patterns: [AliasPattern alias, Pattern.Variable second],
                    Guard: Expr.GuardAlternatives
                    {
                        Items: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable selector, Right: Expr.Literal { Value: Atom sentinel }
                        }, var bounds]
                    },
                    Body: Expr.Catch { Operand: Expr.Call guarded }
                },
                    var fixedRow, var openRow]
                || !ReadEventState(alias, out var first, out var fields)
                || fields is not [Pattern.Literal { Value: Atom record }, ..]
                || !DistinctBindings(first, second)
                || !MatchesVariables(guarded.Arguments, first, second)
                || !TryResolveOrdinaryCallTarget(guarded, out var module)
                || fixedRow.Guard is null || owner.ReadRecordTest(fixedRow.Guard) is not (Expr.Variable checkedValue, var key, int width)
                || fixedRow.Patterns[1] is not Pattern.Variable exact || exact.Name != checkedValue.Name
                || openRow.Patterns[1] is not Pattern.Variable partial
                || openRow.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Call { Function: AutoImportNames.IsTuple, Arguments: [Expr.Variable tuple] } test,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.Element, Arguments: [
                            Expr.Literal { Value: Integer position }, Expr.Variable source]
                        } read,
                        Right: Expr.Literal { Value: Atom expected }
                    }
                }
                || tuple.Name != partial.Name || source.Name != partial.Name || !position.Value.IsOne
                || !owner.ResolvesErlangBif(test) || !owner.ResolvesErlangBif(read)
                || ReadObservedTail(fixedRow) is not { } transform || ReadObservedTail(openRow) is not { } forward)
            {
                return false;
            }

            var projected = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < fields.Count; i++)
            {
                if (fields[i] is not Pattern.Variable field || field.Name != VariableScopeNames.Wildcard
                    && (field.Name == first.Name || field.Name == second.Name || !projected.TryAdd(field.Name, i)))
                {
                    return false;
                }
            }

            // Guard alternatives share the selector but only the second
            // requires the remaining fields. Sink reads to each first use.
            var checks = new List<(int Field, long Floor)>();
            var tests = new List<Expr>();

            void Flatten(Expr node)
            {
                if (node is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                {
                    Flatten(conjunction.Left);
                    Flatten(conjunction.Right);
                }
                else
                {
                    tests.Add(node);
                }
            }

            Flatten(bounds);
            if (tests.Count == 0 || tests.Count % 2 != 0 || !projected.TryGetValue(selector.Name, out int selected))
            {
                return false;
            }
            for (int i = 0; i < tests.Count; i += 2)
            {
                if (tests[i] is not Expr.Call { Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable name] } integer
                    || !owner.ResolvesErlangBif(integer) || !projected.TryGetValue(name.Name, out int field)
                    || ReadIntegerFloor(tests[i + 1], name.Name) is not long floor)
                {
                    return false;
                }

                checks.Add((field, floor));
            }

            int accept = Label();
            int handler = Label();
            int next = Label();
            int last = Label();
            int scratch = function.Arity;
            EmitDetailRecordTest(
                0,
                fields.Count,
                record,
                next
            );
            owner.EmitTuplePart(0, selected, scratch);
            owner.Op(ExactNotEqualTest, LabelTag, accept);
            owner.Operand(XRegisterTag, scratch);
            owner.LiteralOperand(sentinel);
            int current = selected;
            foreach (var (field, floor) in checks)
            {
                if (current != field)
                {
                    owner.EmitTuplePart(0, field, scratch);
                    current = field;
                }
                owner.Op(IsInteger, LabelTag, next);
                owner.Operand(XRegisterTag, scratch);
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                owner.EmitTypedRegister(scratch, IntegerTypeBits);
                owner.LiteralOperand(new Integer(floor));
            }

            Mark(accept);
            EmitFrameAllocation(function.Arity, 1);
            EnterCatch(0, handler);
            owner.EmitCallLine(guarded, location);
            Call(module, guarded.Function, guarded.Arguments.Count);
            EndCatch(0, handler);
            owner.EmitFrameReturn(1);

            Mark(next);
            EmitDetailRecordTest(
                1,
                width,
                key,
                last
            );
            transform();
            Mark(last);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Op(BifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, read.Function, read.Arguments.Count));
            owner.LiteralOperand(position);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, scratch);
            owner.EmitAtomTest(scratch, expected.Name, failure);
            forward();

            return true;
        }

        private Action? ReadObservedTail(Clause row)
        {
            if (row.Patterns is not [Pattern.Variable left, Pattern.Variable right] || !DistinctBindings(left, right)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                            Expr.Call { Arguments: [var first, var second, var third, var list] } effect,
                            Expr.Match
                    {
                        Pattern: Pattern.Variable binding, Value: Expr.Tuple
                        { Items: [Expr.Literal tag, var value] }
                    },
                            Expr.Call tail]
                }
                || !DistinctBindings(left, right, binding)
                || !MatchesVariables(tail.Arguments, left, binding)
                || !TryResolveOrdinaryCallTarget(tail, out _)
                || !TryResolveOrdinaryCallTarget(effect, out var target)
                || !TryFoldSourceConstant(first, out var level) || !TryFoldSourceConstant(second, out var category)
                || !TryFoldSourceConstant(third, out var subject)
                || ProperItems(list) is not [var prefix, Expr.Variable a, Expr.Variable b]
                || a.Name != left.Name || b.Name != right.Name || !TryFoldSourceConstant(prefix, out var marker))
            {
                return null;
            }

            string? module = null;
            var convert = value as Expr.Call;
            if (convert is null ? value is not Expr.Variable argument || argument.Name != right.Name
                : !MatchesVariables(convert.Arguments, left, right) || !TryResolveOrdinaryCallTarget(convert, out module))
            {
                return null;
            }

            return () =>
            {
                const int frame = 2;
                const int pairWidth = 2;
                EmitFrameAllocation(row.Patterns.Count, frame, 3 * ConsHeapWords);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Op(PutList, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                owner.EmitConstant(category, 1);
                owner.EmitConstant(subject, 2);
                owner.EmitConstant(level, 0);
                owner.EmitCallLine(effect, location);
                Call(target, effect.Function, effect.Arguments.Count);
                var previous = CallLocation(effect, location);
                int remaining = frame;
                if (convert is not null)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    remaining--;
                    TrimDetailFrame(1, remaining);
                    owner.MoveToX0(YRegisterTag, 0);
                    owner.EmitCallLine(convert, previous);
                    Call(module, convert.Function, convert.Arguments.Count);
                    previous = CallLocation(convert, previous);
                }

                EmitOwnedRecordHeap(pairWidth + 1, convert is null ? 0 : 1);
                owner.EmitTupleHeader(XRegisterTag, pairWidth, 1);
                owner.LiteralOperand(tag.Value);
                owner.Operand(convert is null ? YRegisterTag : XRegisterTag, 0);
                owner.MoveToX0(YRegisterTag, remaining - 1);
                if (tail.Module is null && entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry))
                {
                    EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, entry), tail.Arguments.Count, remaining);
                }
                else
                {
                    EmitBranchTail(tail, remaining, previous);
                }
            };
        }

        private void EmitCaughtPairSelection(
            int token,
            int payload,
            int fallbackLabel,
            IReadOnlyList<Atom> tags,
            IReadOnlyDictionary<Atom, int> labels,
            int? scalar = null
        )
        {
            SaveOutgoingX(0, token);
            owner.Op(IsTuple, LabelTag, scalar ?? fallbackLabel);
            owner.Operand(YRegisterTag, token);
            owner.Op(TestArity, LabelTag, fallbackLabel);
            owner.Operand(YRegisterTag, token);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitSavedTuplePart(
                token,
                0,
                XRegisterTag,
                0
            );
            EmitSavedTuplePart(
                token,
                1,
                YRegisterTag,
                payload
            );
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, fallbackLabel);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tags.Count * 2);
            foreach (var tag in tags)
            {
                owner.LiteralOperand(tag);
                owner.Operand(LabelTag, labels[tag]);
            }
        }

        private bool TryEmitCaughtBinaryFold(FunctionDefinition function, bool analyzeOnly = false)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }, var empty,
                        Pattern.Variable total, Pattern.Variable values],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Variable sum, Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                            Arguments: [Expr.Variable collected]
                        } reverse]
                    }
                },
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.List
                    { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }, Pattern.Variable count, Pattern.Variable prior],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method },
                                Expr.List { Tail: null, Items: [Expr.Variable options, Expr.Variable middle, Expr.Variable item] }]
                            } invoke
                        }
                    } decision
                }
                ]
                || !IsEmptyListPattern(empty) || !DistinctBindings(total, values)
                || total.Name != sum.Name || values.Name != collected.Name || item.Name != head.Name
                || !ReadEventState(alias, out var state, out var fields)
                || fields is not [Pattern.Literal { Value: Atom record }, ..]
                || decision.Clauses is not [
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, Pattern.Variable result] }],
                    Guard: Expr.Call { Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable tested] } guard,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable same, Expr.Variable rest,
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable size,
                            Right: Expr.Call { Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable measured] } measure
                        } add,
                            Expr.List { Items: [Expr.Variable appended], Tail: Expr.Variable accumulator }
                        ]
                    } recur
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom exception },
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom nested }, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }]
                    }],
                    Body: Expr.Call { Arguments: [var missing] } unavailable
                },
                { Guard: null, Patterns: [AliasPattern special], Body: Expr.Call { Arguments: [Expr.Variable aliasUse] } propagate },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, Pattern.Variable reason] }],
                    Body: var bad
                },
                { Guard: null, Patterns: [Pattern.Variable other], Body: var fallback }
                ]
                || recur.Function != function.Name || same.Name != state.Name || rest.Name != tail.Name || size.Name != count.Name
                || accumulator.Name != prior.Name || result.Name != tested.Name || result.Name != measured.Name
                || result.Name != appended.Name || !owner.ResolvesErlangBif(guard) || !owner.ResolvesErlangBif(measure)
                || !ReadEventState(special, out var bound, out var exact) || bound.Name != aliasUse.Name
                || exact is not [Pattern.Literal { Value: Atom first }, Pattern.Literal expected] || !first.Equals(error)
                || !TryFoldSourceConstant(missing, out var constant)
                || ReadStackFreeThrow(unavailable) is not { } missingRaise || ReadStackFreeThrow(propagate) is not { } specialRaise
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var environment = new List<Pattern.Variable> { state, head, tail, count, prior };
            var projected = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < fields.Count; i++)
            {
                if (fields[i] is not Pattern.Variable binding)
                {
                    return false;
                }
                if (!IsWildcard(binding))
                {
                    environment.Add(binding);
                    projected[binding.Name] = i;
                }
            }

            var tags = new List<Atom> { success, exception, error };
            if (projected.Count != 3 || !projected.TryGetValue(target.Name, out int moduleField)
                || !projected.TryGetValue(options.Name, out int argumentField) || !projected.TryGetValue(middle.Name, out int deferred)
                || moduleField >= argumentField || deferred == moduleField || deferred == argumentField
                || tags.Distinct().Count() != tags.Count
                || !new[] { result, bound, reason, other }.All(variable => DistinctBindings([.. environment, variable]))
                || ReadFailure(bad, reason) is not { } rejected || ReadFailure(fallback, other) is not { } unexpected
                || !HasProvenRecordInput(
                    function,
                    0,
                    record.Name,
                    fields.Count
                )
                || !owner.HasProjectedListEntry((function.Name, function.Arity), 1))
            {
                return false;
            }

            (Expr.Call Effect, int Field, Expr.Call Raise, Atom Tag, Term Operation)? ReadFailure(Expr body, Pattern.Variable cause)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.RecordAccess
                            { Value: Expr.Variable origin } access]
                        } effect,
                        Expr.Call
                        {
                            Arguments: [Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom tag },
                            Expr.Tuple
                                {
                                    Items: [Expr.Variable mod, Expr.Literal operation, Expr.List
                                    { Tail: null, Items: [Expr.Variable arg, Expr.Variable value] }, Expr.Variable detail]
                                }]
                            }]
                        } exit
                    ]
                    }
                    || origin.Name != state.Name || access.Name != record.Name || access.Arity != fields.Count
                    || !entries.ContainsKey((effect.Function, 1)) || ReadStackFreeThrow(exit) is not { } raise
                    || mod.Name != target.Name || arg.Name != options.Name || value.Name != head.Name || detail.Name != cause.Name)
                {
                    return null;
                }

                return (effect, access.Index, raise, tag, operation.Value);
            }

            // Every external entry seeds an integer. The guarded byte_size
            // cannot decrease it, even when the recursive sum needs a bignum.
            long? lower = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(caller, function))
                    {
                        return ReferenceEquals(site, recur);
                    }
                    if (site.Arguments[2] is not Expr.Literal { Value: Integer seed } || seed.Value < 0 || seed.Value > long.MaxValue)
                    {
                        return false;
                    }

                    lower = Math.Min(lower ?? (long)seed.Value, (long)seed.Value);

                    return true;
                }
            ) || lower is null)
            {
                return false;
            }

            if (analyzeOnly)
            {
                return true;
            }

            const int payload = 0;
            const int tailSlot = 1;
            const int itemSlot = 2;
            const int optionsSlot = 3;
            const int moduleSlot = 4;
            const int priorSlot = 5;
            const int sumSlot = 6;
            const int stateSlot = 7;
            const int token = 8;
            const int frame = token + 1;
            int nonempty = Label();
            int handler = Label();
            int failed = Label();
            tags.Sort((left, right) => TermOrder.Compare(left, right, exact: true));
            var labels = tags.ToDictionary(tag => tag, _ => Label());
            owner.Op(IsNil, LabelTag, nonempty);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(2, 0);
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitCallLine(reverse, location);
            Call(reverse.Module, reverse.Function, 1);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(nonempty);
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(payload, payload + 1);
            SaveOutgoingX(3, priorSlot);
            SaveOutgoingX(2, sumSlot);
            SaveOutgoingX(0, stateSlot);
            Project(moduleField, moduleSlot);
            Project(argumentField, optionsSlot);
            owner.EmitListParts(
                1,
                YRegisterTag,
                itemSlot,
                YRegisterTag,
                tailSlot
            );
            EnterCatch(token, handler);
            owner.EmitTuplePart(0, deferred, 1);
            owner.MoveRegister(
                YRegisterTag,
                itemSlot,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                moduleSlot,
                XRegisterTag,
                3
            );
            owner.EmitConstant(method, 4);
            owner.MoveToX0(YRegisterTag, optionsSlot);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            EndCatch(token, handler);
            EmitCaughtPairSelection(
                token,
                payload,
                failed,
                tags,
                labels
            );
            foreach (var tag in tags.AsEnumerable().Reverse())
            {
                Mark(labels[tag]);
                if (tag.Equals(success))
                {
                    owner.Op(IsBinary, LabelTag, failed);
                    owner.Operand(YRegisterTag, payload);
                    var at = CallLocation(invoke, location);
                    owner.EmitCallLine(measure, at);
                    owner.Op(GcBifOne, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
                    // The successful is_binary edge proves byte alignment.
                    owner.EmitTypedRegister(
                        payload,
                        MatchableTypeBits,
                        registerTag: YRegisterTag,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );
                    owner.Operand(XRegisterTag, 0);
                    at = CallLocation(measure, at);
                    owner.EmitArithmeticLine(add.SourceLine, ref at);
                    owner.Op(GcBifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, add.Operator, 2));
                    owner.EmitTypedRegister(
                        sumSlot,
                        IntegerTypeBits,
                        lower: lower,
                        registerTag: YRegisterTag
                    );
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        0,
                        MaximumBitSize
                    );
                    owner.Operand(XRegisterTag, 0);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.Op(PutList, YRegisterTag, payload);
                    owner.Operand(YRegisterTag, priorSlot);
                    owner.Operand(XRegisterTag, 3);
                    owner.MoveRegister(
                        YRegisterTag,
                        tailSlot,
                        XRegisterTag,
                        1
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    owner.MoveToX0(YRegisterTag, stateSlot);
                    EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), function.Arity, frame);
                }
                else if (tag.Equals(error))
                {
                    int ordinary = Label();
                    owner.Op(ExactEqualTest, LabelTag, ordinary);
                    owner.Operand(YRegisterTag, payload);
                    owner.LiteralOperand(expected.Value);
                    owner.EmitConstant(new TupleTerm([first, expected.Value]), 1);
                    Raise(specialRaise, frame, location);
                    Mark(ordinary);
                    Failure(rejected, payload);
                }
                else
                {
                    owner.EmitRecordTest(
                        failed,
                        YRegisterTag,
                        payload,
                        nested,
                        2
                    );
                    owner.EmitConstant(constant, 1);
                    Raise(missingRaise, frame, location);
                }
            }
            Mark(failed);
            Failure(unexpected, token);

            return true;

            void Project(int field, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, slot);
            }

            void Raise(Expr.Call call, int width, BeamSourceLocation at)
            {
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitBranchTail(call, width, at);
            }

            void Failure((Expr.Call Effect, int Field, Expr.Call Raise, Atom Tag, Term Operation) branch, int source)
            {
                EmitSavedTuplePart(
                    stateSlot,
                    branch.Field,
                    XRegisterTag,
                    0
                );
                var slots = Enumerable.Range(0, frame).ToList();
                TrimRemainderFrame(slots, [source, moduleSlot, itemSlot, optionsSlot], highestFirst: true);
                owner.EmitCallLine(branch.Effect, location);
                Call(null, branch.Effect.Function, 1);
                EmitOwnedRecordHeap(2 * ConsHeapWords + 5 + 3, 0);
                owner.Op(PutList, YRegisterTag, slots.IndexOf(itemSlot));
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Op(PutList, YRegisterTag, slots.IndexOf(optionsSlot));
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.Operand(YRegisterTag, slots.IndexOf(moduleSlot));
                owner.LiteralOperand(branch.Operation);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, slots.IndexOf(source));
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(branch.Tag);
                owner.Operand(XRegisterTag, 0);
                Raise(branch.Raise, slots.Count, CallLocation(branch.Effect, location));
            }
        }

        private sealed record ObservedArguments(
            Expr.Call Call,
            Term Level,
            Term Group,
            Term Label,
            Term Marker
        );

        private ObservedArguments? ReadObservedArguments(Expr expression, string state, out Expr[] contents)
        {
            contents = [];
            if (expression is not Expr.Call { Module: not null, Arguments: [var level, var group, var label, var list] } call
                || !TryResolveOrdinaryCallTarget(call, out _)
                || ProperItems(list) is not [var marker, Expr.Variable context, var first, var second]
                || context.Name != state || !TryFoldSourceConstant(level, out var severity)
                || !TryFoldSourceConstant(group, out var category) || !TryFoldSourceConstant(label, out var text)
                || !TryFoldSourceConstant(marker, out var prefix))
            {
                return null;
            }

            contents = [first, second];

            return new(
                call,
                severity,
                category,
                text,
                prefix
            );
        }

        private void EmitObservation(ObservedArguments observation, int context, Action? release = null)
        {
            owner.Op(PutList, YRegisterTag, context);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(observation.Marker);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.EmitConstant(observation.Group, 1);
            owner.EmitConstant(observation.Label, 2);
            release?.Invoke();
            owner.EmitConstant(observation.Level, 0);
            owner.EmitCallLine(observation.Call, location);
            Call(observation.Call.Module, observation.Call.Function, observation.Call.Arguments.Count);
        }

        private bool TryEmitMeasuredAlternatives(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Tuple fields, Value: Expr.Variable source } match,
                        Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            {
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom variant }, Pattern.Variable list] }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable checkedList] } check,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.GreaterOrEqual,
                                        Left: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable measured] } length,
                                        Right: Expr.Literal { Value: Integer minimum }
                                    }
                                },
                                Body: Expr.Case
                                {
                                    Value: Expr.Call { Module: null, DynamicRemote: false } reduce,
                                    Clauses: [var within, var beyond]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                Body: Expr.Sequence { Items: [var direct, var wrapped, var send] }
                            }
                        ]
                        }
                    ]
                    }
                }]
                || !ReadEventState(alias, out var state, out var configuration)
                || configuration is not [Pattern.Literal { Value: Atom config }, ..] || fields.Items is not [Pattern.Literal { Value: Atom record }, ..]
                || configuration.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || fields.Items.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || configuration.Skip(1).OfType<Pattern.Variable>().Where(p => !IsWildcard(p)).ToArray() is not [var limit]
                || fields.Items.Skip(1).OfType<Pattern.Variable>().Where(p => !IsWildcard(p)).ToArray() is not [var part]
                || selected.Name != part.Name || source.Name != input.Name || checkedList.Name != list.Name || measured.Name != list.Name
                || !owner.ResolvesErlangBif(check) || !owner.ResolvesErlangBif(length)
                || !MatchesVariables(reduce.Arguments, state, list)
                || !HasProvenRecordInput(
                    function,
                    0,
                    config.Name,
                    configuration.Count
                )
                || !ReadMeasuredPair(reduce, out long? upper))
            {
                return false;
            }

            if (within is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable size, Pattern.Variable items] }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable lhs,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Variable rhs,
                            Right: Expr.Literal { Value: Integer overhead }
                        }
                    },
                    Body: Expr.Sequence
                    {
                        Items: [var observed, Expr.Match
                        {
                            Pattern: Pattern.Variable payload,
                            Value: Expr.Tuple { Items: [Expr.Literal replacement, Expr.Variable value] }
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable changed, Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable target,
                                Fields: [{ Value: Expr.Variable assigned } field]
                            } update
                        }, var convert, var packet, var finish]
                    }
                }
                || lhs.Name != size.Name || rhs.Name != limit.Name || value.Name != items.Name || target.Name != input.Name
                || field.Index < 1 || update.Name != record.Name || update.Arity != fields.Items.Count || assigned.Name != payload.Name
                || beyond is not
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable count, Pattern.Variable rest] }],
                    Body: Expr.Sequence { Items: [var overflow, Expr.Call { Module: null, DynamicRemote: false } split] }
                }
                || !MatchesVariables(
                    split.Arguments,
                    state,
                    input,
                    rest
                ) || !entries.ContainsKey((split.Function, 3))
                || !DistinctBindings(
                    state,
                    input,
                    limit,
                    part,
                    list,
                    size,
                    items,
                    payload,
                    changed
                )
                || !DistinctBindings(
                    state,
                    input,
                    limit,
                    part,
                    list,
                    count,
                    rest
                )
                || ReadReport(observed, size) is not { } small || ReadReport(overflow, count) is not { } large
                || ReadConversion(
                    direct,
                    wrapped,
                    send,
                    input,
                    [state, input, limit, part]
                ) is not { } unchanged
                || ReadConversion(
                    convert,
                    packet,
                    finish,
                    changed,
                    [state, input, limit, part, list, size, items, payload, changed]
                ) is not { } modified)
            {
                return false;
            }

            const int frame = 3;
            const int pair = 2;
            int excessive = Label();
            int ordinary = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                1,
                fields.Items.Count,
                record,
                invalid
            );
            owner.EmitTuplePart(1, fields.Items.ToList().IndexOf(part), 2);
            EmitDetailRecordTest(
                2,
                pair,
                variant,
                ordinary
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.Op(IsList, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 2);
            owner.Op(GcBifOne, LabelTag, ordinary);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
            owner.EmitTypedRegister(2, ProperListTypeBits);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsGreaterOrEqual, LabelTag, ordinary);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.LiteralOperand(minimum);

            EmitFrameAllocation(3, frame);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(reduce, location);
            Call(null, reduce.Function, 2);
            EmitSavedTuplePart(
                2,
                configuration.ToList().IndexOf(limit),
                XRegisterTag,
                1
            );
            owner.EmitTuplePart(0, 0, 2);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            // A failed guard, including a non-numeric bound, takes the
            // second pair alternative with both original projections live.
            owner.Op(GcBifTwo, LabelTag, excessive);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Minus, 2));
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(overhead);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, excessive);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                upper
            );
            Report(small);
            EmitOwnedRecordHeap(pair + 1 + update.Arity + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, pair);
            owner.LiteralOperand(replacement.Value);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                1,
                1,
                [(field.Index, XRegisterTag, 0, null)],
                operandType: TupleTypeBits,
                forceCopy: true
            );
            TrimDetailFrame(frame - 1, 1);
            owner.MoveToX0(YRegisterTag, 0);
            modified();

            Mark(excessive);
            Report(large);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 2);
            EmitTailLocal(owner.LocalCallTarget(split.Function, 3, entries[(split.Function, 3)]), 3, frame);
            Mark(ordinary);
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(0, 0);
            unchanged();
            Mark(invalid);
            owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;

            ObservedArguments? ReadReport(Expr expression, Pattern.Variable variable) =>
                ReadObservedArguments(expression, state.Name, out var args) is { } observation
                && MatchesVariables(args, variable, limit) ? observation : null;

            void Report(ObservedArguments observation)
            {
                EmitOwnedRecordHeap(4 * ConsHeapWords, 3);
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Op(PutList, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitObservation(observation, 2);
            }

            Action? ReadConversion(
                Expr a,
                Expr b,
                Expr c,
                Pattern.Variable argument,
                Pattern.Variable[] environment
            )
            {
                if (a is not Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call call }
                    || b is not Expr.Match
                    {
                        Pattern: Pattern.Variable product, Value: Expr.Tuple
                        { Items: [Expr.Literal tag, Expr.Variable converted] }
                    }
                    || c is not Expr.Call { Module: null, DynamicRemote: false } tail
                    || !DistinctBindings([.. environment, result, product]) || converted.Name != result.Name
                    || !MatchesVariables(call.Arguments, state, argument) || !TryResolveOrdinaryCallTarget(call, out var module)
                    || !MatchesVariables(tail.Arguments, state, product) || !entries.TryGetValue((tail.Function, 2), out int entry))
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitCallLine(call, location);
                    Call(module, call.Function, 2);
                    EmitOwnedRecordHeap(pair + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, pair, 1);
                    owner.LiteralOperand(tag.Value);
                    owner.Operand(XRegisterTag, 0);
                    owner.MoveToX0(YRegisterTag, 0);
                    EmitTailLocal(owner.LocalCallTarget(tail.Function, 2, entry), 2, 1);
                };
            }
        }

        private bool ReadMeasuredPair(Expr.Call call, out long? upper)
        {
            upper = null;
            var key = (call.Function, call.Arguments.Count);
            if (owner.IsDeclaredNative(key) || !localFunctions.TryGetValue(key, out var producer)
                || producer.Clauses is not [{ Guard: null } row])
            {
                return false;
            }

            if (row.Body is Expr.Tuple
                {
                    Items: [Expr.Call
                    { Function: AutoImportNames.Length or AutoImportNames.ByteSize, Arguments.Count: 1 } size, _]
                }
                && owner.ResolvesErlangBif(size))
            {
                upper = MaximumBitSize;

                return true;
            }

            if (row.Body is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 4 } loop
                || !localFunctions.TryGetValue((loop.Function, 4), out var fold))
            {
                return false;
            }

            // Use the same closed caller and nonreturning error proof as
            // emission, without reserving labels or writing instructions.
            var analyzer = new GeneralEmitter(
                owner,
                entries,
                localFunctions,
                location,
                0,
                lexicalOwner: fold
            );

            return analyzer.TryEmitCaughtBinaryFold(fold, analyzeOnly: true);
        }

        private bool TryEmitObservedApply(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable method,
                    Pattern.Variable data, Pattern.Variable extra], Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Pattern.Tuple tuple, Value: Expr.Variable origin } match, ..,
                        var observe, Expr.Match
                        {
                            Pattern: Pattern.Variable binding,
                            Value: Expr.List { Items: [Expr.Variable head, Expr.Variable second], Tail: Expr.Variable tail }
                        },
                        Expr.Case
                        {
                            Value: Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    Function: AutoImportNames.Apply, DynamicRemote: false,
                                    Arguments: [Expr.Variable module, Expr.Variable name, Expr.Variable arguments]
                                } apply
                            },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom accepted }],
                                Body: Expr.Tuple { Items: [Expr.Literal success, Expr.Variable original] }
                            }, ..]
                        } choice]
                    } sequence
                    }]
                || sequence.Items.Skip(1).SkipLast(3).Any(item => item is not Expr.Literal)
                || tuple.Items is not [Pattern.Literal { Value: Atom record }, ..]
                || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || tuple.Items.Skip(1).OfType<Pattern.Variable>().Where(v => !IsWildcard(v)).ToArray() is not [var target, var handle]
                || !DistinctBindings(
                    state,
                    method,
                    data,
                    extra,
                    target,
                    handle,
                    binding
                )
                || origin.Name != state.Name || head.Name != handle.Name || second.Name != data.Name || tail.Name != extra.Name
                || !IsApplyBif(apply) || module.Name != target.Name || name.Name != method.Name
                || arguments.Name != binding.Name || original.Name != data.Name
                || ReadObservedArguments(observe, state.Name, out var values) is not { } start
                || !TaggedValue(values[0], data, out var dataTag) || !TaggedValue(values[1], method, out var functionTag)
                || choice.Clauses.Count < 4)
            {
                return false;
            }

            const int payload = 0;
            const int handleSlot = 1;
            const int dataSlot = 2;
            const int methodSlot = 3;
            const int stateSlot = 4;
            const int token = 5;
            const int frame = token + 1;
            const int pair = 2;
            const int pairWords = pair + 1;
            const int prefixWords = 4 * ConsHeapWords + pairWords;
            var alternatives = new Dictionary<Atom, Action>();
            Action? otherwise = null;
            foreach (var branch in choice.Clauses.Skip(1))
            {
                if (!ReadAlternative(branch))
                {
                    return false;
                }
            }

            if (otherwise is null || alternatives.Count < 2)
            {
                return false;
            }

            int handler = Label();
            int scalar = Label();
            int fallback = Label();
            int invalid = Label();
            var tags = alternatives.Keys.ToList();
            tags.Sort((a, b) => TermOrder.Compare(a, b, exact: true));
            var labels = tags.ToDictionary(tag => tag, _ => Label());
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                record,
                invalid
            );
            EmitFrameAllocation(function.Arity, frame, prefixWords + pairWords);
            EmitFrameInitialization(0, dataSlot);
            SaveOutgoingX(2, dataSlot);
            SaveOutgoingX(1, methodSlot);
            SaveOutgoingX(0, stateSlot);
            SaveOutgoingX(3, token);
            Tagged(
                functionTag,
                XRegisterTag,
                1,
                0
            );
            Observe(
                start,
                dataTag,
                true,
                null
            );
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitSavedTuplePart(
                stateSlot,
                tuple.Items.ToList().IndexOf(handle),
                YRegisterTag,
                handleSlot
            );
            owner.Op(PutList, YRegisterTag, dataSlot);
            owner.Operand(YRegisterTag, token);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, YRegisterTag, handleSlot);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EnterCatch(token, handler);
            EmitSavedTuplePart(
                stateSlot,
                tuple.Items.ToList().IndexOf(target),
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                YRegisterTag,
                methodSlot,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(apply, location);
            Call(ErlangModuleNames.Module, apply.Function, apply.Arguments.Count);
            EndCatch(token, handler);
            EmitCaughtPairSelection(
                token,
                payload,
                fallback,
                tags,
                labels,
                scalar
            );
            foreach (var tag in tags.AsEnumerable().Reverse())
            {
                Mark(labels[tag]);
                alternatives[tag]();
            }
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(YRegisterTag, token);
            owner.LiteralOperand(accepted);
            EmitOwnedRecordHeap(pairWords, 0);
            Tagged(
                success.Value,
                YRegisterTag,
                dataSlot,
                0
            );
            owner.EmitFrameReturn(frame);
            Mark(fallback);
            otherwise();
            Mark(invalid);
            owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            static bool TaggedValue(Expr expression, Pattern.Variable variable, out Term tag)
            {
                if (expression is Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable value] } && value.Name == variable.Name)
                {
                    tag = literal.Value;

                    return true;
                }
                tag = null!;

                return false;
            }

            void Tagged(
                Term tag,
                int register,
                int index,
                int destination
            )
            {
                owner.EmitTupleHeader(XRegisterTag, pair, destination);
                owner.LiteralOperand(tag);
                owner.Operand(register, index);
            }

            void Observe(
                ObservedArguments observation,
                Term tag,
                bool initial,
                Action? release,
                bool reuse = false
            )
            {
                owner.Op(PutList, reuse ? YRegisterTag : XRegisterTag, reuse ? token : 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
                Tagged(
                    tag,
                    initial ? XRegisterTag : YRegisterTag,
                    initial ? 2 : dataSlot,
                    1
                );
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitObservation(observation, stateSlot, release);
            }

            bool ReadAlternative(Clause branch)
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [var pattern],
                        Body: Expr.Sequence
                        {
                            Items: [.., Expr.Tuple
                            {
                                Items: [Expr.Literal outer, Expr.Tuple
                                { Items: [Expr.Literal inner, Expr.Variable returned] }]
                            }]
                        } body
                    }
                    || otherwise is not null)
                {
                    return false;
                }

                Pattern.Variable? whole = null;
                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out whole, out var shape) || shape is not Erlang.Pattern.Tuple)
                    {
                        return false;
                    }
                    pattern = shape;
                }

                Atom? key = null;
                Pattern.Variable reason;
                int reasonSlot;
                if (pattern is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom atom }, Pattern.Variable value] })
                {
                    key = atom;
                    reason = value;
                    reasonSlot = payload;
                }
                else if (pattern is Pattern.Variable any)
                {
                    reason = any;
                    reasonSlot = token;
                }
                else
                {
                    return false;
                }

                if (!DistinctBindings(
                    state,
                    method,
                    data,
                    extra,
                    target,
                    handle,
                    binding,
                    reason
                )
                    || whole is not null && !DistinctBindings(
                        state,
                        method,
                        data,
                        extra,
                        target,
                        handle,
                        binding,
                        reason,
                        whole
                    )
                    || returned.Name != reason.Name && returned.Name != whole?.Name)
                {
                    return false;
                }

                Expr.Call? before = null;
                Expr.Call? diagnostic = null;
                int field = 0;
                Term? text = null;
                Expr effect;
                if (body.Items is [var report, _])
                {
                    effect = report;
                }
                else if (body.Items is [
                    Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.RecordAccess { Value: Expr.Variable receiver } access] } count,
                    var reportAfter, Expr.Call { Module: null, DynamicRemote: false, Arguments: [var format, Expr.List { Tail: null } list] } log, _]
                    && receiver.Name == state.Name && access.Arity == tuple.Items.Count && access.Name == record.Name
                    && entries.ContainsKey((count.Function, 1)) && entries.ContainsKey((log.Function, 2))
                    && MatchesVariables(
                        list.Items,
                        method,
                        handle,
                        reason
                    ) && TryFoldSourceConstant(format, out text))
                {
                    before = count;
                    field = access.Index;
                    diagnostic = log;
                    effect = reportAfter;
                }
                else
                {
                    return false;
                }

                if (ReadObservedArguments(effect, state.Name, out var args) is not { } observed
                    || !TaggedValue(args[0], data, out var kind) || !TaggedValue(args[1], reason, out var category))
                {
                    return false;
                }

                bool reuse = category.Equals(key);
                int resultSlot = returned.Name == reason.Name ? reasonSlot : token;
                if (key is null)
                {
                    otherwise = Emit;

                    return true;
                }

                return alternatives.TryAdd(key, Emit);

                void Emit()
                {
                    if (before is not null)
                    {
                        EmitSavedTuplePart(
                            stateSlot,
                            field,
                            XRegisterTag,
                            0
                        );
                        owner.EmitCallLine(before, location);
                        Call(null, before.Function, 1);
                    }

                    // The report consumes the complete result or reconstructs
                    // its alternate tag. Only subsequent uses survive its call.
                    var slots = Enumerable.Range(0, frame).ToList();
                    var live = new HashSet<int> { resultSlot };
                    if (diagnostic is not null)
                    {
                        live.UnionWith([reasonSlot, handleSlot, methodSlot]);
                    }

                    EmitOwnedRecordHeap(prefixWords + (reuse ? 0 : pairWords), 0);
                    if (!reuse)
                    {
                        Tagged(
                            category,
                            YRegisterTag,
                            reasonSlot,
                            0
                        );
                    }
                    Observe(
                        observed,
                        kind,
                        false,
                        () => TrimRemainderFrame(slots, live, highestFirst: true),
                        reuse
                    );
                    if (diagnostic is not null)
                    {
                        EmitOwnedRecordHeap(3 * ConsHeapWords, 0);
                        owner.Op(PutList, YRegisterTag, slots.IndexOf(reasonSlot));
                        owner.LiteralOperand(Nil.Value);
                        owner.Operand(XRegisterTag, 0);
                        owner.Op(PutList, YRegisterTag, slots.IndexOf(handleSlot));
                        owner.Operand(XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 0);
                        owner.Op(PutList, YRegisterTag, slots.IndexOf(methodSlot));
                        owner.Operand(XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                        TrimRemainderFrame(slots, [resultSlot], highestFirst: true);
                        owner.EmitConstant(text!, 0);
                        owner.EmitCallLine(diagnostic, CallLocation(observed.Call, location));
                        Call(null, diagnostic.Function, 2);
                    }

                    EmitOwnedRecordHeap(2 * pairWords, 0);
                    Tagged(
                        inner.Value,
                        YRegisterTag,
                        slots.IndexOf(resultSlot),
                        0
                    );
                    Tagged(
                        outer.Value,
                        XRegisterTag,
                        0,
                        0
                    );
                    owner.EmitFrameReturn(slots.Count);
                }
            }
        }

        private sealed record CaughtPairExit(
            Expr.Call Effect,
            int Field,
            Atom Tag,
            IReadOnlyList<Expr> Product,
            Term? Constant
        );

        private bool TryEmitCaughtPairContinuations(FunctionDefinition function, int failure)
        {
            if (function.Arity < 2 || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null, Patterns: [AliasPattern alias, ..] } row]
                || !ReadEventState(alias, out var state, out var fields)
                || fields is not [Pattern.Literal { Value: Atom record }, ..]
                || fields.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || row.Patterns.Skip(1).Any(item => item is not Erlang.Pattern.Variable))
            {
                return false;
            }

            IReadOnlyList<Expr> steps = row.Body is Expr.Sequence sequence ? sequence.Items : [row.Body];
            if (steps is not [.., Expr.Case
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Call
                        {
                            DynamicRemote: true,
                            Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method },
                                Expr.List { Tail: null, Items: [Expr.Variable firstArg, Expr.Variable middleArg, Expr.Variable lastArg] }]
                        } invoke
                    }
                } decision] || decision.Clauses is not [
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable result] }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Variable output] }
                } success,
                    ..,
                { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, Pattern.Variable reason] }] } rejected,
                { Guard: null, Patterns: [Pattern.Variable other] } fallback]
                || !ok.Equals(returned) || result.Name != output.Name || ok.Equals(error))
            {
                return false;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal);

            bool Bind(Pattern.Variable variable) => variable.Name != VariableScopeNames.Wildcard && bound.Add(variable.Name);

            bool Fresh(Pattern.Variable variable) => variable.Name != VariableScopeNames.Wildcard && !bound.Contains(variable.Name);
            var projections = new Dictionary<string, int>(StringComparer.Ordinal);
            if (!Bind(state) || !row.Patterns.Skip(1).Cast<Pattern.Variable>().All(Bind))
            {
                return false;
            }

            for (int field = 1; field < fields.Count; field++)
            {
                var binding = (Pattern.Variable)fields[field];
                if (binding.Name != VariableScopeNames.Wildcard)
                {
                    if (!Bind(binding))
                    {
                        return false;
                    }
                    projections.Add(binding.Name, field);
                }
            }

            // A value needed by an earlier call cannot be sunk into the protected region.
            // Only projections of the dominating checked record can move across calls.
            int cursor = 0;
            Expr.Call? prepare = null;
            string input = ((Pattern.Variable)row.Patterns[^1]).Name;
            if (steps[cursor] is Expr.Match { Pattern: Pattern.Variable prepared, Value: Expr.Call call })
            {
                if (!projections.ContainsKey(middleArg.Name) || !Bind(prepared)
                    || call is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable d] }
                    || a.Name != state.Name || b.Name != middleArg.Name || d.Name != input || prepared.Name != lastArg.Name
                    || !entries.ContainsKey((call.Function, call.Arguments.Count)))
                {
                    return false;
                }
                cursor++;
                prepare = call;
            }
            else if (lastArg.Name != input)
            {
                return false;
            }

            Expr.Call? observe = null;
            Term[] constants = [];
            if (steps[cursor] is Expr.Call notification)
            {
                if (row.Patterns is not [_, Pattern.Variable context, _]
                    || notification is not
                    {
                        Module: not null, Arguments: [var level, var category, Expr.Variable subject,
                        var contents]
                    }
                    || ProperItems(contents) is not [var marker, Expr.Variable source, Expr.Variable current]
                    || !TryResolveOrdinaryCallTarget(notification, out _)
                    || subject.Name != context.Name || source.Name != state.Name || current.Name != lastArg.Name
                    || !TryFoldSourceConstant(level, out var first) || !TryFoldSourceConstant(category, out var second)
                    || !TryFoldSourceConstant(marker, out var third))
                {
                    return false;
                }

                constants = [first, second, third];
                observe = notification;
                cursor++;
            }
            else if (prepare is not null || row.Patterns.Count != 2)
            {
                return false;
            }

            bool CheckedField(Expr.RecordAccess access) => access.Value is Expr.Variable v && v.Name == state.Name
                && access.Name == record.Name && access.Arity == fields.Count && access.Index > 0 && access.Index < fields.Count;
            for (; cursor < steps.Count - 1; cursor++)
            {
                if (steps[cursor] is not Expr.Match { Pattern: Pattern.Variable name, Value: Expr.RecordAccess read }
                    || !CheckedField(read) || !Bind(name))
                {
                    return false;
                }

                projections.Add(name.Name, read.Index);
            }

            if (!projections.ContainsKey(target.Name) || !projections.ContainsKey(firstArg.Name)
                || !projections.ContainsKey(middleArg.Name) || projections.Count != 3
                || projections.Values.Distinct().Count() != projections.Count
                || new[] { target.Name, firstArg.Name, middleArg.Name }.Distinct().Count() != projections.Count
                || !Fresh(result) || !Fresh(reason) || !Fresh(other)
                || success.Guard is not null && (success.Guard is not Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable check]
                } guard || check.Name != result.Name || !owner.ResolvesErlangBif(guard)))
            {
                return false;
            }

            CaughtPairExit? ReadExit(Expr body, string? binding)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.RecordAccess read] } effect, ..,
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple { Items: [.., Expr.Variable tail] } product] }]
                    } seq || !CheckedField(read) || !entries.ContainsKey((effect.Function, 1)))
                {
                    return null;
                }

                Term? constant = null;
                if (binding is null)
                {
                    if (seq.Items is not [_, Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Literal literal }, _]
                        || !Fresh(value) || value.Name != tail.Name)
                    {
                        return null;
                    }
                    constant = literal.Value;
                }
                else if (seq.Items.Count != 2 || tail.Name != binding)
                {
                    return null;
                }

                return new(
                    effect,
                    read.Index,
                    tag,
                    product.Items,
                    constant
                );
            }

            if (ReadExit(rejected.Body, reason.Name) is not { } bad || ReadExit(fallback.Body, other.Name) is not { } any)
            {
                return false;
            }

            var tags = new List<Atom> { ok, error };
            Atom? nested = null;
            Term? special = null;
            Term? identity = null;
            Term? exact = null;
            CaughtPairExit? caught = null;
            int index = 1;
            if (decision.Clauses[index] is
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom exception }, Pattern.Tuple
                        { Items: [Pattern.Literal { Value: Atom inner }, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }]
                    }]
                } match)
            {
                if (tags.Contains(exception))
                {
                    return false;
                }

                tags.Add(exception);
                nested = inner;
                if (!TryFoldSourceConstant(match.Body, out special) && (caught = ReadExit(match.Body, null)) is null)
                {
                    return false;
                }
                index++;
            }

            if (decision.Clauses[index] is { Guard: null, Patterns: [AliasPattern literal], Body: Expr.Variable same })
            {
                if (!ReadEventState(literal, out var aliasName, out var pair)
                    || !Fresh(aliasName) || aliasName.Name != same.Name
                    || pair is not [Pattern.Literal { Value: Atom key }, Pattern.Literal expected] || !key.Equals(error))
                {
                    return false;
                }

                exact = expected.Value;
                identity = new TupleTerm([key, exact]);
                index++;
            }

            if (index != decision.Clauses.Count - 2)
            {
                return false;
            }

            // Reserve the tag before allocating intervals (beam_ssa_pre_codegen).
            // At catch_end the entire value takes the tag's place. The payload
            // interferes with it because any failed guard still needs the original.
            var retained = new HashSet<string>(StringComparer.Ordinal);
            foreach (var branch in new[] { bad, any, caught }.OfType<CaughtPairExit>())
            {
                bool list = false;
                foreach (var part in branch.Product.SkipLast(1))
                {
                    if (part is Expr.List { Tail: null, Items.Count: > 0 } items && !list)
                    {
                        list = true;
                        if (!items.Items.All(Capture))
                        {
                            return false;
                        }
                    }
                    else if (!Capture(part))
                    {
                        return false;
                    }
                }

                if (!list)
                {
                    return false;
                }
            }

            bool Capture(Expr item)
            {
                if (item is Expr.Literal)
                {
                    return true;
                }
                if (item is not Expr.Variable v || v.Name != lastArg.Name && !projections.ContainsKey(v.Name))
                {
                    return false;
                }

                retained.Add(v.Name);

                return true;
            }

            if (!retained.Contains(lastArg.Name) || !retained.Contains(target.Name) || !retained.Contains(firstArg.Name))
            {
                return false;
            }

            bool retainMiddle = retained.Contains(middleArg.Name);
            var slots = new Dictionary<string, int>(StringComparer.Ordinal);
            // Use logical Y indices until every interval has a home. A context
            // consumed by the prefix ends before the tag starts at index zero.
            int next = 1;

            void Reserve(string name) => slots.Add(name, next++);


            if (prepare is not null)
            {
                slots.Add(((Pattern.Variable)row.Patterns[1]).Name, 0);
            }
            Reserve(state.Name);
            if (prepare is not null)
            {
                Reserve(middleArg.Name);
            }
            Reserve(lastArg.Name);
            foreach (var item in projections.OrderBy(pair => pair.Value))
            {
                if (!slots.ContainsKey(item.Key) && retained.Contains(item.Key))
                {
                    Reserve(item.Key);
                }
            }

            int payload = prepare is not null && !retainMiddle ? slots[middleArg.Name] : next++;
            int frame = next;
            int token = frame - 1;

            int SlotOf(string name) => token - slots[name];
            int stateSlot = SlotOf(state.Name);
            payload = token - payload;
            int handler = Label();
            int fallbackLabel = Label();
            tags.Sort((left, right) => TermOrder.Compare(left, right, exact: true));
            var labels = tags.ToDictionary(tag => tag, _ => Label());

            void Restore(string name, int x) => owner.MoveRegister(
                YRegisterTag,
                SlotOf(name),
                XRegisterTag,
                x
            );

            void Extract(string name, int x)
            {
                owner.Op(GetTupleElement, XRegisterTag, x);
                owner.Operand(BeamWire.UnsignedTag, projections[name]);
                owner.Operand(YRegisterTag, SlotOf(name));
            }

            EmitDetailRecordTest(
                0,
                fields.Count,
                record,
                failure
            );
            int words = constants.Length * ConsHeapWords;
            EmitFrameAllocation(function.Arity, frame, prepare is null ? words : 0);
            var initialized = new HashSet<int> { stateSlot };
            if (prepare is not null)
            {
                initialized.Add(token);
                initialized.Add(SlotOf(middleArg.Name));
            }
            else
            {
                initialized.Add(SlotOf(lastArg.Name));
                if (observe is null)
                {
                    initialized.UnionWith(projections.Keys.Where(retained.Contains).Select(SlotOf));
                    initialized.Add(token);
                }
            }

            WriteFrameInitialization(owner.instructions, Enumerable.Range(0, frame).Except(initialized).ToArray());
            if (prepare is not null)
            {
                SaveOutgoingX(0, stateSlot);
                SaveOutgoingX(1, token);
                Extract(middleArg.Name, 0);
                Restore(middleArg.Name, 1);
                owner.EmitCallLine(prepare, location);
                Call(null, prepare.Function, prepare.Arguments.Count);
                EmitOwnedRecordHeap(words, 1);
            }
            else
            {
                SaveOutgoingX(function.Arity - 1, SlotOf(lastArg.Name));
                SaveOutgoingX(0, stateSlot);
            }

            if (observe is not null)
            {
                int scratch = prepare is null ? 0 : 1;
                owner.Op(PutList, XRegisterTag, prepare is null ? function.Arity - 1 : 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, scratch);
                owner.Op(PutList, YRegisterTag, stateSlot);
                owner.Operand(XRegisterTag, scratch);
                owner.Operand(XRegisterTag, scratch);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(constants[2]);
                owner.Operand(XRegisterTag, scratch);
                owner.Operand(XRegisterTag, 3);
                if (prepare is not null)
                {
                    SaveOutgoingX(0, SlotOf(lastArg.Name));
                    owner.MoveRegister(
                        YRegisterTag,
                        token,
                        XRegisterTag,
                        2
                    );
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                }
                owner.EmitConstant(constants[1], 1);
                if (prepare is not null)
                {
                    EmitFrameInitialization(token, frame);
                }
                owner.EmitConstant(constants[0], 0);
                owner.EmitCallLine(observe, location);
                Call(observe.Module, observe.Function, observe.Arguments.Count);
            }

            foreach (var field in projections.OrderBy(pair => pair.Value))
            {
                if (field.Key == middleArg.Name && (prepare is not null || !retainMiddle))
                {
                    continue;
                }

                if (observe is null)
                {
                    Extract(field.Key, 0);
                }
                else
                {
                    EmitSavedTuplePart(
                        stateSlot,
                        field.Value,
                        YRegisterTag,
                        SlotOf(field.Key)
                    );
                }
            }

            EnterCatch(token, handler);
            if (observe is null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                if (retainMiddle)
                {
                    Restore(middleArg.Name, 1);
                }
                else
                {
                    owner.EmitTuplePart(0, projections[middleArg.Name], 1);
                }
                Restore(target.Name, 3);
            }
            else
            {
                if (!slots.ContainsKey(middleArg.Name))
                {
                    EmitSavedTuplePart(
                        stateSlot,
                        projections[middleArg.Name],
                        XRegisterTag,
                        1
                    );
                }
                Restore(target.Name, 3);
                Restore(lastArg.Name, 2);
                if (slots.ContainsKey(middleArg.Name))
                {
                    Restore(middleArg.Name, 1);
                }
            }

            owner.EmitConstant(method, 4);
            if (prepare is not null && !retainMiddle)
            {
                EmitFrameInitialization(payload, payload + 1);
            }
            Restore(firstArg.Name, 0);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            EndCatch(token, handler);
            EmitCaughtPairSelection(
                token,
                payload,
                fallbackLabel,
                tags,
                labels
            );

            foreach (var tag in tags.AsEnumerable().Reverse())
            {
                Mark(labels[tag]);
                if (tag.Equals(ok))
                {
                    if (success.Guard is not null)
                    {
                        owner.Op(IsBinary, LabelTag, fallbackLabel);
                        owner.Operand(YRegisterTag, payload);
                    }
                    owner.MoveToX0(YRegisterTag, token);
                    owner.EmitFrameReturn(frame);
                }
                else if (tag.Equals(error))
                {
                    if (exact is not null)
                    {
                        int general = Label();
                        owner.Op(ExactEqualTest, LabelTag, general);
                        owner.Operand(YRegisterTag, payload);
                        owner.LiteralOperand(exact);
                        owner.EmitConstant(identity!, 0);
                        owner.EmitFrameReturn(frame);
                        Mark(general);
                    }
                    Exit(bad, payload);
                }
                else
                {
                    owner.EmitRecordTest(
                        fallbackLabel,
                        YRegisterTag,
                        payload,
                        nested!,
                        2
                    );
                    if (caught is not null)
                    {
                        Exit(caught, payload);
                    }
                    else
                    {
                        owner.EmitConstant(special!, 0);
                        owner.EmitFrameReturn(frame);
                    }
                }
            }

            Mark(fallbackLabel);
            Exit(any, token);
            owner.closedCatchFrames.Add((function.Name, function.Arity));

            return true;

            void Exit(CaughtPairExit branch, int reasonSlot)
            {
                EmitSavedTuplePart(
                    stateSlot,
                    branch.Field,
                    XRegisterTag,
                    0
                );
                EmitFrameInitialization(stateSlot, branch.Constant is null ? stateSlot + 1 : frame);
                owner.EmitCallLine(branch.Effect, location);
                Call(null, branch.Effect.Function, 1);
                var args = branch.Product.OfType<Expr.List>().Single().Items;
                EmitOwnedRecordHeap(args.Count * ConsHeapWords + branch.Product.Count + 1 + 3, 0);
                bool first = true;
                foreach (var arg in args.Reverse())
                {
                    owner.instructions.WriteByte(PutList);
                    Operand(arg);
                    if (first)
                    {
                        owner.LiteralOperand(Nil.Value);
                        first = false;
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    owner.Operand(XRegisterTag, 0);
                }

                owner.EmitTupleHeader(XRegisterTag, branch.Product.Count);
                foreach (var item in branch.Product.SkipLast(1))
                {
                    Operand(item);
                }
                if (branch.Constant is null)
                {
                    owner.Operand(YRegisterTag, reasonSlot);
                }
                else
                {
                    owner.LiteralOperand(branch.Constant);
                }
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(branch.Tag);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }

            void Operand(Expr item)
            {
                if (item is Expr.Variable value)
                {
                    owner.Operand(YRegisterTag, SlotOf(value.Name));
                }
                else if (item is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }
        }

        private sealed record CaughtProductArm(Atom Tag, Term? Test, CallArgumentConstructions Build);

        // Split the tuple column by arity before selecting by tag. A
        // rejected tag must leave the complete value available in X0.
        // Extract the payload once when every pair arm inspects it.
        private bool TryEmitCaughtProducts(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable module, Pattern.Variable right],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call invoke },
                        Clauses: [.., { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Tuple fallback }] arms
                    }
                }]
                || !DistinctBindings(
                    left,
                    module,
                    right,
                    other
                ) || arms.Count < 5
                || ReadColumnApply(invoke, module) is not { } apply || !MatchesVariables(apply.Args, left, right))
            {
                return false;
            }

            var saved = new Dictionary<string, int> { [left.Name] = 2, [module.Name] = 1, [right.Name] = 0 };
            var results = new List<CaughtProductArm>();
            Atom? identity = null;
            foreach (Clause arm in arms.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } pattern], Body: Expr.Tuple value })
                {
                    return false;
                }
                if (pattern.Items.Count == 3 && pattern.Items[1] is Pattern.Variable a && pattern.Items[2] is Pattern.Variable b
                    && identity is null && DistinctBindings(
                        left,
                        module,
                        right,
                        a,
                        b
                    ) && ReturnsMatchedValue(pattern, value))
                {
                    identity = tag;
                    continue;
                }

                var inputs = new Dictionary<string, int>();
                Term? test = null;
                if (pattern.Items.Count != 2 || results.Any(row => row.Tag.Equals(tag)))
                {
                    return false;
                }
                if (pattern.Items[1] is Pattern.Variable variable && DistinctBindings(
                    left,
                    module,
                    right,
                    variable
                ))
                {
                    inputs.Add(variable.Name, 2);
                }
                else if (pattern.Items[1] is Pattern.Literal literal)
                {
                    test = literal.Value;
                }
                else
                {
                    return false;
                }

                if (ReadCallArgumentConstructions(
                    [value],
                    -1,
                    saved,
                    inputs: inputs
                ) is not { } build || test is null && build.Live != 3)
                {
                    return false;
                }
                results.Add(new(tag, test, build));
            }

            if (identity is null || ReadCallArgumentConstructions(
                [fallback],
                -1,
                saved,
                inputs: new Dictionary<string, int> { [other.Name] = 0 }
            ) is not { } reject)
            {
                return false;
            }

            int handler = Label();
            int triple = Label();
            int pair = Label();
            int miss = Label();
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            EnterCatch(3, handler);
            owner.EmitConstant(apply.Method, 3);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedApply(
                invoke,
                2,
                null,
                location
            );
            EndCatch(3, handler);
            owner.EmitTupleArityDispatch(miss, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            EmitColumnComparison(1, identity, miss);
            owner.EmitFrameReturn(4);
            Mark(pair);
            EmitMailboxFields(2, keepMessage: true);
            var columns = results.OrderBy(r => r.Tag, Comparer<Atom>.Create(AtomDispatchOrder.Compare))
                .Select(row => (Row: row, Target: Label())).ToArray();
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.EmitMembershipSelectTable(miss, columns.Select(col => ((Term)col.Row.Tag, col.Target)).ToArray());
            foreach (var (row, target) in columns.Reverse())
            {
                Mark(target);
                if (row.Test is { } test)
                {
                    EmitColumnComparison(2, test, miss);
                }
                EmitCallArgumentConstructions(row.Build, -1);
                owner.EmitFrameReturn(4);
            }
            Mark(miss);
            EmitCallArgumentConstructions(reject, -1);
            owner.EmitFrameReturn(4);

            return true;
        }

        // A caught call produces the notification as well as the value
        // returned by the continuation. Keep that value in the consumed
        // catch slot instead of spilling all original arguments.
        private bool TryEmitCaughtNotification(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable tag, Pattern.Variable to, Pattern.Variable a, Pattern.Variable b, Pattern.Variable c,
                    Pattern.Variable d, Pattern.Variable e],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call invoke },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable pid, Pattern.Variable state] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                                    Right: Expr.Tuple
                                    {
                                        Items: [Expr.Variable token, Expr.Tuple
                                        {
                                            Items: [Expr.Literal reply, Expr.Call { Function: AutoImportNames.Self, Arguments: [], DynamicRemote: false } self]
                                        }]
                                    }
                                } send,
                            Expr.Call loop]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable other],
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                Right: Expr.Tuple { Items: [Expr.Variable key, Expr.Variable result] }
                            } propagate
                        }]
                    }
                }]
                || !DistinctBindings(
                    tag,
                    to,
                    a,
                    b,
                    c,
                    d,
                    e,
                    pid,
                    state
                ) || !DistinctBindings(
                    tag,
                    to,
                    a,
                    b,
                    c,
                    d,
                    e,
                    other
                )
                || !MatchesVariables(
                    invoke.Arguments,
                    a,
                    b,
                    c,
                    d,
                    e
                ) || !HasOrdinaryClosedTryTarget(invoke)
                || !MatchesVariables(
                    loop.Arguments,
                    to,
                    pid,
                    b,
                    state
                ) || !HasOrdinaryClosedTryTarget(loop)
                || !owner.ResolvesErlangBif(self) || to.Name != recipient.Name || target.Name != to.Name
                || key.Name != tag.Name || token.Name != tag.Name || result.Name != other.Name)
            {
                return false;
            }

            int handler = Label();
            int fail = Label();
            EmitFrameAllocation(7, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            EnterCatch(3, handler);
            CopyColumnX(3, 1);
            CopyColumnX(5, 3);
            CopyColumnX(2, 0);
            CopyColumnX(4, 2);
            CopyColumnX(6, 4);
            var at = EmitBranchCall(invoke, location);
            EndCatch(3, handler);
            SaveOutgoingX(0, 3);
            owner.Op(IsTaggedTuple, LabelTag, fail);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.LiteralOperand(ok);
            EmitOwnedRecordHeap(6, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reply.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            var live = new Dictionary<string, int> { [b.Name] = 0, [to.Name] = 1, [state.Name] = 3 };
            int frame = CompactCallSlots(live, 4);
            ReloadOutgoingY(live[to.Name], 0);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            EmitSavedRecordField(live[state.Name], 1, 1);
            EmitSavedRecordField(live[state.Name], 2, 3);
            ReloadOutgoingY(live[b.Name], 2);
            ReloadOutgoingY(live[to.Name], 0);
            EmitTailLocal(owner.LocalCallTarget(loop.Function, 4, entries[(loop.Function, 4)]), 4, frame);
            Mark(fail);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 3);
            ReloadOutgoingY(1, 0);
            owner.EmitArithmeticLine(propagate.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(4);

            return true;
        }

        private bool TryEmitRetainedProduct(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable type, Pattern.Variable module, Pattern.Variable argument, Pattern.Variable first, Pattern.Variable last],
                    Body: Expr.Case
                    {
                        Value: Expr.Call open,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item, Pattern.Variable value] } pattern],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Call { DynamicRemote: false, Function: AutoImportNames.Link } link,
                            Expr.Case
                                {
                                    Value: Expr.Call invoke,
                                    Clauses: [
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom accepted }], Body: Expr.Tuple rebuilt },
                                    {
                                        Guard: null, Patterns: [Pattern.Variable error],
                                        Body: Expr.Sequence
                                        {
                                            Items: [Expr.Call { DynamicRemote: false, Function: AutoImportNames.Unlink } unlink, Expr.Variable result]
                                        }
                                    }]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable same }]
                    }
                }]
                || !DistinctBindings(
                    type,
                    module,
                    argument,
                    first,
                    last,
                    item,
                    value,
                    error
                )
                || !DistinctBindings(
                    type,
                    module,
                    argument,
                    first,
                    last,
                    other
                ) || same.Name != other.Name || result.Name != error.Name
                || !MatchesVariables(
                    open.Arguments,
                    type,
                    module,
                    argument
                ) || !HasOrdinaryClosedTryTarget(open)
                || !MatchesVariables(link.Arguments, item) || !owner.ResolvesErlangBif(link)
                || !MatchesVariables(
                    invoke.Arguments,
                    first,
                    type,
                    last
                ) || !TryResolveOrdinaryCallTarget(invoke, out _)
                || !MatchesVariables(unlink.Arguments, item) || !owner.ResolvesErlangBif(unlink)
                || !ReturnsMatchedValue(pattern, rebuilt)
                || !localFunctions[(open.Function, 3)].Clauses.All(arm => TaggedAtArity(arm.Body)))
            {
                return false;
            }

            int otherResult = Label();
            int failure = Label();
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(0, 4);
            var at = EmitBranchCall(open, location);
            SaveOutgoingX(0, 1);
            owner.Op(TestArity, LabelTag, otherResult);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(link, at);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(3, 0);
            EmitFrameInitialization(2, 5);
            at = EmitBranchCall(invoke, at);
            SaveOutgoingX(0, 4);
            EmitColumnComparison(0, accepted, failure);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(5);
            Mark(failure);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(4, 1);
            EmitBranchCall(unlink, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(otherResult);
            owner.EmitFrameReturn(5);

            return true;

            // Arity alone discriminates the desired tag only if the
            // producer returns tuples on every normal edge.
            bool TaggedAtArity(Expr expression) => expression switch
            {
                Expr.Tuple tuple => tuple.Items.Count != pattern.Items.Count
                    || tuple.Items[0] is Expr.Literal { Value: Atom name } && name.Equals(tag),
                Expr.Case choice => choice.Clauses.All(arm => TaggedAtArity(arm.Body)),
                Expr.Sequence { Items: [.., var final] } => TaggedAtArity(final),
                _ => owner.IsKnownNonreturningLocalResult(expression)
            };
        }

        // A constant field guard dominates the fallback send. Preserve
        // the message across the lookup only on the selected branch.
        private bool TryEmitGuardedRecordRelay(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable message, Pattern.Variable state],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess { Value: Expr.Variable source } access,
                                Right: Expr.Literal { Value: Atom fallback }
                            },
                            Body: Expr.Case
                            {
                                Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Whereis, Arguments: [Expr.Literal name] } lookup,
                                Clauses: [
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: Expr.Binary first },
                                {
                                    Guard: null, Patterns: [Pattern.Variable pid], Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: Expr.Variable payload
                                    } other
                                }]
                            }
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Binary direct }]
                    }
                }]
                || !DistinctBindings(message, state, pid) || source.Name != state.Name || pid.Name != to.Name || message.Name != payload.Name
                || !owner.ResolvesErlangBif(lookup) || !SameSend(
                    first,
                    access,
                    state,
                    message
                ) || !SameSend(
                    direct,
                    access,
                    state,
                    message
                )
                || !HasProvenRecordInput(
                    function,
                    1,
                    access.Name,
                    access.Arity
                ))
            {
                return false;
            }

            int plain = Label();
            int selected = Label();
            owner.EmitTuplePart(1, access.Index, 1);
            EmitColumnComparison(1, fallback, plain);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(name.Value, 0);
            var at = EmitBranchCall(lookup, location);
            EmitColumnComparison(0, missing, selected);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(fallback, 0);
            SendResult(first, 1);
            Mark(selected);
            ReloadOutgoingY(0, 1);
            SendResult(other, 1);
            Mark(plain);
            EmitFrameAllocation(2, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            SendResult(direct, 0);

            return true;

            void SendResult(Expr.Binary operation, int frame)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.instructions.WriteByte(Send);
                owner.EmitFrameReturn(frame);
            }

            static bool SameSend(
                Expr.Binary operation,
                Expr.RecordAccess field,
                Pattern.Variable owner,
                Pattern.Variable argument
            ) => operation is
            {
                Operator: ErlangOperators.Send, Left: Expr.RecordAccess { Value: Expr.Variable record } target, Right: Expr.Variable item
            } && record.Name == owner.Name && item.Name == argument.Name && target.Name == field.Name
                && target.Index == field.Index && target.Arity == field.Arity;
        }

        private bool TryEmitDeferredQueueUpdate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.Variable token, Pattern.Variable from],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call { Function: AutoImportNames.MakeRef, DynamicRemote: false, Arguments: [] } fresh
                        },
                    Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.IsProcessAlive, DynamicRemote: false, Arguments: [Expr.Variable tested] } check,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                        Right: Expr.Tuple
                                        {
                                            Items: [
                                        Expr.Call { Function: AutoImportNames.Self, DynamicRemote: false, Arguments: [] } self,
                                        Expr.Literal key, Expr.Variable sent]
                                        }
                                    } notify,
                                Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable record, Fields: [
                                            {
                                                Index: var index, Value: Expr.List
                                                {
                                                    Items: [Expr.Tuple request], Tail: Expr.Variable prior
                                                }
                                            }]
                                    } update]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } no }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                                        Right: Expr.Tuple { Items: [Expr.Variable tag, Expr.Literal error] }
                                    } reject,
                                Expr.Variable original]
                                }
                            }]
                        }]
                    }
                }] || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom kind }, ..] } tuple
                || !owner.ResolvesErlangBif(fresh) || !owner.ResolvesErlangBif(check) || !owner.ResolvesErlangBif(self)
                || tag.Name != token.Name || recipient.Name != from.Name || original.Name != state.Name
                || sent.Name != reference.Name || record.Name != state.Name || update.Name != kind.Name || update.Arity != tuple.Items.Count
                || tested.Name != target.Name || !MatchesVariables(
                    request.Items,
                    reference,
                    token,
                    from
                )
                || tuple.Items[index] is not Pattern.Variable list || list.Name != prior.Name)
            {
                return false;
            }

            int field = -1;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (i != index && !IsEffectWildcard(tuple.Items[i]))
                {
                    if (field != -1 || tuple.Items[i] is not Pattern.Variable pid || pid.Name != tested.Name
                        || !DistinctBindings(
                            state,
                            token,
                            from,
                            reference,
                            list,
                            pid
                        ))
                    {
                        return false;
                    }
                    field = i;
                }
            }
            if (field < 0 || !HasProvenRecordInput(
                function,
                0,
                kind.Name,
                tuple.Items.Count
            ))
            {
                return false;
            }

            int alive = Label();
            int dead = Label();
            int bad = Label();
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            Call(ErlangModuleNames.Module, fresh.Function, 0);
            owner.Op(GetTupleElement, YRegisterTag, 4);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(check, location);
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(bad, [(no, dead), (yes, alive)]);
            Mark(alive);
            EmitOwnedRecordHeap(4, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            var live = new Dictionary<string, int> { [reference.Name] = 0, [from.Name] = 2, [token.Name] = 3, [state.Name] = 4 };
            int frame = CompactCallSlots(live, 5);
            var previous = at;
            owner.EmitArithmeticLine(notify.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);

            // The queue field is needed only on the live edge, after send.
            // A cons constructed from its old tail cannot equal that tail.
            EmitOwnedRecordHeap(update.Arity + 1 + 4 + ConsHeapWords, 0);
            EmitSavedRecordField(live[state.Name], index, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(YRegisterTag, live[reference.Name]);
            owner.Operand(YRegisterTag, live[token.Name]);
            owner.Operand(YRegisterTag, live[from.Name]);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitStackRecordUpdate(
                update.Arity,
                live[state.Name],
                false,
                (index, XRegisterTag, 0, ConsTypeBits)
            );
            owner.EmitFrameReturn(frame);
            Mark(dead);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(error.Value);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(4, 1);
            owner.EmitArithmeticLine(reject.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(bad);
            EmitCaseEnd(at);

            return true;
        }

        private bool TryEmitReportingFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable module, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call invoke }, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                            Pattern.Literal { Value: Atom exit }, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom kind }, var unused] }]
                            }],
                            Body: Expr.Variable retained
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom same }, Pattern.Variable reason] }],
                            Body: Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.List] } report, Expr.Variable returned] }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable identity }]
                    }
                }]
                || !DistinctBindings(module, state, reason) || !DistinctBindings(module, state, other)
                || identity.Name != other.Name || !exit.Equals(same) || !IsEffectWildcard(unused)
                || retained.Name != state.Name || returned.Name != state.Name
                || ReadColumnApply(invoke, module) is not { Args: [Expr.Variable input] } apply || input.Name != state.Name
                || !TryResolveOrdinaryCallTarget(report, out _)
                || ReadCallArgumentConstructions(
                    report.Arguments,
                    -1,
                    new Dictionary<string, int> { [state.Name] = 0, [module.Name] = 1 },
                    inputs: new Dictionary<string, int> { [reason.Name] = 0 },
                    stageConsOperands: true,
                    isSelf: IsReceiverSelf
                ) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int log = Label();
            int success = Label();
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            EnterCatch(2, handler);
            owner.EmitConstant(apply.Method, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitPreparedApply(
                invoke,
                1,
                null,
                location
            );
            EndCatch(2, handler);
            EmitDetailRecordTest(
                0,
                2,
                exit,
                success
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                kind,
                log
            );
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);
            Mark(log);
            EmitCallArgumentConstructions(plan, -1);
            CompactCallSlots(new Dictionary<string, int> { [state.Name] = 0 }, 3);
            EmitBranchCall(report, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(success);
            owner.EmitFrameReturn(3);

            return true;
        }


        private bool TryEmitCountedTraversal(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable first], Tail: Pattern.Variable rest },
                        Pattern.Variable repeated, Pattern.Variable prior],
                    Body: Expr.Call skip
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable item], Tail: Pattern.Variable tail },
                        Pattern.Variable key, Pattern.Variable count],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable subject, Expr.Literal property] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable field] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call { Arguments: [Expr.Variable target, Expr.Literal eventValue] } effect,
                                    Expr.Call
                                {
                                    Arguments: [Expr.Variable next, Expr.Variable forwarded,
                                        Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                        Right: Expr.Literal { Value: Integer step }
                                    } increment]
                                } advance]
                            }
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Call keep }]
                    }
                },
                { Guard: null, Patterns: [var empty, var ignored, Pattern.Literal { Value: Integer zero }], Body: Expr.Literal result },
                { Guard: null, Patterns: [var end, var unused, var final], Body: Expr.Call { Arguments: [] } finish }]
                || !IsEmptyListPattern(empty) || !IsEmptyListPattern(end) || !zero.Value.IsZero
                || !IsEffectWildcard(any) || !IsEffectWildcard(ignored) || !IsEffectWildcard(unused) || !IsEffectWildcard(final)
                || !DistinctBindings(first, rest, prior) || first.Name != repeated.Name || !MatchesVariables(
                    skip.Arguments,
                    rest,
                    first,
                    prior
                )
                || !DistinctBindings(
                    item,
                    tail,
                    key,
                    count
                ) || !MatchesVariables(
                    keep.Arguments,
                    tail,
                    key,
                    count
                )
                || subject.Name != item.Name || field.Name != key.Name || target.Name != item.Name
                || next.Name != tail.Name || forwarded.Name != key.Name || current.Name != count.Name || step.Value.Sign <= 0
                || !HasOrdinaryClosedTryTarget(finish)
                || !(TryResolveOrdinaryCallTarget(query, out _) || query.Function == AutoImportNames.ProcessInfo && !query.DynamicRemote && owner.ResolvesErlangBif(query))
                || !(TryResolveOrdinaryCallTarget(effect, out _) || effect.Function == AutoImportNames.Exit && !effect.DynamicRemote && owner.ResolvesErlangBif(effect))
                || !Recursive(skip) || !Recursive(advance) || !Recursive(keep))
            {
                return false;
            }

            // The two unchanged edges preserve both facts. Only the matched edge adds a positive step.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (_, call) =>
            {
                if (ReferenceEquals(call, skip) || ReferenceEquals(call, advance) || ReferenceEquals(call, keep))
                {
                    return true;
                }

                seeded = true;

                return call.Arguments[1] is Expr.Call self && IsReceiverSelf(self)
                    && call.Arguments[2] is Expr.Literal { Value: Integer seed } && seed.Value.IsZero;
            }
            ) || !seeded)
            {
                return false;
            }

            int inspect = Label();
            int resume = Label();
            int exhausted = Label();
            int nonzero = Label();
            int entry = owner.LocalCallTarget(function.Name, 3, entries[(function.Name, 3)]);
            owner.EmitNonemptyList(0, exhausted);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, inspect);
            owner.EmitTypedRegister(1, PidTypeBits);
            owner.Operand(XRegisterTag, 3);
            EmitTailLocal(entry, 3, null);

            Mark(inspect);
            EmitFrameAllocation(4, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitConstant(property.Value, 1);
            CopyColumnX(3, 0);
            var at = EmitBranchCall(query, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                resume
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(3, PidTypeBits, registerTag: YRegisterTag);
            owner.EmitConstant(eventValue.Value, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 3);
            EmitBranchCall(effect, at);
            EmitSeededIncrement(
                increment,
                0,
                YRegisterTag,
                1,
                2,
                0
            );
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 3, 3);

            Mark(resume);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(entry, 3, 4);

            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.Op(ExactEqualTest, LabelTag, nonzero);
            owner.EmitTypedRegister(2, IntegerTypeBits, 0);
            owner.LiteralOperand(zero);
            owner.EmitConstant(result.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(nonzero);
            EmitPreparedTail(finish, location);

            return true;

            bool Recursive(Expr.Call call) => call.Function == function.Name && call.Arguments.Count == 3 && HasOrdinaryClosedTryTarget(call);
        }


        private bool TryEmitPendingReplyDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom request }, Pattern.Variable key,
                        Pattern.Variable client]
                    }, Pattern.Variable input], Body: Expr.Call forward
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom close }, Pattern.Variable token,
                        Pattern.Variable source]
                    }, Pattern.Variable retained],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Literal reason, Expr.Variable supplied] } stop },
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable address,
                            Right: Expr.Tuple { Items: [Expr.Variable sent, Expr.Literal ack] }
                        } confirm,
                        Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Literal code] } exit]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom answer },
                        Pattern.Variable id, Pattern.Variable left, Pattern.Variable right]
                    }, AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom success },
                            Pattern.Tuple { Items: [var any, Pattern.Variable tag, Pattern.Variable from] },
                            Pattern.Variable remainder]
                            },
                            Value: Expr.Call { Arguments: [Expr.Variable selector, Expr.Literal position, Expr.Variable queue] } take
                        },
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                            Right: Expr.Tuple { Items: [Expr.Variable correlation, Expr.Tuple pair] }
                        } notify,
                        Expr.RecordUpdate { Value: Expr.Variable record, Fields: [{ Index: var field, Value: Expr.Variable updated }] } update]
                    }
                },
                { Guard: null, Patterns: [var other, Pattern.Variable original], Body: Expr.Variable result }]
                || request.Equals(close) || !DistinctBindings(key, client, input) || !MatchesVariables(
                    forward.Arguments,
                    input,
                    key,
                    client
                )
                || !HasOrdinaryClosedTryTarget(forward) || !DistinctBindings(token, source, retained)
                || supplied.Name != retained.Name || address.Name != source.Name || sent.Name != token.Name
                || !HasOrdinaryClosedTryTarget(stop) || exit.DynamicRemote || !owner.ResolvesErlangBif(exit)
                || !localFunctions[(stop.Function, 2)].Clauses.All(clause =>
                    owner.IsKnownNonreturningLocalResult(clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body))
                || !IsEffectWildcard(any) || !IsEffectWildcard(other) || original.Name != result.Name
                || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom kind }, ..] } tuple
                || update.Arity != tuple.Items.Count || update.Name != kind.Name || record.Name != state.Name
                || tuple.Items[field] is not Pattern.Variable list || list.Name != queue.Name || selector.Name != id.Name
                || tuple.Items.Skip(1).Where((_, index) => index + 1 != field).Any(item => !IsEffectWildcard(item))
                || !DistinctBindings(
                    state,
                    id,
                    left,
                    right,
                    list,
                    tag,
                    from,
                    remainder
                )
                || !TryResolveOrdinaryCallTarget(take, out _) || recipient.Name != from.Name || correlation.Name != tag.Name
                || !MatchesVariables(pair.Items, left, right) || updated.Name != remainder.Name
                || !HasProvenRecordInput(
                    function,
                    1,
                    kind.Name,
                    tuple.Items.Count
                ))
            {
                return false;
            }

            int reply = Label();
            int dispatch = Label();
            int terminate = Label();
            int handler = Label();
            int route = Label();
            int ignore = Label();
            int mismatch = Label();
            owner.EmitTupleArityDispatch(ignore, [(3, dispatch), (4, reply)]);
            Mark(reply);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, answer.Name, ignore);
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(1, field, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(position.Value, 1);
            var at = EmitBranchCall(take, location);

            // Both failures report the entire value. Its last field is needed after send.
            SaveOutgoingX(0, 0);
            EmitDetailRecordTest(
                0,
                3,
                success,
                mismatch
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                3,
                mismatch
            );
            EmitOwnedRecordHeap(6, 1);
            EmitSavedRecordField(2, 2, 1);
            EmitSavedRecordField(2, 3, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            owner.EmitArithmeticLine(notify.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            EmitOwnedRecordHeap(update.Arity + 1, 0);
            EmitSavedRecordField(1, 2, 0);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                true,
                (field, XRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(2);

            Mark(dispatch);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(SelectValue, XRegisterTag, 2);
            owner.EmitMembershipSelectTable(
                ignore,
                TermOrder.Compare(request, close, exact: true) < 0
                ? [(request, route), (close, terminate)] : [(close, terminate), (request, route)]
            );
            Mark(terminate);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(reason.Value, 0);
            at = EmitBranchCall(stop, location);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 2);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(ack.Value);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(3, 0);
            owner.EmitArithmeticLine(confirm.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(code.Value, 0);
            owner.EmitCallLine(exit, at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));
            owner.Operand(BeamWire.UnsignedTag, 0);

            Mark(route);
            CopyColumnX(0, 2);
            CopyColumnX(1, 0);
            CopyColumnX(3, 1);
            EmitPreparedTail(forward, location);
            Mark(ignore);
            CopyColumnX(1, 0);
            owner.instructions.WriteByte(Return);
            Mark(mismatch);
            owner.EmitCallLine(take, owner.lastEmittedLine);
            owner.Op(BadMatch, YRegisterTag, 0);

            return true;
        }


        private bool TryEmitWrappedRecordOptions(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable carrier, Pattern.Variable from, Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [Expr.Literal option, Expr.Literal setting] } effect,
                    Expr.Match { Pattern: Pattern.Variable data, Value: Expr.RecordAccess { Value: Expr.Variable input } outer },
                    Expr.Case
                        {
                            Value: Expr.Tuple
                            {
                                Items: [Expr.RecordAccess { Value: Expr.Variable first } mode,
                        Expr.RecordAccess { Value: Expr.Variable second } descriptor]
                            },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom disabled }, var unused] }],
                                Body: Expr.Call simple
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Variable p,
                                Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom wrapper },
                                    Pattern.List { Items: [Pattern.Variable left, Pattern.Variable right], Tail: null }]
                                    }]
                                }],
                                Body: Expr.Call wrapped
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Variable q,
                                Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] }]
                                }], Body: Expr.Call direct
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable phase, Pattern.Variable value] }],
                                Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable recipient, Right: Expr.Tuple payload } notify
                            }
                        ]
                        }
                ]
                    }
                }] || !IsOrdinaryEffect(effect) || !IsEffectWildcard(unused)
                || !DistinctBindings(
                    key,
                    carrier,
                    from,
                    extra,
                    data,
                    p,
                    left,
                    right
                ) || !DistinctBindings(
                    key,
                    carrier,
                    from,
                    extra,
                    data,
                    q,
                    a,
                    b
                )
                || !DistinctBindings(
                    key,
                    carrier,
                    from,
                    extra,
                    data,
                    phase,
                    value
                )
                || carrier.Name != input.Name || data.Name != first.Name || data.Name != second.Name
                || mode.Name != descriptor.Name || mode.Arity != descriptor.Arity || mode.Index == descriptor.Index
                || !HasOrdinaryClosedTryTarget(simple) || !MatchesVariables(
                    simple.Arguments,
                    key,
                    from,
                    extra,
                    data
                )
                || !HasOrdinaryClosedTryTarget(wrapped) || !HasOrdinaryClosedTryTarget(direct)
                || Field(
                    wrapped,
                    left,
                    right,
                    p
                ) is not { } name || Field(
                    direct,
                    a,
                    b,
                    q
                ) is not { } other
                || from.Name != recipient.Name
                || ReadCallArgumentConstructions(
                    [recipient, payload],
                    -1,
                    new Dictionary<string, int> { [key.Name] = 3, [carrier.Name] = 2, [from.Name] = 1, [extra.Name] = 0 },
                    inputs: new Dictionary<string, int> { [phase.Name] = 1, [value.Name] = 2, [data.Name] = 0 }
                ) is not { } message)
            {
                return false;
            }

            int inspect = Label();
            int pair = Label();
            int fallback = Label();
            int innerFailure = Label();
            int outerFailure = Label();
            EmitFrameAllocation(4, 4);
            for (int i = 0; i < 4; i++)
            {
                SaveOutgoingX(3 - i, i);
            }

            owner.EmitConstant(setting.Value, 1);
            owner.EmitConstant(option.Value, 0);
            var at = EmitBranchCall(effect, location);
            owner.EmitRecordTest(
                outerFailure,
                YRegisterTag,
                2,
                Term.A(outer.Name),
                outer.Arity
            );
            EmitSavedRecordField(2, outer.Index, 0);
            EmitDetailRecordTest(
                0,
                mode.Arity,
                Term.A(mode.Name),
                innerFailure
            );
            owner.EmitTuplePart(0, mode.Index, 1);
            owner.EmitAtomTest(1, disabled.Name, inspect);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            CopyColumnX(0, 3);
            ReloadOutgoingY(3, 0);
            Finish(simple, 4);

            // Keep the original pair intact while checking the exact length
            // of the wrapped list. Any failed cell check takes the pair arm.
            Mark(inspect);
            owner.EmitTuplePart(0, descriptor.Index, 2);
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                fallback
            );
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitAtomTest(3, wrapper.Name, pair);
            owner.EmitNonemptyList(2, pair);
            owner.EmitListParts(
                2,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.EmitNonemptyList(5, pair);
            owner.EmitListParts(
                5,
                XRegisterTag,
                6,
                XRegisterTag,
                5
            );
            owner.EmitNilTest(XRegisterTag, 5, pair);
            Build(wrapped, name, true);
            Mark(pair);
            Build(direct, other, false);
            Mark(fallback);
            EmitCallArgumentConstructions(message, -1);
            owner.EmitArithmeticLine(notify.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(4);
            EmitColumnRecordFailure(
                innerFailure,
                mode,
                XRegisterTag,
                0
            );
            EmitColumnRecordFailure(
                outerFailure,
                outer,
                YRegisterTag,
                2
            );

            return true;

            Expr.RecordAccess? Field(
                Expr.Call call,
                Pattern.Variable x,
                Pattern.Variable y,
                Pattern.Variable z
            ) =>
                call.Arguments is [_, _, _, _, _, _, Expr.List { Items: [Expr.RecordAccess { Value: Expr.Variable record } field], Tail: null }]
                    && MatchesVariables(
                        call.Arguments.Take(6).ToArray(),
                        key,
                        from,
                        extra,
                        x,
                        y,
                        z
                    )
                    && record.Name == data.Name && field.Name == mode.Name && field.Arity == mode.Arity ? field : null;

            void Build(Expr.Call tail, Expr.RecordAccess access, bool unpack)
            {
                EmitOwnedRecordHeap(ConsHeapWords, unpack ? 7 : 4);
                owner.EmitTuplePart(0, access.Index, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, unpack ? 0 : 6);
                if (unpack)
                {
                    CopyColumnX(4, 3);
                }

                CopyColumnX(unpack ? 6 : 2, 4);
                ReloadOutgoingY(0, 2);
                CopyColumnX(1, 5);
                ReloadOutgoingY(1, 1);
                if (unpack)
                {
                    CopyColumnX(0, 6);
                }

                ReloadOutgoingY(3, 0);
                Finish(tail, 7);
            }

            void Finish(Expr.Call tail, int width) => EmitTailLocal(owner.LocalCallTarget(tail.Function, width, entries[(tail.Function, width)]), width, 4);
        }


        private bool TryEmitCallbackReplies(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable tag, Pattern.Variable from, Pattern.Variable type, Pattern.Variable config],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable module, Pattern.Variable args] },
                            Value: Expr.RecordAccess { Value: Expr.Variable input } access
                        },
                    Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call invoke }, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable shortPid] }],
                                Body: Expr.Sequence { Items: [Expr.Call link, Expr.Binary ack, Expr.Call enter] }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom ready }, Pattern.Variable longPid,
                            Pattern.Variable state]
                                }], Body: Expr.Sequence { Items: [Expr.Call attach, Expr.Binary reply, Expr.Call loop] }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom exit }, Pattern.Literal expected] }],
                                Body: Expr.Binary closed
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom failure }, Pattern.Variable detail] }],
                                Body: Expr.Binary rejected
                            },
                            { Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Binary other }]
                        }
                ]
                    }
                }] || !ok.Equals(ready) || exit.Equals(ok) || exit.Equals(failure) || failure.Equals(ok)
                || input.Name != config.Name || !DistinctBindings(
                    tag,
                    from,
                    type,
                    config,
                    module,
                    args,
                    shortPid
                )
                || !DistinctBindings(
                    tag,
                    from,
                    type,
                    config,
                    module,
                    args,
                    longPid,
                    state
                )
                || !DistinctBindings(
                    tag,
                    from,
                    type,
                    config,
                    module,
                    args,
                    detail
                )
                || !DistinctBindings(
                    tag,
                    from,
                    type,
                    config,
                    module,
                    args,
                    result
                )
                || ReadColumnApply(invoke, module) is not { } apply || !MatchesVariables(apply.Args, type, args)
                || !Success(
                    link,
                    ack,
                    enter,
                    shortPid,
                    out var first
                ) || !Success(
                    attach,
                    reply,
                    loop,
                    longPid,
                    out var second
                )
                || !IsNilExpression(enter.Arguments[3]) || loop.Arguments[3] is not Expr.Variable saved || saved.Name != state.Name)
            {
                return false;
            }

            var slots = new Dictionary<string, int> { [tag.Name] = 5, [from.Name] = 4, [type.Name] = 3, [module.Name] = 2, [args.Name] = 1 };
            var common = Failure(closed, slots);
            slots.Add(detail.Name, 0);
            var reason = Failure(rejected, slots);
            slots.Remove(detail.Name);
            slots.Add(result.Name, 6);
            var unexpected = Failure(other, slots);
            if (common is null || reason is null || unexpected is null
                || !(HasProvenRecordInput(
                    function,
                    3,
                    access.Name,
                    access.Arity
                ) || HasCheckedCaseInput(function, 3, access)))
            {
                return false;
            }

            int handler = Label();
            int large = Label();
            int small = Label();
            int pair = Label();
            int problem = Label();
            int stopped = Label();
            int fallback = Label();
            int bad = Label();
            owner.EmitTuplePart(3, access.Index, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                3,
                2,
                bad
            );
            EmitFrameAllocation(4, 7);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            Project(
                XRegisterTag,
                3,
                0,
                2
            );
            Project(
                XRegisterTag,
                3,
                1,
                1
            );
            EnterCatch(6, handler);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(apply.Method, 3);
            CopyColumnX(2, 0);
            ReloadOutgoingY(2, 2);
            var at = EmitPreparedApply(
                invoke,
                2,
                null,
                location
            );
            EndCatch(6, handler);
            SaveOutgoingX(0, 6);
            owner.EmitTupleArityDispatch(
                fallback,
                [(2, small), (3, large)],
                6,
                YRegisterTag
            );
            Mark(large);
            EmitSavedRecordField(6, 0, 0);
            owner.EmitAtomTest(0, ready.Name, fallback);
            Project(
                YRegisterTag,
                6,
                1,
                3
            );
            Accept(
                attach,
                reply,
                loop,
                longPid,
                second,
                true
            );
            Mark(small);
            EmitSavedRecordField(6, 0, 0);
            Project(
                YRegisterTag,
                6,
                1,
                0
            );
            var table = new List<(Term Key, int Label)> { (ok, pair), (failure, problem), (exit, stopped) };
            table.Sort((x, y) => TermOrder.Compare(x.Key, y.Key, exact: true));
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(fallback, table);
            Mark(pair);
            Accept(
                link,
                ack,
                enter,
                shortPid,
                first,
                false
            );
            Mark(problem);
            Reject(reason, rejected);
            Mark(stopped);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            Reject(common, closed);
            Mark(fallback);
            Reject(unexpected, other);
            Mark(bad);
            if (access.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(access.PreprocessorFile ?? location.File, access.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 3);

            return true;

            bool Success(
                Expr.Call operation,
                Expr.Binary sent,
                Expr.Call tail,
                Pattern.Variable pid,
                out Term status
            )
            {
                status = null!;
                if (!IsOrdinaryEffect(operation) || !MatchesVariables(operation.Arguments, pid)
                    || sent is not
                    {
                        Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                        Right: Expr.Tuple { Items: [Expr.Variable key, Expr.Tuple { Items: [Expr.Literal value, Expr.Call self] }] }
                    }
                    || recipient.Name != from.Name || key.Name != tag.Name || !IsReceiverSelf(self)
                    || !HasOrdinaryClosedTryTarget(tail) || tail.Arguments.Count != 4
                    || !MatchesVariables(
                        tail.Arguments.Take(3).ToArray(),
                        from,
                        pid,
                        module
                    ))
                {
                    return false;
                }

                status = value.Value;

                return true;
            }

            static CallArgumentConstructions? Failure(Expr.Binary send, Dictionary<string, int> saved) =>
                send is { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple payload }
                    ? ReadCallArgumentConstructions(
                        [target, payload],
                        -1,
                        saved,
                        inputs: new Dictionary<string, int>()
                    ) : null;

            void Reject(CallArgumentConstructions message, Expr.Binary send)
            {
                EmitCallArgumentConstructions(message, -1);
                var previous = at;
                owner.EmitArithmeticLine(send.SourceLine, ref previous);
                owner.instructions.WriteByte(Send);
                owner.EmitFrameReturn(7);
            }

            void Project(
                int sourceTag,
                int source,
                int index,
                int slot
            )
            {
                owner.Op(GetTupleElement, sourceTag, source);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, slot);
            }

            void Accept(
                Expr.Call operation,
                Expr.Binary send,
                Expr.Call tail,
                Pattern.Variable pid,
                Term status,
                bool withState
            )
            {
                var live = new Dictionary<string, int>
                {
                    [module.Name] = 2,
                    [from.Name] = 4,
                    [tag.Name] = 5,
                    [pid.Name] = withState ? 3 : 0
                };
                if (withState)
                {
                    live.Add(state.Name, 6);
                }

                int frame = CompactCallSlots(live, 7);
                ReloadOutgoingY(live[pid.Name], 0);
                var previous = EmitBranchCall(operation, at);
                EmitOwnedRecordHeap(6, 0);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(status);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, live[tag.Name]);
                owner.Operand(XRegisterTag, 0);
                live.Remove(tag.Name);
                frame = CompactCallSlots(live, frame);
                ReloadOutgoingY(live[from.Name], 0);
                owner.EmitArithmeticLine(send.SourceLine, ref previous);
                owner.instructions.WriteByte(Send);
                if (withState)
                {
                    EmitSavedRecordField(live[state.Name], 2, 3);
                    ReloadOutgoingY(live[module.Name], 2);
                    ReloadOutgoingY(live[pid.Name], 1);
                }
                else
                {
                    ReloadOutgoingY(live[pid.Name], 1);
                    ReloadOutgoingY(live[module.Name], 2);
                    owner.EmitConstant(Nil.Value, 3);
                }
                ReloadOutgoingY(live[from.Name], 0);
                EmitTailLocal(owner.LocalCallTarget(tail.Function, 4, entries[(tail.Function, 4)]), 4, frame);
            }
        }

        private bool HasCheckedCaseInput(FunctionDefinition function, int argument, Expr.RecordAccess field) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
                call.Arguments[argument] is Expr.Variable variable
                && LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk)
                    .OfType<Expr.Case>().Any(choice =>
                        choice.Value is Expr.Tuple tuple && tuple.Items.OfType<Expr.RecordAccess>().Any(access =>
                            access.Name == field.Name && access.Arity == field.Arity
                                && access.Value is Expr.Variable value && value.Name == variable.Name)
                        && choice.Clauses.Any(branch => ReferenceEquals(branch.Body, call)))
            );


        private bool TryEmitSelectiveShutdown(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable parent, Pattern.Variable child, Pattern.Variable module, Pattern.Variable state],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Variable caller, Pattern.Literal { Value: Atom query },
                            Pattern.Variable token]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                                    Right: Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable reference, Expr.Variable worker, Expr.Variable callback] }
                                } send,
                            Expr.Call repeat]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable source, Pattern.Literal { Value: Atom command }] }],
                            Body: Expr.Sequence requested
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable ownerPid,
                        Pattern.Variable parentReason]
                            }], Body: Expr.Sequence lostParent
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom same }, Pattern.Variable childPid,
                        Pattern.Variable childReason]
                            }], Body: Expr.Sequence lostChild
                        },
                        { Guard: null, Patterns: [var other], Body: Expr.Call skip }
                ]
                    }
                }] || !tag.Equals(same) || !IsEffectWildcard(other) || !DistinctBindings(
                    parent,
                    child,
                    module,
                    state,
                    token
                )
                || !DistinctBindings(
                    parent,
                    child,
                    module,
                    state,
                    parentReason
                ) || !DistinctBindings(
                    parent,
                    child,
                    module,
                    state,
                    childReason
                )
                || parent.Name != caller.Name || parent.Name != recipient.Name || parent.Name != source.Name || parent.Name != ownerPid.Name
                || child.Name != childPid.Name || child.Name != worker.Name || module.Name != callback.Name || token.Name != reference.Name
                || !Recur(repeat) || !Recur(skip)
                || ReadShutdown(requested, null, true) is not { } regular
                || ReadShutdown(lostParent, parentReason, true) is not { } down
                || ReadShutdown(lostChild, childReason, false) is not { } departed)
            {
                return false;
            }

            int entry = owner.LocalCallTarget(function.Name, 4, entries[(function.Name, 4)]);
            int scan = Label();
            int triple = Label();
            int loss = Label();
            int workerExit = Label();
            int pair = Label();
            int fallback = Label();
            int wait = Label();
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 1);
            for (int i = 0; i < 4; i++)
            {
                SaveOutgoingX(i, 4 - i);
            }

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(fallback, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(2, query.Name, loss);
            Compare(1, 4, loss);
            EmitOwnedRecordHeap(5, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.LiteralOperand(reply.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(YRegisterTag, 2);
            ReloadOutgoingY(4, 0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            Repeat();

            Mark(loss);
            owner.EmitAtomTest(1, tag.Name, fallback);
            Compare(2, 4, workerExit);
            down(0);
            Mark(workerExit);
            Compare(2, 3, fallback);
            departed(3);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(0, command.Name, fallback);
            Compare(1, 4, fallback);
            regular(null);
            Mark(fallback);
            owner.instructions.WriteByte(RemoveMessage);
            Repeat();
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool Recur(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call)
                && MatchesVariables(
                    call.Arguments,
                    parent,
                    child,
                    module,
                    state
                );

            void Repeat()
            {
                for (int i = 1; i <= 4; i++)
                {
                    ReloadOutgoingY(i, 4 - i);
                }

                EmitTailLocal(entry, 4, 5);
            }

            void Compare(int register, int slot, int miss)
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, register);
                owner.Operand(YRegisterTag, slot);
            }

            Action<int?>? ReadShutdown(Expr.Sequence sequence, Pattern.Variable? why, bool signal)
            {
                var items = sequence.Items;
                if (items.Count != (signal ? 5 : 3)
                    || items[0] is not Expr.Match { Pattern: Pattern.Variable next, Value: Expr.Call prepare }
                    || !DistinctBindings(
                        parent,
                        child,
                        module,
                        state,
                        next
                    ) || why?.Name == next.Name
                    || !HasOrdinaryClosedTryTarget(prepare) || !MatchesVariables(prepare.Arguments, module, state)
                    || items[^2] is not Expr.Catch { Operand: Expr.Call invoke }
                    || ReadColumnApply(invoke, module) is not { Args: [Expr.Variable arg] } apply || arg.Name != next.Name
                    || items[^1] is not Expr.Call { Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [var code] } finish
                    || !owner.ResolvesErlangBif(finish) || !MatchesReason(code))
                {
                    return null;
                }

                Expr.Call? notify = null;
                Atom? expected = null;
                if (signal)
                {
                    if (items[1] is not Expr.Call
                        {
                            Function: AutoImportNames.Exit, DynamicRemote: false,
                            Arguments: [Expr.Variable pid, var reason]
                        } stop || !owner.ResolvesErlangBif(stop)
                        || pid.Name != child.Name || !MatchesReason(reason)
                        || items[2] is not Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom eventTag },
                                Pattern.Variable target, var ignored]
                                    }], Body: Expr.Literal
                                }]
                        }
                        || target.Name != child.Name || !IsEffectWildcard(ignored))
                    {
                        return null;
                    }
                    notify = stop;
                    expected = eventTag;
                }

                return EmitShutdown;

                bool MatchesReason(Expr expression) => why is null ? expression is Expr.Literal
                    : expression is Expr.Variable variable && variable.Name == why.Name;

                void EmitShutdown(int? reasonSlot)
                {
                    if (reasonSlot.HasValue)
                    {
                        SaveOutgoingX(0, reasonSlot.Value);
                    }
                    owner.instructions.WriteByte(RemoveMessage);
                    ReloadOutgoingY(1, 1);
                    EmitFrameInitialization(4, 5, 1);
                    ReloadOutgoingY(2, 0);
                    var previous = EmitBranchCall(prepare, location);
                    int nested = 0;
                    int retry = 0;
                    int asleep = 0;
                    if (notify is not null)
                    {
                        if (reasonSlot.HasValue)
                        {
                            ReloadOutgoingY(3, 2);
                            SaveOutgoingX(0, 1);
                            ReloadOutgoingY(reasonSlot.Value, 1);
                            CopyColumnX(2, 0);
                        }
                        else
                        {
                            SaveOutgoingX(0, 1);
                            ReloadOutgoingY(3, 0);
                            owner.EmitConstant(((Expr.Literal)notify.Arguments[1]).Value, 1);
                        }

                        previous = EmitBranchCall(notify, previous);
                        nested = Label();
                        retry = Label();
                        asleep = Label();
                        Mark(nested);
                        owner.Op(LoopReceive, LabelTag, asleep);
                        owner.Operand(XRegisterTag, 0);
                        EmitDetailRecordTest(
                            0,
                            3,
                            expected!,
                            retry
                        );
                        owner.EmitTuplePart(0, 1, 0);
                        Compare(0, 3, retry);
                        owner.instructions.WriteByte(RemoveMessage);
                    }

                    int handler = Label();
                    int join = Label();
                    owner.Op(TryEnter, YRegisterTag, 4);
                    owner.Operand(LabelTag, handler);
                    if (signal)
                    {
                        ReloadOutgoingY(2, 1);
                        owner.EmitConstant(apply.Method, 2);
                        ReloadOutgoingY(1, 0);
                        EmitFrameInitialization(1, 4);
                    }
                    else
                    {
                        owner.EmitConstant(apply.Method, 2);
                        ReloadOutgoingY(2, 1);
                        EmitFrameInitialization(2, 3);
                    }
                    previous = EmitPreparedApply(
                        invoke,
                        1,
                        null,
                        previous
                    );
                    owner.Op(TryEnd, YRegisterTag, 4);
                    JumpTo(join);
                    Mark(handler);
                    owner.Op(TryCase, YRegisterTag, 4);
                    Mark(join);
                    if (reasonSlot.HasValue)
                    {
                        ReloadOutgoingY(reasonSlot.Value, 0);
                    }
                    else
                    {
                        owner.EmitConstant(((Expr.Literal)code).Value, 0);
                    }

                    owner.EmitCallLine(finish, previous);
                    owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, finish.Function, 1));
                    owner.Operand(BeamWire.UnsignedTag, 5);
                    if (signal)
                    {
                        Mark(retry);
                        owner.Op(LoopReceiveEnd, LabelTag, nested);
                        Mark(asleep);
                        owner.Op(Wait, LabelTag, nested);
                    }
                }
            }
        }


        private bool TryEmitPublishedSetup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable parent, Pattern.Variable config, Pattern.Variable type],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [Expr.Variable target, Expr.Tuple { Items: [Expr.Literal ready, Expr.Call self] }] } ack,
                    Expr.Call { Arguments: [Expr.Literal flag, Expr.Literal enabled] } set,
                    Expr.Match
                        {
                            Pattern: Pattern.Variable group, Value: Expr.Case
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericEqual, Left: Expr.Call { Arguments: [] } read,
                                    Right: Expr.Call { Arguments: [Expr.Literal registered] } lookup
                                },
                                Clauses: [
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Literal known },
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Call { Arguments: [] } again }]
                            }
                        },
                    Expr.Call { Arguments: [Expr.Call receiver, Expr.Call sender] } install,
                    Expr.Match { Pattern: Pattern.Variable key, Value: Expr.RecordAccess { Value: Expr.Variable data } name },
                    Expr.Call
                        {
                            Arguments: [Expr.Literal table, Expr.Tuple
                            {
                                Items: [
                        Expr.Tuple { Items: [Expr.Literal domain, Expr.Variable item] }, Expr.Call identity]
                            }]
                        } publish,
                    Expr.Match { Pattern: Pattern.Variable state, Value: Expr.RecordConstruction { Wildcard: null } construction },
                    Expr.Case
                        {
                            Value: Expr.Call begin, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable pid] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Pattern.Literal expected, Value: Expr.Call
                                        {
                                            Arguments: [
                                    Expr.RecordAccess { Value: Expr.Variable source } limit]
                                        } check
                                    },
                                Expr.Call
                                    {
                                        Arguments: [Expr.Variable to, Expr.Tuple
                                        {
                                            Items: [Expr.Literal eventName, Expr.Variable alias,
                                    Expr.Tuple { Items: [Expr.Literal status, Expr.Call ownerPid] }]
                                        }]
                                    } success,
                                Expr.Call
                                    {
                                        Arguments: [Expr.Variable retained, Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable prior,
                                            Fields: [{ Index: var index, Value: Expr.Variable value }]
                                        } update]
                                    } loop]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, Pattern.Variable reason] }],
                                Body: Expr.Sequence { Items: [Expr.Call rejected, Expr.Call fail] }
                            },
                            { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Sequence { Items: [Expr.Call unexpected, Expr.Call stop] } }
                    ]
                        }
                ]
                    }
                }] || !DistinctBindings(
                    parent,
                    config,
                    type,
                    group,
                    key,
                    state,
                    pid
                )
                || !DistinctBindings(
                    parent,
                    config,
                    type,
                    group,
                    key,
                    state,
                    reason
                )
                || !DistinctBindings(
                    parent,
                    config,
                    type,
                    group,
                    key,
                    state,
                    other
                )
                || target.Name != parent.Name || !IsReceiverSelf(self) || !IsOrdinaryEffect(ack) || !IsOrdinaryEffect(set)
                || !Leader(read) || !Leader(again) || lookup.Function != AutoImportNames.Whereis || lookup.DynamicRemote || !owner.ResolvesErlangBif(lookup)
                || !IsReceiverSelf(receiver) || !IsReceiverSelf(sender) || !(Leader(install) || IsOrdinaryEffect(install))
                || data.Name != config.Name || item.Name != key.Name || !IsReceiverSelf(identity) || !IsOrdinaryEffect(publish)
                || !HasOrdinaryClosedTryTarget(begin) || !MatchesVariables(begin.Arguments, state, type) || ok.Equals(error)
                || !HasOrdinaryClosedTryTarget(check) || !expected.Value.Equals(ReadSingletonResult(localFunctions[(check.Function, 1)]))
                || source.Name != config.Name || limit.Arity != name.Arity || limit.Name != name.Name
                || to.Name != parent.Name || alias.Name != key.Name || !IsReceiverSelf(ownerPid) || !IsOrdinaryEffect(success)
                || retained.Name != parent.Name || prior.Name != state.Name || value.Name != pid.Name || !HasOrdinaryClosedTryTarget(loop)
                || update.Name != construction.Definition.Name || update.Arity != construction.Definition.Fields.Count + 1
                || Failure(rejected, fail, reason) is not { } failed || !failed.Equals(error)
                || Failure(unexpected, stop, other) is not { } unknown)
            {
                return false;
            }

            var fields = RecordExpressions.Create(construction).Items;
            var arguments = new Dictionary<string, int> { [config.Name] = 4, [group.Name] = 2 };
            var operands = new List<Action>();
            foreach (var field in fields)
            {
                if (field is Expr.Variable variable && arguments.TryGetValue(variable.Name, out int slot))
                {
                    operands.Add(() => owner.Operand(YRegisterTag, slot));
                }
                else if (TryFoldSourceConstant(field, out var literal))
                {
                    operands.Add(() => owner.LiteralOperand(literal));
                }
                else
                {
                    return false;
                }
            }

            int alternate = Label();
            int join = Label();
            int accepted = Label();
            int declined = Label();
            int fallback = Label();
            int bad = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 6);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 3);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            SelfPair(ready.Value, 1);
            ReloadOutgoingY(5, 0);
            var at = EmitBranchCall(ack, location);
            owner.EmitConstant(enabled.Value, 1);
            owner.EmitConstant(flag.Value, 0);
            at = EmitBranchCall(set, at);
            Call(read.Module, read.Function, 0);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(registered.Value, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(NumericEqualTest, LabelTag, alternate);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(known.Value, 2, YRegisterTag);
            JumpTo(join);
            Mark(alternate);
            EmitFrameInitialization(2, 3);
            Call(again.Module, again.Function, 0);
            SaveOutgoingX(0, 2);
            Mark(join);
            EmitReceiverSelf(1);
            CopyColumnX(1, 0);
            at = EmitBranchCall(install, at);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                4,
                Term.A(name.Name),
                name.Arity
            );
            EmitOwnedRecordHeap(6, 0);
            Project(4, name.Index, 1);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(domain.Value);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(table.Value, 0);
            at = EmitBranchCall(publish, at);
            EmitOwnedRecordHeap(fields.Count + 1, 0);
            owner.EmitTupleHeader(YRegisterTag, fields.Count, 2);
            foreach (var operand in operands)
            {
                operand();
            }

            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(3, 4);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(begin, at);
            SaveOutgoingX(0, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                fallback
            );
            owner.EmitTuplePart(0, 0, 0);
            Project(3, 1, 0);
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(fallback, TermOrder.Compare(ok, error, exact: true) < 0
                ? [(ok, accepted), (error, declined)] : [(error, declined), (ok, accepted)]);
            Mark(accepted);
            EmitSavedRecordField(4, limit.Index, 0);
            var live = new Dictionary<string, int> { [pid.Name] = 0, [key.Name] = 1, [state.Name] = 2, [parent.Name] = 5 };
            int frame = CompactCallSlots(live, 6);
            var previous = EmitBranchCall(check, at);
            EmitOwnedRecordHeap(7, 0);
            SelfPair(status.Value, 0);
            Message(
                eventName.Value,
                live[key.Name],
                XRegisterTag,
                0
            );
            live.Remove(key.Name);
            frame = CompactCallSlots(live, frame);
            ReloadOutgoingY(live[parent.Name], 0);
            EmitBranchCall(success, previous);
            EmitOwnedRecordHeap(update.Arity + 1, 0);
            EmitStackRecordUpdateTo(
                update.Arity,
                live[state.Name],
                1,
                true,
                (index, YRegisterTag, live[pid.Name], 0)
            );
            ReloadOutgoingY(live[parent.Name], 0);
            EmitTailLocal(owner.LocalCallTarget(loop.Function, 2, entries[(loop.Function, 2)]), 2, frame);
            Mark(declined);
            Reject(rejected, fail, 0);
            Mark(fallback);
            Reject(unexpected, stop, 3);
            EmitColumnRecordFailure(
                bad,
                name,
                YRegisterTag,
                4
            );

            return true;

            bool Leader(Expr.Call call) => call.Function == AutoImportNames.GroupLeader && !call.DynamicRemote && owner.ResolvesErlangBif(call);

            Atom? Failure(Expr.Call notify, Expr.Call exit, Pattern.Variable payload) =>
                notify.Arguments is [Expr.Variable destination, Expr.Tuple
                {
                    Items: [Expr.Literal, Expr.Variable field,
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom kind }, Expr.Variable body] }]
                }]
                    && destination.Name == parent.Name && field.Name == key.Name && body.Name == payload.Name
                    && IsOrdinaryEffect(notify) && exit.Function == AutoImportNames.Exit && !exit.DynamicRemote
                    && owner.ResolvesErlangBif(exit) && MatchesVariables(exit.Arguments, payload) ? kind : null;

            void SelfPair(Term marker, int register)
            {
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, 0);
            }

            void Project(int slot, int field, int destination)
            {
                owner.Op(GetTupleElement, YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, destination);
            }

            void Message(
                Term marker,
                int nameSlot,
                int tag,
                int register
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(marker);
                owner.Operand(YRegisterTag, nameSlot);
                owner.Operand(tag, register);
            }

            void Reject(Expr.Call notify, Expr.Call exit, int slot)
            {
                var marker = ((Expr.Literal)((Expr.Tuple)notify.Arguments[1]).Items[0]).Value;
                if (slot == 0)
                {
                    EmitOwnedRecordHeap(4, 0);
                    Message(
                        marker,
                        1,
                        YRegisterTag,
                        3
                    );
                }
                else
                {
                    EmitOwnedRecordHeap(7, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2, 0);
                    owner.LiteralOperand(unknown);
                    owner.Operand(YRegisterTag, 3);
                    Message(
                        marker,
                        1,
                        XRegisterTag,
                        0
                    );
                }
                ReloadOutgoingY(5, 0);
                CompactCallSlots(new Dictionary<string, int> { [parent.Name] = slot }, 6);
                var last = EmitBranchCall(notify, at);
                ReloadOutgoingY(0, 0);
                owner.EmitCallLine(exit, last);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));
                owner.Operand(BeamWire.UnsignedTag, 1);
            }
        }

        private bool TryEmitWrappedCatchChoice(FunctionDefinition function)
        {
            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && (TryEmitGuardedRecordRelay(function) || TryEmitDeferredQueueUpdate(function) || TryEmitReportingFallback(function)))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && TryEmitCountedTraversal(function, owner.nextLabel - 2))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && TryEmitPendingReplyDispatch(function))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && TryEmitWrappedRecordOptions(function))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && TryEmitCallbackReplies(function))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && TryEmitSelectiveShutdown(function))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && TryEmitPublishedSetup(function))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && CanUseEntryTypeFacts() && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && (TryEmitCaughtProducts(function) || TryEmitRetainedProduct(function) || TryEmitCaughtNotification(function)))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var args,
                        Body: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapped }, Expr.Call invoke] } },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item]
                                }], Body: var result
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                        Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable value]
                                }], Body: Expr.Call propagate
                            },
                            { Guard: null, Patterns: [var alternative], Body: var action },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable unhandled], Body: Expr.Call rethrow }]
                        }
                    }]
                || args.Count == 0 || args.Any(p => p is not Erlang.Pattern.Variable) || !wrapped.Equals(tag)
                || AtomDispatchOrder.Compare(tag, other) <= 0 || !TryResolveOrdinaryCallTarget(invoke, out _)
                || !MatchesVariables(propagate.Arguments, value) || !TryResolveOrdinaryCallTarget(propagate, out var rejected, true)
                || !MatchesVariables(rethrow.Arguments, unhandled) || rethrow.Function != AutoImportNames.Throw || !owner.ResolvesErlangBif(rethrow))
            {
                return false;
            }

            var inputs = args.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs) || !DistinctBindings([.. inputs, item]) || !DistinctBindings([.. inputs, value])
                || !DistinctBindings([.. inputs, unhandled]))
            {
                return false;
            }

            // Only the exceptional alternative uses a parameter after the
            // protected producer. Keep that parameter below the catch tag.
            string? successModule = null;
            if (result is Expr.Call finish)
            {
                if (!MatchesVariables(finish.Arguments, item) || !TryResolveOrdinaryCallTarget(finish, out successModule, true))
                {
                    return false;
                }
            }
            else if (result is not Expr.Variable returned || returned.Name != item.Name)
            {
                return false;
            }

            Action<BeamSourceLocation, int> emitOther;
            bool triple;
            int saved;
            if (alternative is Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom kind },
                    Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                }
                && DistinctBindings([.. inputs, left, right])
                && action is Expr.Sequence
                {
                    Items: [Expr.Call
                    {
                        Arguments: [
                    Expr.Variable first, Expr.Variable context, Expr.Variable last]
                    } effect, Expr.Call { Arguments: [var reason] } exit]
                }
                && first.Name == left.Name && last.Name == right.Name && TryFoldSourceConstant(reason, out var literal)
                && TryResolveOrdinaryCallTarget(effect, out _) && TryResolveOrdinaryCallTarget(exit, out var target, true))
            {
                triple = true;
                saved = Array.FindIndex(inputs, p => p.Name == context.Name);
                emitOther = (at, fallback) =>
                {
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitAtomTest(1, kind.Name, fallback);
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTuplePart(0, 2, 2);
                    owner.MoveToX0(XRegisterTag, 1);
                    ReloadOutgoingY(0, 1);
                    EmitRangeTrim(2, 0);
                    at = EmitBranchCall(effect, at);
                    owner.EmitConstant(literal, 0);
                    Tail(
                        exit,
                        target,
                        at,
                        0
                    );
                };
            }
            else if (alternative is Erlang.Pattern.Literal { Value: Atom atom }
                && action is Expr.Call { Arguments: [Expr.Variable prior, var extra] } handler
                && TryFoldSourceConstant(extra, out var constant) && TryResolveOrdinaryCallTarget(handler, out var handlerModule, true))
            {
                triple = false;
                saved = Array.FindIndex(inputs, p => p.Name == prior.Name);
                emitOther = (at, fallback) =>
                {
                    owner.EmitAtomTest(0, atom.Name, fallback);
                    owner.EmitConstant(constant, 1);
                    ReloadOutgoingY(0, 0);
                    Tail(
                        handler,
                        handlerModule,
                        at,
                        2
                    );
                };
            }
            else
            {
                return false;
            }

            if (saved < 0 || inputs.Length >= FirstReservedXRegister)
            {
                return false;
            }

            Action setup;
            if (MatchesVariables(invoke.Arguments, inputs))
            {
                setup = () => { };
            }
            else if (inputs.Length == 2 && invoke.Arguments is [Expr.Variable a, var second, Expr.Variable b, var fourth]
                && inputs[0].Name == a.Name && inputs[1].Name == b.Name && TryFoldSourceConstant(second, out var x)
                && TryFoldSourceConstant(fourth, out var y))
            {
                setup = () =>
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.EmitConstant(y, 3);
                    owner.EmitConstant(x, 1);
                };
            }
            else
            {
                return false;
            }

            int caught = Label();
            int extended = triple ? Label() : 0;
            int pair = triple ? Label() : 0;
            int success = Label();
            int denied = Label();
            int scalar = triple ? 0 : Label();
            int unmatched = Label();

            EmitFrameAllocation(inputs.Length, 2);
            SaveOutgoingX(saved, 0);
            EnterCatch(1, caught);
            setup();
            var previous = EmitBranchCall(invoke, location);
            EmitOwnedRecordHeap(3, 1);
            EmitCallbackPair(wrapped);
            EndCatch(1, caught);
            if (triple)
            {
                EmitPairOrTripleDispatch(unmatched, pair, extended);
                Mark(extended);
                emitOther(previous, unmatched);
                Mark(pair);
            }
            else
            {
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 0);
                owner.Op(TestArity, LabelTag, unmatched);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomSelection(
                1,
                unmatched,
                other.Name,
                denied,
                tag.Name,
                success
            );
            Mark(success);
            owner.MoveToX0(XRegisterTag, 2);
            if (result is Expr.Call apply)
            {
                Tail(
                    apply,
                    successModule,
                    previous,
                    2
                );
            }
            else
            {
                owner.EmitFrameReturn(2);
            }

            Mark(denied);
            owner.MoveToX0(XRegisterTag, 2);
            Tail(
                propagate,
                rejected,
                previous,
                2
            );
            if (!triple)
            {
                Mark(scalar);
                emitOther(previous, unmatched);
            }

            Mark(unmatched);
            if (ReadStackFreeThrow(rethrow, requireCallerHandler: true) is { } raised)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                Tail(
                    raised,
                    ErlangModuleNames.Module,
                    previous,
                    2
                );
            }
            else
            {
                Tail(
                    rethrow,
                    ErlangModuleNames.Module,
                    previous,
                    2
                );
            }

            return true;

            void Tail(
                Expr.Call call,
                string? module,
                BeamSourceLocation at,
                int slots
            )
            {
                if (module is not null)
                {
                    owner.EmitCallLine(call, at);
                }
                EmitTerminalCallTail(
                    call,
                    module,
                    true,
                    slots
                );
            }
        }

        // The two tagged arms share the projection after catch_end.
        // Only the exceptional path needs the projected reason. Leave
        // the untagged result in X0 for the normal tail call.
        private bool TryEmitCaughtReasonSelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call guarded },
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Literal { Value: Atom key }] }],
                            Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom detail }, ..] } error] } special
                        },
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom same }, Pattern.Variable reason] }],
                            Body: Expr.Call { Function: AutoImportNames.Exit } propagate
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable value], Body: Expr.Call success
                        }]
                    }
                } row]
                || !HasUnconditionalParameters(row) || !tag.Equals(same)
                || !HasOrdinaryClosedTryTarget(guarded) || !HasOrdinaryClosedTryTarget(success)
                || !owner.ResolvesErlangBif(special) || !owner.ResolvesErlangBif(propagate)
                || IsWildcard(value) || IsWildcard(reason)
                || !MatchesVariables(propagate.Arguments, reason) || !MatchesVariables(success.Arguments, value))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters) || !MatchesVariables(guarded.Arguments, parameters)
                || parameters.Any(p => p.Name == reason.Name || p.Name == value.Name))
            {
                return false;
            }

            var saved = new List<int>();
            foreach (var argument in error.Items.Skip(1))
            {
                if (argument is not Expr.Variable variable)
                {
                    return false;
                }

                int source = Array.FindIndex(parameters, p => p.Name == variable.Name);
                if (source < 0)
                {
                    return false;
                }

                saved.Add(source);
            }

            if (saved.Count == 0)
            {
                return false;
            }

            var registers = saved.Distinct().OrderDescending().ToArray();
            int token = registers.Length;
            int frame = token + 1;
            int handler = Label();
            int forward = Label();
            int normal = Label();
            EmitFrameAllocation(function.Arity, frame);
            for (int slot = 0; slot < token; slot++)
            {
                SaveOutgoingX(registers[slot], slot);
            }

            EnterCatch(token, handler);
            EmitBranchCall(guarded, location);
            EndCatch(token, handler);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                normal
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitColumnComparison(0, key, forward);
            EmitOwnedRecordHeap(error.Items.Count + 1, 0);
            var fields = new (int Tag, int Value)[error.Items.Count];
            fields[0] = (AtomTag, owner.Intern(detail.Name));
            for (int i = 0; i < saved.Count; i++)
            {
                fields[i + 1] = (YRegisterTag, Array.IndexOf(registers, saved[i]));
            }

            owner.EmitTagMatchTuple(0, fields);
            EmitBranchTail(special with { Module = ErlangModuleNames.Module }, frame, location);
            Mark(forward);
            EmitBranchTail(propagate with { Module = ErlangModuleNames.Module }, frame, location);
            Mark(normal);
            int target = owner.LocalCallTarget(success.Function, 1, entries[(success.Function, 1)]);
            EmitTailLocal(target, 1, frame);

            return true;
        }

        // Match the final list before installing the handler. On a
        // nonempty cursor, split its cells directly into their home slots.
        // Keep X0 until all checks on a nested error payload have passed.
        private bool TryEmitProtectedCursorJoin(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.List { Items: [Erlang.Pattern.Literal last], Tail: null },
                        var nil, Erlang.Pattern.Variable output],
                    Body: Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false } reverse
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: null },
                        var empty, Erlang.Pattern.Variable saved], Body: Expr.Call single
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable second, Erlang.Pattern.Variable source, var end, Erlang.Pattern.Variable prior],
                    Body: Expr.Call entire
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable data,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable p, Expr.Variable q, Expr.Variable r, var seed] } read },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable next, Erlang.Pattern.Variable updated] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable rest,
                                    Expr.List { Items: [Expr.Variable result], Tail: Expr.Variable original }]
                            } recur
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom exitTag },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom nested }, Erlang.Pattern.Tuple payload] }]
                            }],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Exit,
                                Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Tuple detail] }]
                            } reject
                        }]
                    } choice
                }]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || !IsEmptyListPattern(end)
                || IsWildcard(output) || unused.Name == output.Name || !MatchesVariables(reverse.Arguments, output)
                || !DistinctBindings(item, saved) || first.Name == item.Name || first.Name == saved.Name
                || !DistinctBindings(source, prior) || second.Name == source.Name || second.Name == prior.Name
                || ReadExit(single, item, saved) is not { } singleton || ReadExit(entire, source, prior) is not { } general
                || !DistinctBindings(
                    state,
                    data,
                    head,
                    tail,
                    acc,
                    value,
                    next,
                    updated
                )
                || p.Name != state.Name || q.Name != data.Name || r.Name != head.Name || !IsNilExpression(seed)
                || x.Name != updated.Name || y.Name != next.Name || rest.Name != tail.Name || result.Name != value.Name
                || original.Name != acc.Name || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                || !HasOrdinaryClosedTryTarget(read) || !owner.ResolvesErlangBif(reject))
            {
                return false;
            }

            var parts = payload.Items.OfType<Erlang.Pattern.Variable>().ToArray();
            if (parts.Length != payload.Items.Count || parts.Length < 2 || parts.Length >= FirstReservedXRegister
                || !DistinctBindings([state, data, head, tail, acc, .. parts]))
            {
                return false;
            }

            var slots = new[] { tail.Name, head.Name, acc.Name, data.Name, state.Name };
            var fields = new Dictionary<string, (int Tag, int Value)>(StringComparer.Ordinal);
            for (int i = 0; i < slots.Length; i++)
            {
                fields.Add(slots[i], (YRegisterTag, i));
            }

            // X1 holds the payload. Consume it in the final projection.
            for (int i = 0; i < parts.Length; i++)
            {
                int destination = i == parts.Length - 1 ? 1 : i == 0 ? 0 : i + 1;
                fields.Add(parts[i].Name, (XRegisterTag, destination));
            }

            var operands = new List<(int Tag, int Value)>();
            foreach (var field in detail.Items)
            {
                if (field is not Expr.Variable variable || !fields.TryGetValue(variable.Name, out var operand))
                {
                    return false;
                }

                operands.Add(operand);
            }

            if (operands.Distinct().Count() != fields.Count)
            {
                return false;
            }

            int notLast = Label();
            int inspect = Label();
            int handler = Label();
            int success = Label();
            int exceptional = Label();
            int exhausted = Label();
            int invalid = Label();
            owner.EmitNonemptyList(1, inspect);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            EmitColumnComparison(4, last.Value, notLast);
            owner.EmitNilTest(XRegisterTag, 5, inspect);
            owner.EmitNilTest(XRegisterTag, 2, inspect);
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitLine(CallLocation(reverse, location));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ListModuleNames.Module, ListModuleNames.Reverse, 1));
            Mark(notLast);
            owner.EmitNilTest(XRegisterTag, 5, inspect);
            owner.EmitNilTest(XRegisterTag, 2, inspect);
            singleton(4);
            Mark(inspect);
            owner.EmitNonemptyList(2, exhausted);
            int token = slots.Length;
            int frame = token + 1;
            EmitFrameAllocation(function.Arity, frame);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.EmitListParts(
                2,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EnterCatch(token, handler);
            owner.EmitConstant(Nil.Value, 3);
            ReloadOutgoingY(1, 2);
            EmitBranchCall(read, location);
            EndCatch(token, handler);
            owner.EmitTupleArityDispatch(invalid, [(2, exceptional), (3, success)]);
            Mark(success);
            EmitOwnedRecordHeap(2, 1);
            owner.EmitTuplePart(0, 0, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                2,
                3
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            ReloadOutgoingY(0, 2);
            int entry = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
            EmitTailLocal(entry, function.Arity, frame);

            Mark(exceptional);
            owner.EmitTuplePart(0, 0, 1);
            EmitColumnComparison(1, exitTag, invalid);
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                2,
                nested,
                invalid
            );
            owner.EmitTuplePart(1, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                parts.Length,
                invalid
            );
            EmitOwnedRecordHeap(operands.Count + 4, 2);
            for (int i = 0; i < parts.Length; i++)
            {
                owner.EmitTuplePart(1, i, fields[parts[i].Name].Value);
            }

            owner.EmitTagMatchTuple(0, operands.ToArray());
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(wrapper.Name)), (XRegisterTag, 0));
            EmitBranchTail(reject with { Module = ErlangModuleNames.Module }, frame, location);
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 2, failure);
            general(1);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            Action<int>? ReadExit(Expr.Call call, Erlang.Pattern.Variable data, Erlang.Pattern.Variable acc)
            {
                if (call is not
                    {
                        Function: AutoImportNames.Exit, Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom outer }, Expr.Tuple
                            {
                                Items: [
                        Expr.Literal { Value: Atom inner }, Expr.Variable element, Expr.Variable buffer]
                            }]
                        }]
                    }
                    || !owner.ResolvesErlangBif(call) || element.Name != data.Name || buffer.Name != acc.Name)
                {
                    return null;
                }

                return register =>
                {
                    EmitOwnedRecordHeap(7, Math.Max(function.Arity, register + 1));
                    owner.EmitTagMatchTuple(
                        0,
                        (AtomTag, owner.Intern(inner.Name)),
                        (XRegisterTag, register),
                        (XRegisterTag, 3)
                    );
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(outer.Name)), (XRegisterTag, 0));
                    owner.EmitCallLine(call, location);
                    owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
                };
            }
        }

        // Clause order for zipped lists is significant. A cons pair
        // enters the protected call even if the first head is empty.
        // Length guards run on the failed column or returned tuple only.
        private bool TryEmitProtectedZipReduction(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, var nil, var empty, Erlang.Pattern.Literal { Value: Integer end },
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer marker }], Tail: Erlang.Pattern.Variable result }, Erlang.Pattern.Variable ignored],
                    Body: Expr.Call { DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Reverse } reverse
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c, Erlang.Pattern.Literal { Value: Integer zero },
                    Erlang.Pattern.Variable d, Erlang.Pattern.Variable e], Body: Expr.Call
                    {
                        Arguments: [Expr.Variable v, Expr.Variable x, Expr.Variable y, Expr.Literal reset,
                        Expr.List { Items: [Expr.Literal seed], Tail: Expr.Variable z }, Expr.Variable flag]
                    } restart
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable left },
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable right },
                    Erlang.Pattern.Variable limit, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable skip],
                    Body: Expr.Case { Value: Expr.Catch { Operand: Expr.Call read } } choice
                },
                var last, var missing])
            {
                return false;
            }

            var bound = new[] { context, first, left, second, right, limit, acc };
            if (!IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || IsWildcard(result)
                || !DistinctBindings(new[] { unused, result, ignored }.Where(p => !IsWildcard(p)).ToArray())
                || !MatchesVariables(reverse.Arguments, result) || !DistinctBindings(
                    a,
                    b,
                    c,
                    d,
                    e
                )
                || v.Name != a.Name || x.Name != b.Name || y.Name != c.Name || z.Name != d.Name || flag.Name != e.Name
                || !reset.Value.Equals(end) || !seed.Value.Equals(marker) || !zero.Value.IsZero || end.Value.IsZero
                || !DistinctBindings(bound) || !IsWildcard(skip) && bound.Any(p => p.Name == skip.Name)
                || !MatchesVariables(
                    read.Arguments,
                    context,
                    first,
                    second,
                    limit,
                    acc
                )
                || !HasOrdinaryClosedTryTarget(read) || !Self(restart)
                || ReadResidual(last, true) is not { } onLast || ReadResidual(missing, false) is not { } onMissing)
            {
                return false;
            }

            if (choice.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom exitTag }, Erlang.Pattern.Variable reason] }],
                    Body: Expr.Call { Function: AutoImportNames.Exit } exit
                },
                {
                    Guard: var guard3, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable r, Erlang.Pattern.Variable data] }],
                    Body: Expr.Call { Arguments: [Expr.Variable ys, Expr.Call insert] } finish3
                },
                { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable t, Erlang.Pattern.Variable n, Erlang.Pattern.Variable buffer] }], Body: Expr.Call next3 },
                {
                    Guard: var guard2, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom shortTag }, Erlang.Pattern.Variable shortValue] }],
                    Body: Expr.Call finish2
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable mode, Erlang.Pattern.Variable value] }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable state, Expr.Variable xs, Expr.Variable tail, Expr.Literal initial,
                        Expr.List { Items: [Expr.Literal pad], Tail: Expr.Variable previous }, Expr.Variable observed]
                    } next2
                }])
            {
                return false;
            }

            if (!Fresh(reason) || !MatchesVariables(exit.Arguments, reason) || !owner.ResolvesErlangBif(exit)
                || !Fresh(r, data) || !EndGuard(guard3) || !MatchesVariables(insert.Arguments, r, data)
                || ys.Name != right.Name || !HasOrdinaryClosedTryTarget(finish3) || !HasOrdinaryClosedTryTarget(insert)
                || !Fresh(t, n, buffer) || !Self(next3) || !MatchesVariables(
                    next3.Arguments,
                    context,
                    left,
                    right,
                    n,
                    buffer,
                    t
                )
                || !Fresh(shortValue) || !EndGuard(guard2) || !HasOrdinaryClosedTryTarget(finish2)
                || !MatchesVariables(finish2.Arguments, right, shortValue) || TermOrder.Compare(exitTag, shortTag, exact: true) >= 0
                || !Fresh(mode, value) || !Self(next2) || state.Name != context.Name || xs.Name != left.Name
                || tail.Name != right.Name || !initial.Value.Equals(end) || !pad.Value.Equals(marker)
                || previous.Name != value.Name || observed.Name != mode.Name)
            {
                return false;
            }

            int restartAt = Label();
            int consume = Label();
            int handler = Label();
            int triple = Label();
            int continue3 = Label();
            int pair = Label();
            int close = Label();
            int propagate = Label();
            int continue2 = Label();
            int residual = Label();
            int exhausted = Label();
            int invalid = Label();
            int entry = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
            owner.EmitNilTest(XRegisterTag, 1, restartAt);
            owner.EmitNilTest(XRegisterTag, 2, restartAt);
            EmitColumnComparison(3, end, restartAt);
            owner.EmitNonemptyList(4, restartAt);
            owner.EmitListParts(
                4,
                XRegisterTag,
                6,
                XRegisterTag,
                7
            );
            EmitColumnComparison(6, marker, restartAt);
            owner.MoveToX0(XRegisterTag, 7);
            owner.EmitLine(CallLocation(reverse, location));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ListModuleNames.Module, ListModuleNames.Reverse, 1));
            Mark(restartAt);
            EmitColumnComparison(3, zero, consume);
            EmitOwnedRecordHeap(2, function.Arity);
            Reset(4);
            EmitTailLocal(entry, function.Arity, null);
            Mark(consume);
            owner.EmitNonemptyList(1, exhausted);
            owner.EmitListParts(
                1,
                XRegisterTag,
                6,
                XRegisterTag,
                7
            );
            owner.EmitNonemptyList(2, residual);
            EmitFrameAllocation(8, 4);
            SaveOutgoingX(7, 1);
            SaveOutgoingX(0, 2);
            owner.EmitListParts(
                2,
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            EnterCatch(3, handler);
            owner.MoveRegister(
                XRegisterTag,
                6,
                XRegisterTag,
                1
            );
            EmitBranchCall(read, location);
            EndCatch(3, handler);
            owner.EmitTupleArityDispatch(invalid, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            EmitColumnComparison(1, tag, continue3);
            Length(continue3, 3, true);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(insert, location);
            Finish(finish3, 1);
            Mark(continue3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            Continue();
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.EmitMembershipSelectTable(continue2, [(exitTag, propagate), (shortTag, close)]);
            Mark(close);
            Length(continue2, 2, true);
            Finish(finish2, 4);
            Mark(propagate);
            EmitBranchTail(exit with { Module = ErlangModuleNames.Module }, 4, location);
            Mark(continue2);
            EmitOwnedRecordHeap(2, 2);
            Reset(0);
            Continue();
            Mark(residual);
            owner.EmitNilTest(XRegisterTag, 6, failure);
            owner.EmitNilTest(XRegisterTag, 7, failure);
            onLast();
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            onMissing();
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool Fresh(params Erlang.Pattern.Variable[] vars) => DistinctBindings([.. bound, .. vars])
                && (IsWildcard(skip) || vars.All(p => p.Name != skip.Name));

            bool Self(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call);

            bool EndGuard(Expr? guard) => guard is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual, Left: Expr.Call length,
                Right: Expr.Literal { Value: Integer target }
            } && target.Value.IsZero && ReadsLength(length, left.Name);

            void Reset(int source)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, source);
                owner.Operand(XRegisterTag, 4);
                owner.EmitConstant(end, 3);
            }

            void Continue()
            {
                ReloadOutgoingY(0, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                EmitTailLocal(entry, function.Arity, 4);
            }

            void Finish(Expr.Call target, int frame)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(target.Function, 2, entries[(target.Function, 2)]), 2, frame);
            }

            void Length(int fail, int live, bool final)
            {
                owner.Op(GcBifOne, LabelTag, fail);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
                owner.Operand(final ? YRegisterTag : XRegisterTag, final ? 1 : 2);
                owner.Operand(XRegisterTag, live);
                owner.Op(final ? ExactEqualTest : IsGreaterOrEqual, LabelTag, fail);
                owner.EmitTypedRegister(
                    live,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                owner.LiteralOperand(Term.I(final ? 0 : 1));
            }

            Action? ReadResidual(Clause row, bool singleton)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable input, var shape, Erlang.Pattern.Variable pending, Erlang.Pattern.Variable size,
                            Erlang.Pattern.Variable data, var status],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Call test,
                            Right: Expr.Literal { Value: Integer min }
                        },
                        Body: Expr.Call
                        {
                            Function: AutoImportNames.Exit,
                            Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple detail] }]
                        } fail
                    } || !ReadsLength(test, pending.Name) || !min.Value.IsZero || !owner.ResolvesErlangBif(fail))
                {
                    return null;
                }

                Atom? mode = null;
                if (singleton)
                {
                    if (shape is not Erlang.Pattern.List { Items: [var item], Tail: null } || !IsEmptyListPattern(item)
                        || status is not Erlang.Pattern.Variable flag || !DistinctBindings(
                            input,
                            pending,
                            size,
                            data,
                            flag
                        )
                        || !MatchesVariables(
                            detail.Items,
                            input,
                            pending,
                            size,
                            data,
                            flag
                        ))
                    {
                        return null;
                    }
                }
                else if (!IsEmptyListPattern(shape) || status is not Erlang.Pattern.Literal { Value: Atom expected }
                    || !DistinctBindings(
                        input,
                        pending,
                        size,
                        data
                    ) || !MatchesVariables(
                        detail.Items,
                        input,
                        pending,
                        size,
                        data
                    ))
                {
                    return null;
                }
                else
                {
                    mode = expected;
                }

                return () =>
                {
                    if (mode is not null)
                    {
                        EmitColumnComparison(5, mode, failure);
                    }

                    Length(failure, function.Arity, false);
                    EmitOwnedRecordHeap(detail.Items.Count + 4, detail.Items.Count + 1);
                    owner.EmitTagMatchTuple(
                        0,
                        Enumerable.Range(0, function.Arity).Where(i => i != 1)
                        .Take(detail.Items.Count).Select(i => ((int)XRegisterTag, i)).ToArray()
                    );
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                    owner.EmitCallLine(fail, location);
                    owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, fail.Function, 1));
                };
            }
        }

        // Protected zip producers retain the two tails until the
        // selector runs. The old catch token can hold the selected
        // payload after catch_end, including across a recursive call.
        private bool TryEmitProtectedZipProducer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                { Guard: null, Patterns: [var nil, var empty, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable ignored], Body: var done },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable left },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable right }, Erlang.Pattern.Variable index, Erlang.Pattern.Variable total],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Binary difference, Expr.Call length] } read
                        }
                    } choice
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable x, var end, Erlang.Pattern.Variable i, Erlang.Pattern.Variable n], Body: Expr.Call missing },
                { Guard: null, Body: Expr.Call other } fallback])
            {
                return false;
            }

            var bound = new[] { first, left, second, right, index, total };
            if (!IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || !IsNilExpression(done)
                || unused.Name == ignored.Name && !IsWildcard(ignored) || !DistinctBindings(bound)
                || a.Name != first.Name || b.Name != second.Name || !Difference(difference) || !ReadsLength(length, left.Name)
                || !HasOrdinaryClosedTryTarget(read) || !IsEmptyListPattern(end) || !DistinctBindings(x, i, n)
                || !HasUnconditionalParameters(fallback) || !DistinctBindings(fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || ReadFailure(missing, [x, i, n], [0, 2, 3]) is not { } missingExit
                || ReadFailure(other, fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray(), [0, 1, 2, 3]) is not { } otherExit)
            {
                return false;
            }

            if (choice.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom exitTag },
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable reason, Erlang.Pattern.Variable info] }]
                    }],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit, Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Variable r,
                        Expr.Tuple { Items: [Expr.Variable level, Expr.Variable detail] }]
                        }]
                    } exit
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom skip }], Body: Expr.Call retry },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom cons }, Erlang.Pattern.Variable item] }],
                    Body: Expr.List { Items: [Expr.Variable keep], Tail: Expr.Call collect }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Variable last] }],
                    Body: Expr.List { Items: [Expr.Variable finish], Tail: null }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unexpected],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit, Arguments: [Expr.Tuple
                        { Items: [Expr.Literal { Value: Atom error }, Expr.Variable reject] }]
                    } fail
                }])
            {
                return false;
            }

            if (!DistinctBindings([.. bound, reason, info]) || r.Name != reason.Name || level.Name != index.Name || detail.Name != info.Name
                || !DistinctBindings([.. bound, item]) || keep.Name != item.Name
                || !DistinctBindings([.. bound, last]) || finish.Name != last.Name
                || !DistinctBindings([.. bound, unexpected]) || reject.Name != unexpected.Name
                || !owner.ResolvesErlangBif(exit) || !owner.ResolvesErlangBif(fail)
                || new[] { exitTag, cons, stop }.Distinct().Count() != 3
                || !Advance(retry) || !Advance(collect))
            {
                return false;
            }

            bool seeded = false;
            bool positive = HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
            {
                if (ReferenceEquals(call, retry) || ReferenceEquals(call, collect))
                {
                    return true;
                }

                if (call.Arguments[2] is not Expr.Literal { Value: Integer start } || !start.Value.IsOne)
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) && seeded;
            int noLeft = Label();
            int noRight = Label();
            int handler = Label();
            int scalar = Label();
            int invalid = Label();
            int mismatch = Label();
            int entry = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
            owner.EmitNonemptyList(0, noLeft);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.EmitNonemptyList(1, noRight);
            EmitFrameAllocation(6, 6);
            SaveOutgoingX(5, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(2, 4);
            owner.EmitListParts(
                1,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EnterCatch(5, handler);
            var at = location;
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            EmitCheckedArithmetic(difference.Operator, 6);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(length, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(XRegisterTag, 5);
            owner.Operand(XRegisterTag, 3);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 4);
            EmitBranchCall(read, CallLocation(length, at));
            EndCatch(5, handler);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(
                0,
                1,
                5,
                XRegisterTag,
                YRegisterTag
            );
            var table = new[] { stop, cons, exitTag }.OrderByDescending(atom => atom, Comparer<Atom>.Create(CompareAtoms))
                .Select(atom => (Tag: atom, Start: Label())).ToArray();
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.EmitMembershipSelectTable(invalid, table.Reverse().Select(row => ((Term)row.Tag, row.Start)).ToArray());
            foreach (var (tag, label) in table)
            {
                Mark(label);
                if (tag.Equals(stop))
                {
                    EmitOwnedRecordHeap(2, 0);
                    EmitFormatCons(
                        YRegisterTag,
                        5,
                        null,
                        0,
                        0
                    );
                    owner.EmitFrameReturn(6);
                }
                else if (tag.Equals(cons))
                {
                    Continue(collect, true);
                }
                else
                {
                    EmitTupleShapeTest(
                        YRegisterTag,
                        5,
                        2,
                        invalid
                    );
                    EmitOwnedRecordHeap(6, 0);
                    EmitSavedTuplePart(
                        5,
                        0,
                        XRegisterTag,
                        0
                    );
                    EmitSavedTuplePart(
                        5,
                        1,
                        XRegisterTag,
                        1
                    );
                    owner.EmitTagMatchTuple(1, (YRegisterTag, 4), (XRegisterTag, 1));
                    owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                    EmitBranchTail(exit with { Module = ErlangModuleNames.Module }, 6, location);
                }
            }

            Mark(scalar);
            EmitColumnComparison(0, skip, invalid);
            Continue(retry, false);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(error.Name)), (XRegisterTag, 0));
            EmitBranchTail(fail with { Module = ErlangModuleNames.Module }, 6, location);
            Mark(noLeft);
            owner.EmitNilTest(XRegisterTag, 0, noRight);
            owner.EmitNilTest(XRegisterTag, 1, mismatch);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(noRight);
            owner.EmitNilTest(XRegisterTag, 1, mismatch);
            missingExit();
            Mark(mismatch);
            otherExit();

            return true;

            bool Difference(Expr.Binary op) => op is { Operator: ErlangOperators.Minus, Left: Expr.Variable lhs, Right: Expr.Variable rhs }
                && lhs.Name == total.Name && rhs.Name == second.Name;

            bool Advance(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call)
                && call.Arguments is [Expr.Variable xs, Expr.Variable ys,
                    Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable cursor, Right: Expr.Literal { Value: Integer stride } },
                    Expr.Binary diff] && xs.Name == left.Name && ys.Name == right.Name && cursor.Name == index.Name
                && stride.Value.Sign > 0 && Difference(diff);

            void Continue(Expr.Call call, bool construct)
            {
                var advance = (Expr.Binary)call.Arguments[2];
                var diff = (Expr.Binary)call.Arguments[3];
                var previous = location;
                owner.EmitArithmeticLine(advance.SourceLine, ref previous);
                EmitCheckedArithmetic(advance.Operator, 0);
                if (positive)
                {
                    owner.EmitTypedRegister(
                        4,
                        IntegerTypeBits,
                        1,
                        registerTag: YRegisterTag
                    );
                }
                else
                {
                    owner.Operand(YRegisterTag, 4);
                }

                owner.LiteralOperand(((Expr.Literal)advance.Right).Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitArithmeticLine(diff.SourceLine, ref previous);
                EmitCheckedArithmetic(diff.Operator, 1);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 3);
                ReloadOutgoingY(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(2, 0);
                if (construct)
                {
                    EmitRangeTrim(5, 1);
                    owner.EmitLine(CallLocation(call, previous));
                    Call(null, function.Name, function.Arity);
                    EmitOwnedRecordHeap(2, 1);
                    EmitFormatCons(
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        0,
                        0
                    );
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    EmitTailLocal(entry, function.Arity, 6);
                }
            }

            Action? ReadFailure(Expr.Call call, Erlang.Pattern.Variable[] parameters, int[] registers)
            {
                if (call is not
                    {
                        Function: AutoImportNames.Exit, Arguments: [Expr.Tuple
                        { Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple fields] }]
                    }
                    || !owner.ResolvesErlangBif(call) || !MatchesVariables(fields.Items, parameters))
                {
                    return null;
                }

                return () =>
                {
                    EmitOwnedRecordHeap(registers.Length + 4, function.Arity);
                    owner.EmitTagMatchTuple(0, registers.Select(value => ((int)XRegisterTag, value)).ToArray());
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                    owner.EmitCallLine(call, location);
                    owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
                };
            }
        }

        private bool TryEmitEntryCatchResultDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    { Items: [Expr.Call before, Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Case decision }, Expr.Variable returned] }
                } clause]
                || !HasUnconditionalParameters(clause) || binding.Name != returned.Name
                || binding.Name == VariableScopeNames.Wildcard
                || decision.Value is not Expr.Catch { Operand: Expr.Call protectedCall }
                || !TryResolveOrdinaryCall(protectedCall, out string? protectedModule)
                || decision.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: "ok" } ok }],
                    Body: Expr.Literal { Value: Atom { Name: "ok" } }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom { Name: "error" } error }, Pattern.Variable errorValue] }],
                    Body: Expr.Tuple errorTuple
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom { Name: "EXIT" } exit },
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom nestedTag }, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }]
                    }],
                    Body: var specialResult
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom { Name: "EXIT" } }, Pattern.Variable exitValue] }],
                    Body: Expr.Tuple exitTuple
                },
                { Guard: null, Patterns: [Pattern.Variable otherValue], Body: Expr.Tuple otherTuple }
                ]
                || !Wraps(errorTuple, errorValue) || !Wraps(exitTuple, exitValue) || !Wraps(otherTuple, otherValue)
                || !AttributeLiteral.TryNormalizeConstant(specialResult, out Term special))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(binding.Name, StringComparer.Ordinal)
                || parameters.Contains(errorValue.Name, StringComparer.Ordinal)
                || parameters.Contains(exitValue.Name, StringComparer.Ordinal)
                || parameters.Contains(otherValue.Name, StringComparer.Ordinal)
                || ReadEntryCall(before, parameters) is not { } entry)
            {
                return false;
            }

            var sources = new List<int>();
            foreach (var argument in protectedCall.Arguments)
            {
                if (argument is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                int register = Array.IndexOf(parameters, variable.Name);
                if (register < 0)
                {
                    return false;
                }

                sources.Add(register);
            }

            int[] saved = sources.AsEnumerable().Reverse().Distinct().ToArray();
            int token = saved.Length;
            int size = token + 1;
            int handler = Label();
            int unwrap = Label();
            int scalar = Label();
            int identity = Label();
            int wrap = Label();
            EmitFrameAllocation(function.Arity, size);
            EmitFrameInitialization(token, size);
            for (int slot = 0; slot < saved.Length; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    saved[slot],
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(entry);
            EnterCatch(token, handler);
            for (int register = sources.Count - 1; register >= 0; register--)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    Array.IndexOf(saved, sources[register]),
                    XRegisterTag,
                    register
                );
            }

            EmitFrameInitialization(0, token);
            owner.EmitCallLine(protectedCall, CallLocation(before, location));
            Call(protectedModule, protectedCall.Function, protectedCall.Arguments.Count);
            EndCatch(token, handler);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, wrap);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.Operand(LabelTag, wrap);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(exit);
            owner.Operand(LabelTag, unwrap);
            owner.LiteralOperand(error);
            owner.Operand(LabelTag, identity);

            Mark(unwrap);
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                nestedTag,
                wrap
            );
            owner.EmitConstant(special, 0);
            owner.EmitFrameReturn(size);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, wrap);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(ok);
            Mark(identity);
            owner.EmitFrameReturn(size);
            Mark(wrap);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(size);

            return true;

            static bool Wraps(Expr.Tuple tuple, Pattern.Variable variable) =>
                variable.Name != VariableScopeNames.Wildcard && tuple.Items is
                    [Expr.Literal { Value: Atom { Name: "error" } }, Expr.Variable value] && value.Name == variable.Name;
        }

        private bool TryEmitDiscardedEntryCatch(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Catch { Operand: Expr.Call guarded }, ..]
                    } sequence
                } clause])
            {
                return false;
            }

            if (sequence.Items is [_, Expr.Literal result] && HasUnconditionalParameters(clause))
            {
                var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(item => item.Name).ToArray();
                if (ReadEntryCall(guarded, parameters) is not { } entry)
                {
                    return false;
                }

                EmitFrameAllocation(EntryCallLiveCount(entry, parameters), 1);
                EmitDiscardedProtection(0, () => EmitEntryCall(entry));
                owner.EmitConstant(result.Value, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (sequence.Items is not [_, Expr.Call effect, Expr.Call { Arguments.Count: 0 } tail]
                || guarded.Arguments is not [Expr.RecordAccess { Value: Expr.Variable record } access, ..]
                || guarded.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(guarded, out var guardedModule)
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule)
                || !TryResolveOrdinaryCallTarget(tail, out var tailModule))
            {
                return false;
            }

            // The tag check proves the field access cannot fail. Keep the
            // receiver in X until the protected call consumes its argument.
            var bindings = new HashSet<string>(StringComparer.Ordinal);
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            int input = -1;
            for (int index = 0; index < function.Arity; index++)
            {
                var pattern = clause.Patterns[index];
                if (IsEffectWildcard(pattern))
                {
                    continue;
                }

                if (pattern is Pattern.Variable unused && bindings.Add(unused.Name))
                {
                    continue;
                }

                if (input >= 0 || pattern is not AliasPattern alias
                    || (alias.Left as Pattern.Variable ?? alias.Right as Pattern.Variable) is not { } name
                    || name.Name != record.Name || !bindings.Add(name.Name)
                    || EntryShape(alias) is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                    || tag.Name != access.Name || tuple.Items.Count != access.Arity)
                {
                    return false;
                }

                input = index;
                for (int field = 1; field < tuple.Items.Count; field++)
                {
                    if (IsEffectWildcard(tuple.Items[field]))
                    {
                        continue;
                    }

                    if (tuple.Items[field] is not Pattern.Variable value || !bindings.Add(value.Name))
                    {
                        return false;
                    }

                    fields.Add(value.Name, field);
                }
            }

            var sources = new List<int>();
            foreach (var argument in effect.Arguments)
            {
                if (argument is not Expr.Variable variable || !fields.TryGetValue(variable.Name, out int source))
                {
                    return false;
                }

                sources.Add(source);
            }

            int token = sources.Count;
            if (input < 0 || token == 0 || token >= FirstReservedXRegister || sources.Distinct().Count() != token)
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int index = 1; index < guarded.Arguments.Count; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(guarded.Arguments[index], out Term constant))
                {
                    return false;
                }

                constants.Add((index, constant));
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                input,
                Term.A(access.Name),
                access.Arity
            );
            int width = token + 1;
            EmitFrameAllocation(input + 1, width);
            for (int index = 0; index < token; index++)
            {
                owner.EmitTuplePart(
                    input,
                    sources[index],
                    token - index - 1,
                    outputTag: YRegisterTag
                );
            }

            EmitDiscardedProtection(token, () =>
            {
                owner.EmitTuplePart(input, access.Index, 0);
                EmitEntryCall(new EntryCall(
                    guarded,
                    guardedModule,
                    [],
                    constants
                ));
            });
            for (int index = token - 1; index >= 0; index--)
            {
                ReloadOutgoingY(token - index - 1, index);
            }

            EmitRangeTrim(width, 0);
            owner.EmitCallLine(effect, CallLocation(guarded, location));
            Call(effectModule, effect.Function, token);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                tailModule,
                [],
                []
            ), CallLocation(effect, location), 0);

            return true;
        }

        private void EmitDiscardedProtection(int token, Action emit)
        {
            // A discarded catch has no EXIT value to construct. Pop the tag
            // on both edges before reusing its slot in the continuation.
            int handler = Label();
            int resume = Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            emit();
            owner.Op(TryEnd, YRegisterTag, token);
            JumpTo(resume);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            Mark(resume);
        }

        private bool TryEmitDiscardedBranchCatch(FunctionDefinition function)
        {
            if (TryEmitDiscardedEntryCatch(function, owner.nextLabel - 2))
            {
                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call selector,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable ignored] }],
                            Body: Expr.Sequence { Items: [Expr.Catch { Operand: Expr.Call cleanup }, Expr.Literal success] }
                        },
                        { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Literal failure }
                    ]
                    }
                } clause] || !HasUnconditionalParameters(clause)
                || !TryResolveOrdinaryCall(cleanup, out string? cleanupModule))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(ignored.Name, StringComparer.Ordinal) && ignored.Name != VariableScopeNames.Wildcard
                || parameters.Contains(fallback.Name, StringComparer.Ordinal) && fallback.Name != VariableScopeNames.Wildcard
                || ReadEntryCall(selector, parameters) is not { } selection)
            {
                return false;
            }

            var sources = new List<int>();
            foreach (var argument in cleanup.Arguments)
            {
                if (argument is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                int register = Array.IndexOf(parameters, variable.Name);
                if (register < 0)
                {
                    return false;
                }

                sources.Add(register);
            }

            int[] saved = sources.AsEnumerable().Reverse().Distinct().ToArray();
            int token = saved.Length;
            int size = token + 1;
            int handler = Label();
            int result = Label();
            int other = Label();
            EmitFrameAllocation(function.Arity, size);
            EmitFrameInitialization(token, size);
            for (int slot = 0; slot < saved.Length; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    saved[slot],
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(selection);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                other
            );
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            for (int register = sources.Count - 1; register >= 0; register--)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    Array.IndexOf(saved, sources[register]),
                    XRegisterTag,
                    register
                );
            }

            EmitFrameInitialization(0, token);
            owner.EmitCallLine(cleanup, CallLocation(selector, location));
            Call(cleanupModule, cleanup.Function, cleanup.Arguments.Count);
            owner.Op(TryEnd, YRegisterTag, token);
            JumpTo(result);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            Mark(result);
            owner.EmitConstant(success.Value, 0);
            owner.EmitFrameReturn(size);
            Mark(other);
            owner.EmitConstant(failure.Value, 0);
            owner.EmitFrameReturn(size);

            return true;
        }

        private bool TryEmitNestedListCallCatch(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second, Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable binding,
                            Value: Expr.Call
                            {
                                Arguments:
                                    [
                                        var prefix,
                                        Expr.Call
                                    {
                                        Arguments:
                                            [Expr.List { Tail: null, Items: [Expr.Variable head, Expr.Variable next, var suffix] }]
                                    } inner,
                                        Expr.Variable forwarded
                                    ]
                            } outer
                        },
                            Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments:
                                [var format, Expr.List { Tail: null, Items: [Expr.Variable result] }]
                            } finish
                        }
                        ]
                    }
                }
                ]
                || !DistinctBindings(
                    first,
                    second,
                    saved,
                    binding
                )
                || first.Name != head.Name || second.Name != next.Name || saved.Name != forwarded.Name
                || binding.Name != result.Name
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term prefixValue)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out Term suffixValue)
                || !AttributeLiteral.TryNormalizeConstant(format, out Term formatValue)
                || !TryResolveOrdinaryCall(inner, out string? innerModule, preparedArgument: 0)
                || !TryResolveOrdinaryCall(outer, out string? outerModule, preparedArgument: 1)
                || !TryResolveOrdinaryCall(finish, out string? finishModule, preparedArgument: 1))
            {
                return false;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.Op(PutList, XRegisterTag, 1);
            owner.LiteralOperand(new Cons(suffixValue, Nil.Value));
            owner.Operand(XRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(inner, location);
            Call(innerModule, inner.Function, 1);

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
                2
            );
            owner.EmitSlotKills([0]);
            owner.EmitConstant(prefixValue, 0);
            var previous = CallLocation(inner, location);
            owner.EmitCallLine(outer, previous);
            Call(outerModule, outer.Function, 3);

            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 1);
            int handler = Label();
            EnterCatch(0, handler);
            owner.EmitConstant(formatValue, 0);
            owner.EmitCallLine(finish, CallLocation(outer, previous));
            Call(finishModule, finish.Function, 2);
            EndCatch(0, handler);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitCaughtTaggedSingleton(FunctionDefinition function)
        {
            if (ReadCaughtTaggedSingleton(function) is not { } plan
                || !TryEmitDirectCatch(function with { Clauses = [plan.Clause with { Body = plan.Caught }] }, emitReturn: false))
            {
                return false;
            }

            int failure = Label();
            owner.Op(IsNonemptyList, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                1,
                2,
                plan.Tag,
                failure
            );
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 1, 0);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(plan.ResultTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(failure);
            owner.EmitConstant(plan.Fallback, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitCaughtTaggedApply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [] } selector,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable target] }],
                            Body: Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    DynamicRemote: true, Arguments: [
                                Expr.Variable module, Expr.Variable method, Expr.List
                                    {
                                        Tail: null, Items: [
                                    Expr.Variable first, Expr.Variable second
                                ]
                                    }
                            ]
                                } invocation
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                            Body: Expr.Literal other
                        }
                    ]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || target.Name != module.Name
                || clause.Patterns.Count != 3
                || ReadEntryCall(selector, []) is not { Module: null } selection
                || !localFunctions.TryGetValue((selector.Function, 0), out var callee)
                || ReadCaughtTaggedSingleton(callee) is not { ResultTag: Atom resultAtom, Fallback: Atom }
                || resultAtom.Name != tag.Name)
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (target.Name == VariableScopeNames.Wildcard || inputs.Contains(target.Name, StringComparer.Ordinal)
                || !inputs.SequenceEqual(new[] { method.Name, first.Name, second.Name }, StringComparer.Ordinal)
                || !DistinctBindings(clause.Patterns.Cast<Pattern.Variable>().ToArray()))
            {
                return false;
            }

            const int token = 3;
            const int size = token + 1;
            int handler = Label();
            int failure = Label();
            EmitFrameAllocation(function.Arity, size);
            EmitFrameInitialization(token, size);
            for (int slot = 0; slot < token; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    token - 1 - slot,
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(selection);
            owner.Op(IsTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            EnterCatch(token, handler);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitFrameInitialization(0, token);
            owner.EmitCallLine(invocation, CallLocation(selector, location));
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            EndCatch(token, handler);
            owner.EmitFrameReturn(size);
            Mark(failure);
            owner.EmitConstant(other.Value, 0);
            owner.EmitFrameReturn(size);

            return true;
        }

        private sealed record CaughtTaggedSingleton(
            Clause Clause,
            Expr.Catch Caught,
            Atom Tag,
            Term ResultTag,
            Term Fallback
        );

        private static CaughtTaggedSingleton? ReadCaughtTaggedSingleton(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { DynamicRemote: false } } protectedCall,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.List
                            {
                                Tail: null, Items: [
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom inputTag }, Pattern.Variable binding] }
                        ]
                            }], Body: Expr.Tuple { Items: [Expr.Literal outputTag, Expr.Variable returned] }
                        },
                        { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal other }
                    ]
                    }
                } source]
                || binding.Name == VariableScopeNames.Wildcard || binding.Name != returned.Name
                || source.Patterns.OfType<Pattern.Variable>().Any(parameter => parameter.Name == binding.Name))
            {
                return null;
            }

            return new(
                source,
                protectedCall,
                inputTag,
                outputTag.Value,
                other.Value
            );
        }

        private bool TryEmitFramelessTailOrCaughtCall(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not
                [
                { Guard: null, Body: Expr.Call immediate } matched,
                { Guard: null, Body: Expr.Catch { Operand: Expr.Call protectedCall } } fallback
                ]
                || !HasUnconditionalParameters(fallback))
            {
                return false;
            }

            Pattern[] bindings = matched.Patterns.ToArray();
            int tested = Array.FindIndex(bindings, pattern => pattern is Pattern.Literal { Value: Atom });
            if (tested < 0 || bindings[tested] is not Pattern.Literal { Value: Atom selector })
            {
                return false;
            }

            bindings[tested] = new Pattern.Variable(VariableScopeNames.Wildcard);
            if (!HasUnconditionalParameters(matched with { Patterns = bindings }))
            {
                return false;
            }

            string[] directParameters = bindings.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            string[] caughtParameters = fallback.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (ReadEntryCall(immediate, directParameters) is not { } tail
                || ReadEntryCall(protectedCall, caughtParameters) is not { } guarded)
            {
                return false;
            }

            // Only the catch arm has a value that survives the call. Its
            // token can use the first Y slot without spilling either arm's inputs.
            int protectedBranch = Label();
            owner.Op(ExactEqualTest, LabelTag, protectedBranch);
            owner.Operand(XRegisterTag, tested);
            owner.LiteralOperand(selector);
            EmitRegisterTailCall(tail);

            Mark(protectedBranch);
            int handler = Label();
            EmitFrameAllocation(EntryCallLiveCount(guarded, caughtParameters), 1);
            EnterCatch(0, handler);
            EmitEntryCall(guarded);
            EndCatch(0, handler);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitDirectCatch(FunctionDefinition function, bool emitReturn = true)
        {

            if (emitReturn && TryEmitFramelessTailOrCaughtCall(function))
            {
                return true;
            }


            if (function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            Expr? carried = null;
            Expr.Catch? caught = clause.Body as Expr.Catch;
            if (clause.Body is Expr.Tuple { Items: [Expr.Catch nested, Expr.Variable retained] })
            {
                caught = nested;
                carried = retained;
            }
            if (carried is null && caught is not null && AttributeLiteral.TryNormalizeConstant(caught.Operand, out Term constant))
            {
                owner.EmitConstant(constant, 0);
                owner.instructions.WriteByte(Return);

                return true;
            }
            if (caught?.Operand is not Expr.Call { DynamicRemote: false } call
                || !call.Arguments.All(IsCallOperand))
            {
                return false;
            }

            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            int carriedRegister = carried is Expr.Variable variable ? ArgumentRegister(clause, variable.Name) : -1;
            int live = carriedRegister + 1;
            for (int register = 0; register < call.Arguments.Count; register++)
            {
                if (call.Arguments[register] is Expr.Variable argument)
                {
                    int source = ArgumentRegister(clause, argument.Name);
                    live = Math.Max(live, source + 1);
                    if (register != source)
                    {
                        moves.Add((register, source));
                    }
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(call.Arguments[register], out Term value);
                    constants.Add((register, value));
                }
            }

            int token = carriedRegister < 0 ? 0 : 1;
            int handler = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, token + 1);
            owner.Operand(BeamWire.UnsignedTag, live);
            if (carriedRegister >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    carriedRegister,
                    YRegisterTag,
                    0
                );
            }
            EnterCatch(token, handler);
            owner.EmitArgumentMoves(moves, constants);
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, call.Arguments.Count);
            EndCatch(token, handler);
            if (carriedRegister >= 0)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            }
            if (emitReturn)
            {
                owner.EmitFrameReturn(token + 1);
            }

            return true;
        }

        private bool TryEmitEntryCaughtCall(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                { Guard: null, Body: Expr.Case { Value: Expr.Catch { Operand: Expr.Call call } } decision } clause
                ]
                || !HasUnconditionalParameters(clause)
                || ReadUsedEntryParameters(clause with { Body = decision with { Value = new Expr.Literal(Nil.Value) } })
                    is not { Count: 0 })
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (ReadEntryCall(call, parameters) is not { } protectedCall)
            {
                return TryEmitCaughtFunctionContainer(decision, call, parameters);
            }

            if (ReadRegisterCase(decision, new Dictionary<string, int>(StringComparer.Ordinal)) is not { } result)
            {
                return false;
            }

            // Only the catch tag survives the protected call.
            int handler = Label();
            EmitFrameAllocation(EntryCallLiveCount(protectedCall, parameters), 1);
            EnterCatch(0, handler);
            EmitEntryCall(protectedCall);
            EndCatch(0, handler);
            EmitRegisterCase(result, 1, CallLocation(call, location));

            return true;
        }

        private sealed record EntryCaughtApply(
            Expr.Case Decision,
            Expr.Call Call,
            int Arity,
            List<(int Destination, int Source)> Moves,
            List<(int Destination, Term Value)> Constants,
            HashSet<string> Survivors
        );

        private static EntryCaughtApply? ReadEntryCaughtApply(Clause clause)
        {
            if (clause.Body is not Expr.Case
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Call { DynamicRemote: true, Arguments: [var module, var function, Expr.List { Tail: null } args] } call
                    }
                } decision
                || ReadUsedEntryParameters(clause with { Body = decision with { Value = new Expr.Literal(Nil.Value) } }) is not { } survivors)
            {
                return null;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            Expr[] operands = [.. args.Items, module, function];
            for (int register = 0; register < operands.Length; register++)
            {
                if (operands[register] is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard
                    && Array.IndexOf(parameters, variable.Name) is int source && source >= 0)
                {
                    if (source != register)
                    {
                        moves.Add((register, source));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(operands[register], out Term literal))
                {
                    constants.Add((register, literal));
                }
                else
                {
                    return null;
                }
            }

            return new EntryCaughtApply(
                decision,
                call,
                args.Items.Count,
                moves,
                constants,
                survivors
            );
        }

        private void EmitEntryCaughtApply(EntryCaughtApply plan)
        {
            int token = nextSlot;
            int handler = Label();
            EnterCatch(Slot(), handler);
            owner.EmitOrderedTailMoves(plan.Moves, plan.Constants);
            owner.EmitCallLine(plan.Call, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, plan.Arity);
            EndCatch(token, handler);
            nextSlot = token;
            if (!TryEmitCaughtLiteralBranches(plan.Decision) && !TryEmitTerminalTaggedCase(plan.Decision, requireSharedTail: true))
            {
                EmitCase(
                    plan.Decision,
                    null,
                    inputPrepared: true,
                    reuseBranchSlots: true
                );
                owner.EmitFrameReturn(frameSize);
            }
        }

        private sealed record RegisterCaseCons(int Destination, CaseTupleOperand Head, CaseTupleOperand Tail);

        private sealed record RegisterCaseResult(
            int? Slot,
            Term? Constant,
            EntryCall? Tail = null,
            CaseTuplePlan? Tuple = null,
            RegisterCaseCons? Cons = null,
            BeamSourceLocation? FailureLocation = null,
            EntryCall? TupleCall = null,
            (int Slot, int Field)? DeferredField = null,
            RegisterCaseCallSequence? Sequence = null,
            bool KeepFrame = false,
            int? Register = null,
            NestedRegisterCase? NestedCase = null
        );

        private sealed record NestedRegisterCase(
            EntryCall Selector,
            RegisterCase Plan,
            int[] ExpiredSlots,
            (int Slot, bool Reuse)? Spill,
            int? ProjectedSlot = null
        );

        private sealed record RegisterCase(
            byte Opcode,
            Term? Key,
            RegisterCaseResult? Match,
            RegisterCaseResult Fallback,
            IReadOnlyList<(Term Key, RegisterCaseResult Result)>? Dispatch = null,
            int TupleArity = 0,
            int Field = -1,
            int FieldRegister = 0,
            IReadOnlyList<RegisterCase>? Tests = null,
            (int Field, int Arity)? NestedField = null,
            int? FieldSlot = null,
            bool KnownTupleTag = false,
            Expr.Call? ExhaustedChoice = null
        );

        private bool TryEmitCaughtLiteralBranches(Expr.Case decision)
        {
            if (ReadRegisterCase(decision, variables) is not { } plan)
            {
                return false;
            }

            EmitRegisterCase(plan, frameSize, CallLocation((Expr.Call)((Expr.Catch)decision.Value).Operand, location));

            return true;
        }

        private bool TryEmitNilTailTupleFallback(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.List { Items.Count: 0, Tail: null } or Pattern.Literal { Value: Nil }],
                    Body: Expr.Call { Arguments.Count: 0 } call
                },
                { Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Tuple tuple }
                ]
                || input.Name == VariableScopeNames.Wildcard
                || ReadEntryCall(call, []) is not { } tail
                || ReadCaseTuple(tuple, input.Name, new Dictionary<string, int>(StringComparer.Ordinal)) is not { UsesSelector: true } result)
            {
                return false;
            }

            int fallback = Label();
            owner.EmitNilTest(XRegisterTag, 0, fallback);
            EmitRegisterTailTarget(tail.Call with { Module = tail.Module }, 0);
            Mark(fallback);
            EmitCaseTuple(result);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitLiteralEntryCallCase(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, Pattern.Variable input], Body: var body },
                { Guard: null } fallback
                ]
                || input.Name == VariableScopeNames.Wildcard || !HasUnconditionalParameters(fallback)
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out Term rejected))
            {
                return false;
            }

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            if (body is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Pattern.Variable binding, Value: var value }, Expr.Case continuation]
                } && binding.Name != input.Name && binding.Name != VariableScopeNames.Wildcard
                && AttributeLiteral.TryNormalizeConstant(value, out Term constant))
            {
                constants.Add(binding.Name, constant);
                body = continuation;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call
                    { Arguments: [var first, var second, Expr.List { Items: [Expr.Variable item], Tail: null }] } call
                } decision
                || item.Name != input.Name
                || !AttributeLiteral.TryNormalizeConstant(first, out Term argument0, constants)
                || !AttributeLiteral.TryNormalizeConstant(second, out Term argument1, constants))
            {
                return false;
            }

            var prepared = call with { Arguments = [new Expr.Literal(argument0), new Expr.Literal(argument1), new Expr.Literal(Nil.Value)] };
            if (!TryResolveOrdinaryCall(prepared, out string? module))
            {
                return false;
            }

            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [input.Name] = 0 };
            if (ReadRegisterCase(decision, saved) is not
                {
                    Opcode: IsTaggedTuple, Dispatch: null, Tests: null, Field: >= 0,
                    Match.Tuple: not null, Fallback: { Slot: null, Constant: null, Tail: null, Tuple: null }
                } plan)
            {
                return false;
            }

            int caseFailure = Label();
            int entryFailure = Label();
            owner.Op(ExactEqualTest, LabelTag, entryFailure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.Op(PutList, XRegisterTag, 1);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(argument1, 1);
            owner.EmitConstant(argument0, 0);
            owner.EmitCallLine(call, location);
            Call(module, call.Function, 3);
            EmitRegisterCase(
                plan,
                1,
                CallLocation(call, location),
                preparedFailure: caseFailure
            );
            Mark(entryFailure);
            owner.EmitConstant(rejected, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitEntryCallCaseWithFallback(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call call,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal key], Body: var matched },
                    { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: var fallback }
                    ]
                } || !AttributeLiteral.TryNormalizeConstant(matched, out Term constant)
                || ReadUsedEntryParameters(clause with { Body = fallback }) is not { } used)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (ReadEntryCall(call, parameters) is not { } plan)
            {
                return false;
            }

            EmitFrameAllocation(parameters.Length, frameSize);
            EmitFrameInitialization(used.Count, frameSize);
            for (int index = parameters.Length - 1; index >= 0; index--)
            {
                if (used.Contains(parameters[index]))
                {
                    int slot = Slot();
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        YRegisterTag,
                        slot
                    );
                    variables.Add(parameters[index], slot);
                }
            }

            EmitEntryCall(plan);
            int failure = Label();
            owner.Op(ExactEqualTest, LabelTag, failure);
            if (ReadCallResultUnion(call) is int resultType and > 0)
            {
                owner.EmitTypedRegister(0, resultType);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.LiteralOperand(key.Value);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn(frameSize);

            Mark(failure);
            if (fallback is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call read },
                        Expr.Call tail
                    ]
                }
                && result.Name != VariableScopeNames.Wildcard
                && !parameters.Contains(result.Name, StringComparer.Ordinal)
                && ReadForwardedCall(new Expr.Sequence([tail]), result.Name, parameters) is { } forwarded)
            {
                Expression(read);

                return EmitForwardedCall(forwarded, CallLocation(read, location));
            }

            if (!TailLocal(fallback, reuseCallSlots: true))
            {
                EmitReturnExpression(fallback, reuseCallSlots: true);
                owner.EmitFrameReturn(frameSize);
            }

            return true;
        }

        private bool TryEmitCallCaseSharedNilOrAtomReturn(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call call,
                    Clauses: [var first, var second,
                    { Guard: null, Patterns: [Pattern.Variable unmatched], Body: Expr.Variable returned }]
                }
                || unmatched.Name == VariableScopeNames.Wildcard || unmatched.Name != returned.Name)
            {
                return false;
            }

            if (first.Patterns is [Pattern.Literal { Value: Atom }])
            {
                (first, second) = (second, first);
            }

            if (first is not
                {
                    Guard: null, Body: Expr.Variable fallback, Patterns:
                [Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil }]
                }
                || second is not { Guard: null, Body: Expr.Variable same, Patterns: [Pattern.Literal { Value: Atom key }] }
                || fallback.Name != same.Name)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            int saved = Array.IndexOf(parameters, fallback.Name);
            if (saved < 0 || parameters.Contains(unmatched.Name, StringComparer.Ordinal)
                || ReadEntryCall(call, parameters) is not { } plan)
            {
                return false;
            }

            EmitFrameAllocation(parameters.Length, 1);
            owner.MoveRegister(
                XRegisterTag,
                saved,
                YRegisterTag,
                0
            );
            EmitEntryCall(plan);

            int nilTest = Label();
            int sharedReturn = Label();
            int unchanged = Label();
            owner.Op(IsAtom, LabelTag, nilTest);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(key);
            owner.Op(Jump, LabelTag, sharedReturn);
            Mark(nilTest);
            owner.EmitNilTest(XRegisterTag, 0, unchanged);
            Mark(sharedReturn);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitGuardedSelectorReturn(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call call,
                    Clauses: [
                    { Patterns: [Pattern.Variable selected], Guard: { } guard, Body: Expr.Variable returned } success,
                    { Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Guard: null, Body: Expr.Variable fallback }
                    ]
                }
                || selected.Name == VariableScopeNames.Wildcard || selected.Name != returned.Name
                || !CanEmitSeparateEntryGuard(success, guard))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            int saved = Array.IndexOf(parameters, fallback.Name);
            if (saved < 0 || fallback.Name == VariableScopeNames.Wildcard
                || parameters.Contains(selected.Name, StringComparer.Ordinal))
            {
                return false;
            }

            if (parentFunction is { Clauses: [var original] } function && ReferenceEquals(clause, original)
                && ReadPrivateBranchConstants(function, parameters, new HashSet<string>(StringComparer.Ordinal) { fallback.Name })
                    is { } constants)
            {
                call = (Expr.Call)SubstituteConstants(call, constants);
            }

            if (ReadEntryCall(call, parameters) is not { } plan)
            {
                return false;
            }

            EmitFrameAllocation(parameters.Length, 1);
            owner.MoveRegister(
                XRegisterTag,
                saved,
                YRegisterTag,
                0
            );
            EmitEntryCall(plan);

            int failure = Label();
            if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso, Right: Expr.Binary comparison } conjunction
                && ReadEntryTypeGuard(success, conjunction.Left) is { Opcode: IsInteger }
                && ReadEntryComparisonOpcode(success, comparison) is IsLess or IsGreaterOrEqual)
            {
                EmitEntryGuardPrefix(success, conjunction.Left, failure);
                byte opcode = GuardComparisonOpcode(comparison);
                bool reverse = comparison.Operator is ErlangOperators.Greater or ErlangOperators.LessOrEqual;
                owner.Op(opcode, LabelTag, failure);
                WriteIntegerOperand(reverse ? comparison.Right : comparison.Left);
                WriteIntegerOperand(reverse ? comparison.Left : comparison.Right);
            }
            else
            {
                EmitEntryGuardPrefix(success, guard, failure);
            }

            owner.EmitFrameReturn(1);
            Mark(failure);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(1);

            return true;

            void WriteIntegerOperand(Expr operand)
            {
                if (operand is Expr.Variable)
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                }
                else
                {
                    EmitDirectOperand(success, operand);
                }
            }
        }

        private bool TryEmitEntryRegisterCase(Clause clause)
        {
            if (TryEmitCheckedResultRecordContinuation(clause)
                || TryEmitCallCaseSharedNilOrAtomReturn(clause)
                || TryEmitGuardedSelectorReturn(clause))
            {
                return true;
            }

            if (ReadEntryRegisterCase(clause, specializeBranchInputs: true) is not { } entry)
            {
                return false;
            }

            bool exactTupleTest = owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && owner.OnLoadFunction is null && recursiveClosure is null
                && parentFunction is { } caller && !owner.IsDeclaredNative((caller.Name, caller.Arity))
                && clause.Body is Expr.Case { Value: Expr.Call direct } && ReferenceEquals(entry.Read, direct)
                && entry.Case is { Opcode: IsTaggedTuple, Key: Atom tag, TupleArity: > 0, Tests: null }
                && HasExactAtomOrTaggedTupleResult(entry.Selector.Call, tag, entry.Case.TupleArity);

            EmitEntryRegisterCase(entry, exactTupleTest: exactTupleTest);

            return true;
        }

        private sealed record EntryRegisterCase(
            EntrySelector Selector,
            RegisterCase Case,
            Expr.Call Read,
            string[] Parameters,
            (int Tuple, int Field, int Register)? Deferred = null,
            bool PreserveSelector = false,
            int ProjectionDestination = 0,
            CallListExtraction? Extraction = null,
            bool ReserveNestedSlot = false,
            int CallSequenceSlots = 0,
            (int Field, int Register)[]? SavedTupleFields = null
        );

        private static Expr SkipDiscardedRegisterCaseLiterals(Expr body)
        {
            while (body is Expr.Sequence { Items.Count: >= 2 } sequence
                && sequence.Items.SkipLast(1).All(item => AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                body = sequence.Items[^1];
            }

            return body;
        }

        private static Expr.Case? ReadCallSelectorCase(
            Expr body,
            out (Expr.Call Call, Pattern.Variable Result, bool Preserve)? preceding
        )
        {
            preceding = null;
            if (body is Expr.Case { Value: Expr.Call } direct)
            {
                return direct;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                        Value: Expr.Call prefix
                    },
                        Expr.Case decision
                    ]
                }
                || ReadUsedEntryParameters(new Clause([result], null,
                    decision with { Value = new Expr.Literal(Nil.Value) })) is not { } used)
            {
                return null;
            }

            if (decision.Value is Expr.Variable variable && variable.Name == result.Name)
            {
                return used.Count == 0 ? decision with { Value = prefix } : null;
            }

            if (decision.Value is not Expr.Call)
            {
                return null;
            }

            preceding = (prefix, result, used.Count != 0);

            return decision;
        }

        private EntryRegisterCase? ReadEntryRegisterCase(
            Clause clause,
            (int Tuple, int Field, int Register)? field = null,
            (int Head, int Tail)? listParts = null,
            bool projectAnyArgument = false,
            bool specializeBranchInputs = false,
            CallListExtraction? extraction = null,
            IReadOnlySet<int>? entryTupleFields = null,
            bool allowEmptyListArm = false
        )
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause))
            {
                return null;
            }

            Expr body = SkipDiscardedRegisterCaseLiterals(clause.Body);
            var candidate = ReadCallSelectorCase(body, out var preceding);
            (TaggedCallMatch Check, int? Field)? taggedPrefix = null;
            if (candidate is null && body is Expr.Sequence { Items: [var prefixMatch, Expr.Case { Value: Expr.Call } taggedCase] }
                && ReadSimpleTaggedCallMatch(prefixMatch) is { } tagged)
            {
                var payload = new Pattern.Variable(tagged.Payload?.Name ?? "\0discarded-tagged-case-prefix");
                if (clause.Patterns.OfType<Pattern.Variable>().Any(parameter => parameter.Name == payload.Name)
                    || ReadUsedEntryParameters(new Clause([payload], null,
                        taggedCase with { Value = new Expr.Literal(Nil.Value) })) is not { } payloadUses)
                {
                    return null;
                }

                candidate = taggedCase;
                preceding = (tagged.Check.Call, payload, payloadUses.Count != 0);
                bool usedBySelector = ((Expr.Call)taggedCase.Value).Arguments.OfType<Expr.Variable>()
                    .Any(argument => argument.Name == payload.Name);
                taggedPrefix = (tagged.Check, usedBySelector || payloadUses.Count != 0 ? tagged.Payload?.Field : null);
            }

            if (candidate is not { Value: Expr.Call read } decision
                || ReadUsedEntryParameters(clause with { Body = decision with { Value = new Expr.Literal(Nil.Value) } }) is not { } used)
            {
                return null;
            }

            if (body is Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable result }, _] }
                && clause.Patterns.OfType<Pattern.Variable>().Any(parameter => parameter.Name == result.Name))
            {
                return null;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            bool specializedInputs = false;
            if (specializeBranchInputs && used.Count != 0
                && parentFunction is { Clauses: [var original] } function && ReferenceEquals(clause, original)
                && ReadPrivateBranchConstants(function, parameters, used) is { Count: > 0 } constants)
            {
                var specialized = decision with
                {
                    Clauses = decision.Clauses.Select(branch => branch with
                    {
                        Body = SubstituteCaseBranchConstants(branch.Body, constants)
                    }).ToArray()
                };
                if (ReadUsedEntryParameters(clause with { Body = specialized with { Value = new Expr.Literal(Nil.Value) } })
                    is { } remaining)
                {
                    // The original arguments still feed the selector call.
                    decision = specialized;
                    used = remaining;
                    specializedInputs = true;
                }
            }

            int[] inputs = Enumerable.Range(0, parameters.Length).Where(index => used.Contains(parameters[index]))
                .OrderByDescending(index => extraction is { } list && index == list.Tail ? list.Head + 1 : index)
                .ToArray();
            if (listParts is { } pair)
            {
                int head = Array.IndexOf(inputs, pair.Head);
                int tail = Array.IndexOf(inputs, pair.Tail);
                if (head == tail + 1 && tail >= 0)
                {
                    (inputs[head], inputs[tail]) = (inputs[tail], inputs[head]);
                }
            }

            if (ReadEntrySelector(
                read,
                parameters,
                inputs,
                trimFrame: false,
                preceding: preceding is { } prefix ? (prefix.Call, prefix.Result.Name, prefix.Preserve) : null,
                taggedPrefix: taggedPrefix,
                extraction: extraction
            ) is not { } selector)
            {
                return RetryWithoutSpecialization();
            }

            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (int input in inputs)
            {
                saved.Add(parameters[input], Array.IndexOf(selector.Saved, input) + selector.SavedSlotOffset - selector.Trimmed);
            }

            if (preceding is { } binding && selector.PrefixResultSlot is int slot)
            {
                saved.Add(binding.Result.Name, slot - selector.Trimmed);
            }

            var plan = ReadRegisterCase(
                decision,
                saved,
                IsBooleanRegisterCaseSelector(selector.Call),
                allowUnmatchedLiterals: true,
                selectorCall: selector.Call,
                deferField: selector.Prefix is null,
                reuseMatchedLiteral: taggedPrefix is not null,
                allowEmptyListArm: allowEmptyListArm
            );
            bool reserveNestedSlot = false;
            if (selector.Prefix is null && extraction is null
                && (field is null && listParts is null || entryTupleFields is not null)
                && (entryTupleFields is null || inputs.Count(entryTupleFields.Contains) < 2)
                && decision.Clauses.Any(branch => branch.Body is Expr.Case { Value: Expr.Call }))
            {
                var shifted = saved.ToDictionary(binding => binding.Key, binding => binding.Value + 1, StringComparer.Ordinal);
                var reserved = ReadRegisterCase(
                    decision,
                    shifted,
                    IsBooleanRegisterCaseSelector(selector.Call),
                    allowUnmatchedLiterals: true,
                    selectorCall: selector.Call,
                    reservedNestedSlot: 0
                );
                if (reserved is not null && UsesReservedNestedSlot(reserved))
                {
                    plan = reserved;
                    reserveNestedSlot = true;
                }
            }

            int callSequenceSlots = 0;
            if (plan is null && selector.Prefix is null && extraction is null
                && field is null && listParts is null && !reserveNestedSlot
                && selector.FrameSize == saved.Count
                && decision.Clauses.Any(branch => branch.Body is Expr.Sequence { Items: [_, .., Expr.Call] }))
            {
                plan = ReadRegisterCase(
                    decision,
                    saved,
                    IsBooleanRegisterCaseSelector(selector.Call),
                    allowUnmatchedLiterals: true,
                    selectorCall: selector.Call,
                    deferField: true,
                    callSequenceSlots: 1
                );
                if (plan is not null)
                {
                    callSequenceSlots = 1;
                }
            }

            if (plan is null && selector.Prefix is null && extraction is null
                && field is null && listParts is null && !reserveNestedSlot
                && decision.Clauses is
                [
                { Guard: null, Patterns: [Pattern.Tuple { }] },
                { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returned }
                ]
                && fallback.Name == returned.Name && !saved.ContainsKey(fallback.Name))
            {
                var shifted = saved.ToDictionary(binding => binding.Key, binding => binding.Value + 1, StringComparer.Ordinal);
                if (ReadRegisterCase(
                    decision,
                    shifted,
                    allowUnmatchedLiterals: true,
                    selectorCall: selector.Call,
                    matchedTupleSlot: 0
                ) is { Match.Sequence.ReturnSlot: 0 } reuse)
                {
                    return new(
                        selector,
                        reuse,
                        read,
                        parameters,
                        PreserveSelector: true
                    );
                }
            }

            if (plan is null)
            {
                return RetryWithoutSpecialization();
            }

            bool preserveSelector = (plan.Tests ?? [plan]).Any(test => test.Match?.DeferredField is not null);
            if (extraction is { } extracted)
            {
                if (preserveSelector || !selector.Saved.Contains(extracted.Head) || !selector.Saved.Contains(extracted.Tail)
                    || selector.Prefix is null && !HasSequence(plan))
                {
                    return null;
                }

                if (selector.Prefix is not null)
                {
                    return new(
                        selector,
                        plan,
                        read,
                        parameters,
                        Extraction: extraction
                    );
                }

                string[] direct = (string[])parameters.Clone();
                direct[extracted.Head] = VariableScopeNames.Wildcard;
                direct[extracted.Tail] = VariableScopeNames.Wildcard;
                if (ReadEntryCall(read, direct, selector.StackInputs) is not { } fromList)
                {
                    return null;
                }

                return new(
                    selector with { Call = fromList },
                    plan,
                    read,
                    parameters,
                    Extraction: extraction
                );
            }

            if (preserveSelector)
            {
                var shifted = saved.ToDictionary(binding => binding.Key, binding => binding.Value + 1, StringComparer.Ordinal);
                if (ReadRegisterCase(
                    decision,
                    shifted,
                    IsBooleanRegisterCaseSelector(selector.Call),
                    allowUnmatchedLiterals: true,
                    selectorCall: selector.Call,
                    deferField: true,
                    callSequenceSlots: callSequenceSlots
                ) is not { } shiftedPlan)
                {
                    return RetryWithoutSpecialization();
                }

                plan = shiftedPlan;
            }

            if ((projectAnyArgument || plan.Match?.TupleCall is not null)
                && plan is { Opcode: IsTaggedTuple, TupleArity: 2, Key: Atom { Name: "ok" }, Tests: null }
                && selector.Call is { Module: "maps", Call: { Function: "find", Arguments.Count: 2 } })
            {
                plan = plan with { Opcode = IsTuple, TupleArity = 0, Key = null };
            }

            if (field is { } projection && selector.Prefix is null && !inputs.Contains(projection.Register))
            {
                string name = parameters[projection.Register];
                int destination = -1;
                for (int argument = 0; argument < read.Arguments.Count; argument++)
                {
                    if (read.Arguments[argument] is Expr.Variable variable && variable.Name == name)
                    {
                        if (destination >= 0)
                        {
                            destination = -1;
                            break;
                        }

                        destination = argument;
                    }
                }

                if (destination >= 0 && (projectAnyArgument || destination == 0)
                    && selector.Call.Moves.All(move => move.Source != destination))
                {
                    var call = selector.Call with { Moves = selector.Call.Moves.Where(move => move.Destination != destination).ToList() };

                    return new(
                        selector with { Call = call },
                        plan,
                        read,
                        parameters,
                        projection,
                        preserveSelector,
                        destination,
                        ReserveNestedSlot: reserveNestedSlot
                    );
                }
            }

            return new(
                selector,
                plan,
                read,
                parameters,
                PreserveSelector: preserveSelector,
                ReserveNestedSlot: reserveNestedSlot,
                CallSequenceSlots: callSequenceSlots
            );

            EntryRegisterCase? RetryWithoutSpecialization() =>
                specializedInputs ? ReadEntryRegisterCase(
                    clause,
                    field,
                    listParts,
                    projectAnyArgument,
                    entryTupleFields: entryTupleFields
                ) : null;

            static bool HasSequence(RegisterCase plan) =>
                plan.Fallback.Sequence is not null
                || (plan.Tests ?? [plan]).Any(test => test.Match?.Sequence is not null)
                || plan.Dispatch?.Any(arm => arm.Result.Sequence is not null) == true;

            static bool UsesReservedNestedSlot(RegisterCase plan) =>
                UsesSlot(plan.Fallback) || (plan.Tests ?? [plan]).Any(test => UsesSlot(test.Match))
                || plan.Dispatch?.Any(arm => UsesSlot(arm.Result)) == true;

            static bool UsesSlot(RegisterCaseResult? result) =>
                result?.NestedCase is { ProjectedSlot: 0 } or { Spill: { Slot: 0 } };
        }

        private Dictionary<string, Term>? ReadPrivateBranchConstants(
            FunctionDefinition function, string[] parameters, HashSet<string> used
        )
        {
            if (owner.ModuleOptimizationDisabled
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            int[] candidates = Enumerable.Range(0, parameters.Length).Where(index => used.Contains(parameters[index])).ToArray();
            var agreed = new Dictionary<int, Term>();
            bool first = true;
            var active = new HashSet<(string Name, int Arity, int Index)>();
            var proven = new Dictionary<(string Name, int Arity, int Index), Term>();
            bool closed = HasOnlyLocalCalls(
                function,
                parameters.Length,
                (caller, call) =>
            {
                foreach (int index in candidates)
                {
                    if (!first && !agreed.ContainsKey(index))
                    {
                        continue;
                    }

                    if (ReadArgument(caller, call, index) is not { } value)
                    {
                        agreed.Remove(index);
                    }
                    else if (first)
                    {
                        agreed.Add(index, value);
                    }
                    else if (!agreed[index].Equals(value))
                    {
                        agreed.Remove(index);
                    }
                }

                first = false;

                return agreed.Count != 0;
            }
            );

            return closed ? agreed.ToDictionary(binding => parameters[binding.Key], binding => binding.Value, StringComparer.Ordinal)
                : null;

            Term? ReadArgument(FunctionDefinition caller, Expr.Call call, int index)
            {
                if (call.Arguments[index] is Expr.Literal { Value: Atom or Integer or Nil } literal)
                {
                    return literal.Value;
                }

                if (call.Arguments[index] is not Expr.Variable { Name: not VariableScopeNames.Wildcard } variable)
                {
                    return null;
                }

                foreach (Clause clause in caller.Clauses)
                {
                    Expr tail = clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body;
                    if (ReferenceEquals(tail, call))
                    {
                        Term? matched = clause.Patterns.Select(pattern => ReadMatchedLiteral(pattern, variable.Name))
                            .FirstOrDefault(value => value is not null);
                        if (matched is not null)
                        {
                            return matched;
                        }

                        int source = Enumerable.Range(0, clause.Patterns.Count).FirstOrDefault(position =>
                            clause.Patterns[position] is Pattern.Variable parameter && parameter.Name == variable.Name, -1);

                        return source < 0 ? null : ReadParameter(caller, source);
                    }
                }

                return null;
            }

            static Term? ReadMatchedLiteral(Pattern pattern, string name) => pattern switch
            {
                AliasPattern { Left: Pattern.Variable variable, Right: Pattern.Literal { Value: Atom or Integer or Nil } literal }
                    when variable.Name == name => literal.Value,
                AliasPattern { Right: Pattern.Variable variable, Left: Pattern.Literal { Value: Atom or Integer or Nil } literal }
                    when variable.Name == name => literal.Value,
                AliasPattern alias => ReadMatchedLiteral(alias.Left, name) ?? ReadMatchedLiteral(alias.Right, name),
                Pattern.Tuple tuple => tuple.Items.Select(item => ReadMatchedLiteral(item, name))
                    .FirstOrDefault(value => value is not null),
                Pattern.List list => list.Items.Select(item => ReadMatchedLiteral(item, name))
                    .FirstOrDefault(value => value is not null) ?? (list.Tail is { } tail ? ReadMatchedLiteral(tail, name) : null),
                _ => null
            };

            Term? ReadParameter(FunctionDefinition target, int index)
            {
                var key = (target.Name, target.Arity, index);
                if (proven.TryGetValue(key, out Term? cached))
                {
                    return cached;
                }

                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !active.Add(key))
                {
                    return null;
                }

                Term? value = null;
                bool complete = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    Term? actual = ReadArgument(caller, call, index);
                    if (actual is null || value is not null && !value.Equals(actual))
                    {
                        return false;
                    }

                    value = actual;

                    return true;
                }
                );
                active.Remove(key);
                if (complete && value is not null)
                {
                    proven.Add(key, value);

                    return value;
                }

                return null;
            }
        }

        private static Expr SubstituteCaseBranchConstants(Expr body, Dictionary<string, Term> constants) =>
            body is Expr.Sequence { Items: [Expr.Match match, Expr.Tuple tuple] } sequence
                ? sequence with { Items = [match with { Value = SubstituteConstants(match.Value, constants) }, SubstituteConstants(tuple, constants)] }
                : SubstituteConstants(body, constants);

        private void EmitEntryRegisterCase(
            EntryRegisterCase entry,
            int? preparedCaseFailure = null,
            bool exactTupleTest = false,
            int? selectorTypeOverride = null
        )
        {
            int extra = entry.PreserveSelector || entry.ReserveNestedSlot ? 1 : 0;
            int? matchFailureOperand = null;
            int trimmed = EmitEntrySelector(
                entry.Selector,
                entry.Read,
                entry.Parameters,
                entry.Deferred,
                extra,
                entry.ProjectionDestination,
                position => matchFailureOperand = position,
                trailingSlots: entry.CallSequenceSlots,
                extraction: entry.Extraction,
                savedTupleFields: entry.SavedTupleFields
            );
            if (entry.PreserveSelector && (entry.Case.Tests ?? [entry.Case]).All(test => test.NestedField is null))
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
            }

            var beforeRead = entry.Selector.Prefix is { } prefix ? CallLocation(prefix.Call, location) : location;
            var selectorLocation = CallLocation(entry.Read, beforeRead);
            int selectorLineCount = owner.lineInstructions;
            EmitRegisterCase(
                entry.Case,
                entry.Selector.FrameSize + extra + entry.CallSequenceSlots - trimmed,
                selectorLocation,
                exactTupleTest ? AtomTypeBits | TupleTypeBits
                    : selectorTypeOverride
                        ?? RegisterCaseSelectorType(entry.Selector.Call, entry.Case.Opcode == IsTaggedTuple ? IsTuple : entry.Case.Opcode),
                preparedCaseFailure,
                exactTupleTest: exactTupleTest
            );
            if (entry.Selector.TaggedPrefix is { } tagged && matchFailureOperand is int operand)
            {
                int failure = Label();
                owner.deferredLabelOperands.Add((operand, failure));
                EmitTaggedCallMatchFailure(
                    tagged.Check.Match,
                    failure,
                    beforeRead,
                    selectorLocation,
                    forceLine: selectorLineCount != owner.lineInstructions
                );
            }
        }

        private RegisterCase? ReadRegisterCase(
            Expr.Case decision,
            Dictionary<string, int> saved,
            bool boolean = false,
            bool allowUnmatchedLiterals = false,
            EntryCall? selectorCall = null,
            bool deferField = false,
            bool reuseMatchedLiteral = false,
            int? reservedNestedSlot = null,
            int callSequenceSlots = 0,
            bool allowEmptyListArm = false,
            int? matchedTupleSlot = null
        )
        {
            if (selectorCall is { Module: null } generated
                && owner.capturedListFilters.ContainsKey((generated.Call.Function, generated.Call.Arguments.Count))
                && decision.Clauses is [var firstArm, var secondArm])
            {
                var empty = firstArm;
                var nonempty = secondArm;
                if (!IsEmptyArm(empty))
                {
                    (empty, nonempty) = (nonempty, empty);
                }

                if (IsEmptyArm(empty) && nonempty is { Guard: null, Patterns: [AliasPattern alias] }
                    && (alias.Left as Pattern.Variable ?? alias.Right as Pattern.Variable) is { } whole
                    && !saved.ContainsKey(whole.Name)
                    && (alias.Left is Pattern.Variable ? alias.Right : alias.Left) is Pattern.List
                    {
                        Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    }
                    && ReadResult(nonempty.Body, whole.Name) is { } present
                    && ReadResult(empty.Body, null) is { } absent)
                {
                    // The selector call has already cleared the frame when no branch carries a slot.
                    return new RegisterCase(
                        IsNonemptyList,
                        null,
                        present with { KeepFrame = saved.Count == 0 },
                        absent
                    );
                }
            }

            if (boolean && decision.Clauses is [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom first }], Body: var firstBody },
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom second }], Body: var secondBody }]
                && first.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False
                && second.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False
                && first.Name != second.Name
                && ReadResult(firstBody, null) is { } firstResult && ReadResult(secondBody, null) is { } secondResult)
            {
                if (first.Name == ErlangBooleanAtoms.False
                    && selectorCall is { Module: null }
                    && IsExhaustiveLocalBooleanSelector(selectorCall.Call)
                    && firstResult.Tail is { Module: null }
                    && secondResult.Tail is { Module: null }
                    || first.Name == ErlangBooleanAtoms.False
                    && selectorCall is { Module: ListModuleNames.Module, Call.Function: ListModuleNames.KeyMember, Call.Arguments.Count: 3 }
                    && firstResult.Constant is not null && secondResult.Tail is not null)
                {
                    (first, second) = (second, first);
                    (firstResult, secondResult) = (secondResult, firstResult);
                }

                return new(
                    ExactEqualTest,
                    first,
                    ReuseMatchedTailArgument(firstResult, first),
                    ReuseMatchedTailArgument(secondResult, second)
                );
            }

            if (allowUnmatchedLiterals && decision.Clauses[^1].Patterns is [Pattern.Literal { }]
                && ReadLiteralArms(decision.Clauses, keepSelector: true) is { Count: > 0 } literals)
            {
                if (literals.Count == 2 && selectorCall is { Module: null }
                    && HasExhaustiveLiteralResults(selectorCall.Call, literals.Select(arm => arm.Key)))
                {
                    Term firstKey = ((Pattern.Literal)decision.Clauses[0].Patterns[0]).Value;
                    var (match, alternate) = literals[0].Key.Equals(firstKey)
                        ? (literals[0], literals[1])
                        : (literals[1], literals[0]);

                    return new RegisterCase(
                        ExactEqualTest,
                        match.Key,
                        match.Result,
                        alternate.Result == new RegisterCaseResult(null, null)
                            ? new RegisterCaseResult(null, alternate.Key) : alternate.Result,
                        ExhaustedChoice: selectorCall.Call
                    );
                }

                var failureLocation = decision.SourceLine == 0
                    ? location
                    : new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine);
                var failure = new RegisterCaseResult(null, null, FailureLocation: failureLocation);

                return literals is [var only]
                    ? new RegisterCase(
                        ExactEqualTest,
                        only.Key,
                        only.Result,
                        failure
                    )
                    : new RegisterCase(
                        SelectValue,
                        null,
                        null,
                        failure,
                        literals
                    );
            }

            RegisterCaseResult otherwise;
            IEnumerable<Clause> branches;
            if (decision.Clauses.Count >= 2 && decision.Clauses[^1] is
                { Guard: null, Patterns: [Pattern.Variable fallback], Body: var unmatched }
                && !saved.ContainsKey(fallback.Name)
                && ReadResult(unmatched, fallback.Name) is { } fallbackResult)
            {
                otherwise = fallbackResult;
                branches = decision.Clauses.SkipLast(1);
                if (decision.Clauses.Count > 2 && ReadLiteralArms(branches) is { } dispatch)
                {
                    return new RegisterCase(
                        SelectValue,
                        null,
                        null,
                        otherwise,
                        dispatch
                    );
                }
            }
            else if (allowUnmatchedLiterals && decision.Clauses.Any(branch => branch.Patterns is [Pattern.Tuple { }]))
            {
                var source = decision.SourceLine == 0
                    ? location
                    : new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine);
                otherwise = new RegisterCaseResult(null, null, FailureLocation: source);
                branches = decision.Clauses;
            }
            else
            {
                return null;
            }

            var tests = new List<RegisterCase>();
            foreach (Clause branch in branches)
            {
                if (ReadTest(branch) is not { } test)
                {
                    return null;
                }

                tests.Add(test);
            }

            return tests.Count == 1 ? tests[0] : tests[0] with { Tests = tests };

            static bool IsEmptyArm(Clause arm) =>
                arm is { Guard: null, Patterns: [Pattern.Literal { Value: Nil } or Pattern.List { Items: [], Tail: null }] };

            List<(Term Key, RegisterCaseResult Result)>? ReadLiteralArms(
                IEnumerable<Clause> clauses,
                bool keepSelector = false
            )
            {
                var arms = new List<(Term Key, RegisterCaseResult Result)>();
                var keys = new HashSet<Term>();
                foreach (Clause candidate in clauses)
                {
                    if (candidate is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom or Integer } branchKey] }
                        || branchKey.Value is Integer integer && (integer.Value < int.MinValue || integer.Value > int.MaxValue)
                        || arms.Count != 0 && arms[0].Key.GetType() != branchKey.Value.GetType()
                        || !keys.Add(branchKey.Value)
                        || ReadResult(candidate.Body, null) is not { } result)
                    {
                        return null;
                    }

                    arms.Add((branchKey.Value, ReuseMatchedTailArgument(result, branchKey.Value)));
                }

                if (keepSelector)
                {
                    var counts = arms.Where(arm => arm.Result.Constant is not null)
                        .GroupBy(arm => arm.Result.Constant!)
                        .ToDictionary(group => group.Key, group => group.Count());
                    for (int index = 0; index < arms.Count; index++)
                    {
                        var (key, result) = arms[index];
                        if (result.Constant is { } returned && returned.Equals(key) && counts[returned] == 1)
                        {
                            arms[index] = (key, new RegisterCaseResult(null, null));
                        }
                    }
                }

                arms.Sort((left, right) => TermOrder.Compare(left.Key, right.Key, exact: true));

                return arms;
            }

            RegisterCase? ReadTest(Clause branch)
            {
                if (allowEmptyListArm && IsEmptyArm(branch) && ReadResult(branch.Body, null) is { } empty)
                {
                    return new RegisterCase(
                        IsNil,
                        null,
                        empty,
                        otherwise
                    );
                }
                if (matchedTupleSlot is int returnSlot && branch is
                    {
                        Guard: null,
                        Patterns: [Pattern.Tuple shape],
                        Body: Expr.Sequence { Items: [_, .., Expr.Tuple constructedResult] } effects
                    }
                    && ReadSingleTupleField(shape) is
                    { Field: Pattern.Variable { Name: not VariableScopeNames.Wildcard } matchedField } projection
                    && !saved.ContainsKey(matchedField.Name) && ReturnsMatchedValue(shape, constructedResult)
                    && ReadRegisterCaseCallSequence(
                        effects,
                        matchedField.Name,
                        saved,
                        matchedTupleSlot: returnSlot
                    ) is { } reuse)
                {
                    bool usesPayload = effects.Items.Take(effects.Items.Count - 1)
                        .SelectMany(LocalFunctionEntries.Walk)
                        .OfType<Expr.Variable>()
                        .Any(variable => variable.Name == matchedField.Name);

                    return new RegisterCase(
                        IsTaggedTuple,
                        projection.Tag,
                        new RegisterCaseResult(null, null, Sequence: reuse),
                        otherwise,
                        TupleArity: shape.Items.Count,
                        Field: usesPayload ? projection.Index : -1
                    );
                }

                // The Core alias pass can reuse the selector when all tuple elements match.
                if (branch is { Guard: null, Patterns: [Pattern.Tuple matched], Body: Expr.Tuple rebuilt }
                    && ReadSingleTupleField(matched) is
                    { Field: Pattern.Variable { Name: not VariableScopeNames.Wildcard } rebuiltField } whole
                    && !saved.ContainsKey(rebuiltField.Name) && ReturnsMatchedValue(matched, rebuilt))
                {
                    return new RegisterCase(
                        IsTaggedTuple,
                        whole.Tag,
                        new RegisterCaseResult(null, null),
                        otherwise,
                        TupleArity: matched.Items.Count
                    );
                }

                if (branch is { Guard: null, Patterns: [Pattern.Tuple tuple] }
                    && ReadSingleTupleField(tuple) is { Field: Pattern.Variable projected } access
                    && !saved.ContainsKey(projected.Name)
                    && (ReadResult(branch.Body, projected.Name, projectField: true)
                        ?? (deferField && projected.Name != VariableScopeNames.Wildcard
                            ? ReadCaseTupleCall(branch.Body, null, (projected.Name, access.Index)) : null))
                        is { } projectedResult)
                {
                    bool usesField = branch.Body is Expr.Variable variable && variable.Name == projected.Name
                        || projectedResult.TupleCall is null && projectedResult.Tuple?.UsesSelector == true
                        || projectedResult.NestedCase is { ProjectedSlot: not null } or { Spill: not null }
                        || (projectedResult.Sequence is not null || projectedResult.NestedCase is not null)
                            && LocalFunctionEntries.Walk(branch.Body)
                            .OfType<Expr.Variable>().Any(argument => argument.Name == projected.Name)
                        || projectedResult.TupleCall?.Call.Arguments.OfType<Expr.Variable>()
                            .Any(argument => argument.Name == projected.Name) == true;
                    if (branch.Body is Expr.Variable fieldResult && fieldResult.Name == projected.Name
                        && selectorCall is not null && ReadConstantCallProjection(selectorCall, tuple, access.Index) is { } constant)
                    {
                        projectedResult = new RegisterCaseResult(null, constant);
                        usesField = false;
                    }

                    int fieldRegister = 0;
                    if (projectedResult.NestedCase is { Spill: null, ProjectedSlot: null, Selector.RegisterConstructions: null } nestedCall)
                    {
                        int[] arguments = nestedCall.Selector.Call.Arguments.Select((argument, index) => (argument, index))
                            .Where(item => item.argument is Expr.Variable field && field.Name == projected.Name)
                            .Select(item => item.index).ToArray();
                        if (arguments is [var destination] && destination != 0)
                        {
                            fieldRegister = destination;
                            var moves = nestedCall.Selector.Moves.Where(move => move.Destination != destination).ToList();
                            projectedResult = projectedResult with
                            {
                                NestedCase = nestedCall with { Selector = nestedCall.Selector with { Moves = moves } }
                            };
                        }
                    }

                    if (projectedResult.Tail is { } tail)
                    {
                        int fieldArgument = Array.FindLastIndex(tail.Call.Arguments.ToArray(),
                            argument => argument is Expr.Variable field && field.Name == projected.Name);
                        if (fieldArgument >= 0)
                        {
                            usesField = true;
                            fieldRegister = fieldArgument;
                            var moves = tail.Moves.Where(move => move.Destination != fieldArgument)
                                .Select(move => (move.Destination, move.Source == 0 ? fieldArgument : move.Source)).ToList();
                            if (fieldArgument != 0 && tail.Call.Arguments[0] is Expr.Variable first
                                && first.Name == projected.Name)
                            {
                                moves.Add((0, fieldArgument));
                            }

                            projectedResult = projectedResult with { Tail = tail with { Moves = moves } };
                        }
                    }

                    return new RegisterCase(
                        IsTaggedTuple,
                        access.Tag,
                        projectedResult,
                        otherwise,
                        TupleArity: tuple.Items.Count,
                        Field: usesField ? access.Index : -1,
                        FieldRegister: fieldRegister,
                        FieldSlot: projectedResult.NestedCase?.ProjectedSlot,
                        KnownTupleTag: HasKnownKeyFindTag(selectorCall, access.Tag)
                    );
                }

                if (deferField && branch is { Guard: null, Patterns: [Pattern.Tuple outer] }
                    && ReadSingleTupleField(outer) is { Field: Pattern.Tuple inner } nested
                    && decision.Clauses.Count(candidate => candidate.Patterns is [Pattern.Tuple { }]) == 1
                    && inner.Items.All(item => item is Pattern.Variable { })
                    && inner.Items.OfType<Pattern.Variable>()
                        .Where(item => item.Name != VariableScopeNames.Wildcard).ToArray() is [var field]
                    && !saved.ContainsKey(field.Name)
                    && ReadCaseTupleCall(branch.Body, null, (field.Name, inner.Items.ToList().IndexOf(field))) is { } result)
                {
                    return new RegisterCase(
                        IsTaggedTuple,
                        nested.Tag,
                        result,
                        otherwise,
                        TupleArity: outer.Items.Count,
                        NestedField: (nested.Index, inner.Items.Count)
                    );
                }

                byte opcode;
                Term? key = null;
                string? selector = null;
                if (branch is { Guard: null, Patterns: [Pattern.Literal { Value: Atom or Integer } literal] })
                {
                    opcode = ExactEqualTest;
                    key = literal.Value;
                }
                else if (branch is
                {
                    Patterns: [Pattern.Variable binding], Guard: Expr.Call
                    { DynamicRemote: false, Arguments: [Expr.Variable tested] } guard
                }
                    && binding.Name != VariableScopeNames.Wildcard && binding.Name == tested.Name
                    && !saved.ContainsKey(binding.Name) && owner.ResolvesErlangBif(guard)
                    && TypeGuardOpcode(guard) is byte test && test != 0)
                {
                    opcode = test;
                    selector = binding.Name;
                }
                else
                {
                    return null;
                }

                if (reuseMatchedLiteral && key is not null && branch.Body is Expr.Literal returned
                    && key.Equals(returned.Value))
                {
                    return new RegisterCase(
                        opcode,
                        key,
                        new RegisterCaseResult(null, null),
                        otherwise
                    );
                }

                return ReadResult(branch.Body, selector) is { } match
                    ? new RegisterCase(
                        opcode,
                        key,
                        key is null ? match : ReuseMatchedTailArgument(match, key),
                        otherwise
                    ) : null;
            }

            RegisterCaseResult? ReadResult(Expr expression, string? bound, bool projectField = false)
            {
                expression = SkipDiscardedRegisterCaseLiterals(expression);

                if (bound == VariableScopeNames.Wildcard)
                {
                    bound = null;
                }

                if (expression is Expr.Variable variable)
                {
                    if (variable.Name == bound)
                    {
                        return new RegisterCaseResult(null, null);
                    }

                    return saved.TryGetValue(variable.Name, out int slot) ? new RegisterCaseResult(slot, null) : null;
                }

                if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    return new RegisterCaseResult(null, constant);
                }

                if (expression is Expr.RecordConstruction { Wildcard: null } record)
                {
                    expression = RecordExpressions.Create(record);
                }

                if (expression is Expr.Tuple tuple && ReadCaseTuple(tuple, bound, saved) is { } tuplePlan)
                {
                    return new RegisterCaseResult(null, null, Tuple: tuplePlan);
                }

                if (allowUnmatchedLiterals && ReadCaseTupleCall(expression, bound) is { } computed)
                {
                    return computed;
                }

                if (allowUnmatchedLiterals && ReadRegisterCaseCallSequence(
                    expression,
                    bound,
                    saved,
                    extraSlots: callSequenceSlots
                ) is { } sequence)
                {
                    return new RegisterCaseResult(null, null, Sequence: sequence);
                }

                if (allowUnmatchedLiterals && expression is Expr.Case { Value: Expr.Call read } nested
                    && (ReadEntryCall(read, bound is null ? [] : [bound], SavedNames())
                        ?? ReadStraightConstructedCall(read, bound, saved)) is { } selector)
                {
                    if (selector.RegisterConstructions is null && nested.Clauses[^1] is
                        {
                            Guard: null,
                            Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } fallback],
                            Body: Expr.Variable returned
                        } && fallback.Name == returned.Name && fallback.Name != bound && !saved.ContainsKey(fallback.Name)
                        && nested.Clauses.Take(nested.Clauses.Count - 1).All(branch => branch.Guard is null
                            && branch.Patterns is [var pattern] && ReturnsMatchedValue(pattern, branch.Body)))
                    {
                        return new RegisterCaseResult(null, null, Tail: selector);
                    }

                    var inputs = saved.Keys.Select(name => new Pattern.Variable(name)).ToList();
                    if (bound is not null)
                    {
                        inputs.Add(new Pattern.Variable(bound));
                    }

                    var body = nested with { Value = new Expr.Literal(Nil.Value) };
                    if (ReadUsedEntryParameters(new Clause(inputs, null, body)) is not { } used)
                    {
                        return null;
                    }

                    bool saveField = bound is not null && used.Remove(bound);
                    var live = used.ToDictionary(name => name, name => saved[name], StringComparer.Ordinal);
                    int[] expired = saved.Values.Except(live.Values).Order().ToArray();
                    (int Slot, bool Reuse)? spill = null;
                    int? projectedSlot = null;
                    if (saveField)
                    {
                        if (reservedNestedSlot is int reserved && projectField)
                        {
                            var projectedInputs = new Dictionary<string, int>(saved, StringComparer.Ordinal) { [bound!] = reserved };
                            var names = SavedNames(reserved);
                            names[reserved] = bound!;
                            if ((ReadEntryCall(read, [], names) ?? ReadStraightConstructedCall(read, null, projectedInputs))
                                is not { } fromSlot)
                            {
                                return null;
                            }

                            selector = fromSlot;
                            live.Add(bound!, reserved);
                            projectedSlot = reserved;
                        }
                        else
                        {
                            int? freeSlot = reservedNestedSlot;
                            if (freeSlot is null && selector.RegisterConstructions is null)
                            {
                                freeSlot = expired.Where(slot => selector.SavedInputs?.Any(load => load.Source == slot) != true)
                                    .Min(slot => (int?)slot);
                            }

                            int? reusedSlot = freeSlot ?? FindReusableCallSlot(
                                ref selector,
                                bound!,
                                saved,
                                expired,
                                allowSwapWithPreviousArgument: true
                            );
                            if (reusedSlot is not int spillSlot)
                            {
                                return null;
                            }

                            live.Add(bound!, spillSlot);
                            spill = (spillSlot, freeSlot is null);
                            expired = expired.Where(dead => dead != spillSlot).ToArray();
                        }
                    }

                    var plan = ReadRegisterCase(
                        nested,
                        live,
                        IsBooleanRegisterCaseSelector(selector),
                        allowUnmatchedLiterals: true,
                        selectorCall: selector
                    );

                    if (plan is null)
                    {
                        return null;
                    }

                    return new RegisterCaseResult(null, null, NestedCase: new NestedRegisterCase(
                        selector,
                        plan,
                        expired,
                        spill,
                        projectedSlot
                    ));
                }

                if (expression is Expr.Call tail)
                {
                    string[] names = SavedNames();

                    if (ReadEntryCall(
                        tail,
                        bound is null ? [] : [bound],
                        names,
                        allowControlTransfer: allowUnmatchedLiterals
                    ) is { } prepared)
                    {
                        return new RegisterCaseResult(null, null, prepared);
                    }

                    if (bound is null)
                    {
                        return ReadConsTail(tail, names);
                    }
                }

                return null;
            }

            string[] SavedNames(int reserved = -1)
            {
                var names = new string[Math.Max(reserved, saved.Values.DefaultIfEmpty(-1).Max()) + 1];
                foreach (var (name, index) in saved)
                {
                    names[index] = name;
                }

                return names;
            }

            RegisterCaseResult? ReadCaseTupleCall(
                Expr expression,
                string? bound,
                (string Name, int Field)? deferred = null
            )
            {
                Expr.Tuple tuple;
                Expr.Call call;
                string result;
                if (expression is Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                            Value: Expr.Call producer
                        },
                            Expr.Tuple returned
                        ]
                    })
                {
                    if (saved.ContainsKey(binding.Name) || binding.Name == bound || binding.Name == deferred?.Name)
                    {
                        return null;
                    }

                    tuple = returned;
                    call = producer;
                    result = binding.Name;
                }
                else if (expression is Expr.Tuple inline && inline.Items.OfType<Expr.Call>().ToArray() is [var embedded])
                {
                    call = embedded;
                    result = "\0case-call-result";
                    tuple = inline with
                    {
                        Items = inline.Items.Select(item => ReferenceEquals(item, embedded) ? new Expr.Variable(result) : item)
                            .ToArray()
                    };
                }
                else
                {
                    return null;
                }

                if (ReadCaseTuple(
                    tuple,
                    result,
                    saved,
                    deferredName: deferred?.Name
                ) is not { UsesSelector: true } construction
                    || ReadEntryCall(call, bound is null ? [] : [bound], SavedNames()) is not { } prepared)
                {
                    return null;
                }

                return new RegisterCaseResult(
                    null,
                    null,
                    Tuple: construction,
                    TupleCall: prepared,
                    DeferredField: deferred is { } field ? (0, field.Field) : null
                );
            }

            RegisterCaseResult? ReadConsTail(Expr.Call tail, string[] names)
            {
                var arguments = tail.Arguments.ToArray();
                int destination = Array.FindIndex(arguments, argument => argument is Expr.List { Items.Count: 1 });
                if (destination < 0 || destination >= FirstReservedXRegister
                    || arguments[destination] is not Expr.List { Items: [var member] } list
                    || ReadOperand(member) is not { } head
                    || ReadOperand(list.Tail ?? new Expr.Literal(Nil.Value)) is not { } rest)
                {
                    return null;
                }

                const string constructed = "\0case-cons";
                var registers = Enumerable.Repeat(VariableScopeNames.Wildcard, destination + 1).ToArray();
                registers[destination] = constructed;
                arguments[destination] = new Expr.Variable(constructed);

                return ReadEntryCall(tail with { Arguments = arguments }, registers, names) is { } call
                    ? new RegisterCaseResult(
                        null,
                        null,
                        call with { Call = tail },
                        Cons: new(destination, head, rest)
                    )
                    : null;
            }

            CaseTupleOperand? ReadOperand(Expr expression) => expression switch
            {
                Expr.Variable variable when saved.TryGetValue(variable.Name, out int slot) => new(YRegisterTag, slot, null),
                _ when AttributeLiteral.TryNormalizeConstant(expression, out Term constant) => new(0, 0, constant),
                _ => null
            };
        }

        private bool HasExhaustiveLiteralResults(Expr.Call call, IEnumerable<Term> keys)
        {
            var allowed = keys.ToHashSet();
            var results = new HashSet<Term>();

            return VisitLiteralResults(call, Collect) && results.SetEquals(allowed);

            bool Collect(Term literal)
            {
                results.Add(literal);

                return allowed.Contains(literal);
            }
        }

        private bool VisitLiteralResults(Expr.Call call, Func<Term, bool> accept, bool includeMaybe = false)
        {
            var visited = new HashSet<(string Name, int Arity)>();

            return ReadCall(call);

            bool ReadCall(Expr.Call target)
            {
                var signature = (target.Function, target.Arguments.Count);
                if (target is { Module: null, DynamicRemote: false }
                    && localFunctions.TryGetValue(signature, out var definition)
                    && !owner.IsDeclaredNative(signature))
                {
                    // A recursive edge adds no new return value beyond the terminal branches.
                    return !visited.Add(signature) || definition.Clauses.All(branch => ReadResult(branch.Body));
                }

                return owner.ResolvesErlangBif(target) && IsControlTransfer(signature.Function, signature.Count);
            }

            bool ReadResult(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Call target:
                        return ReadCall(target);
                    case Expr.Sequence sequence:
                        return ReadResult(sequence.Items[^1]);
                    case Expr.Block block:
                        return ReadResult(block.Body);
                    case Expr.Case decision:
                        return decision.Clauses.All(branch => ReadResult(branch.Body));
                    case Expr.If conditional:
                        return conditional.Clauses.All(branch => ReadResult(branch.Body));
                    case Expr.Maybe
                    {
                        Items: [.., Expr.MaybeMatch { Pattern: Erlang.Pattern.Literal success }],
                        Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: var retry }]
                    } when includeMaybe && IsWildcard(fallback):
                        // All failed matches enter the same continuation.
                        // The last successful match returns its literal.
                        return accept(success.Value) && ReadResult(retry);
                    default:
                        return AttributeLiteral.TryNormalizeConstant(expression, out Term literal) && accept(literal);
                }
            }
        }

        private static RegisterCaseResult ReuseMatchedTailArgument(RegisterCaseResult result, Term key)
        {
            if (result is { Tail: { } tail, Cons: null }
                && tail.Constants.FindIndex(operand => operand.Destination == 0 && operand.Value.Equals(key)) is int move
                && move >= 0)
            {
                var constants = new List<(int Destination, Term Value)>(tail.Constants);
                constants.RemoveAt(move);

                return result with { Tail = tail with { Constants = constants } };
            }

            return result;
        }

        private static bool ReturnsMatchedValue(Pattern pattern, Expr result)
        {
            return (pattern, result) switch
            {
                (Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding, Expr.Variable returned) =>
                    binding.Name == returned.Name,
                (Pattern.Literal { Value: Atom or Integer or Nil } literal, Expr.Literal returned) =>
                    literal.Value.Equals(returned.Value),
                (Pattern.Tuple matched, Expr.Tuple rebuilt) => matched.Items.Count == rebuilt.Items.Count
                    && matched.Items.Zip(rebuilt.Items).All(pair => ReturnsMatchedValue(pair.First, pair.Second)),
                _ => false
            };
        }

        private bool IsBooleanRegisterCaseSelector(EntryCall selector) =>
            (selector.Module, selector.Call.Function, selector.Call.Arguments.Count)
                is ("lists", "keymember", 3) or ("lists", "member", 2) or ("maps", "is_key", 2)
            || !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && owner.HasBooleanCallResult(selector.Call, isLocal: selector.Module is null)
            || selector.Module is null && IsExhaustiveLocalBooleanSelector(selector.Call);

        private static bool HasKnownKeyFindTag(EntryCall? selector, Atom tag) =>
            selector is
            {
                Module: LookupListModule,
                Call:
                {
                    DynamicRemote: false,
                    Function: KeyFindFunction,
                    Arguments: [Expr.Literal { Value: Atom key }, Expr.Literal { Value: Integer position }, _]
                }
            }
            && position.Value.IsOne && key.Equals(tag);

        private int RegisterCaseSelectorType(EntryCall call, byte opcode)
        {
            return (opcode, call.Module, call.Call.Function, call.Call.Arguments.Count) switch
            {
                (IsNil, var module, var function, var arity) when IsProperListProducer(module, function, arity)
                    => ProperListTypeBits,
                (IsTuple, _, _, _) when ReturnsLookupResult(call.Module, call.Call.Function, call.Call.Arguments.Count)
                    => AtomTypeBits | TupleTypeBits,
                (IsTuple, null, _, _) when ReadCallResultUnion(call.Call) == (AtomTypeBits | TupleTypeBits)
                    => AtomTypeBits | TupleTypeBits,
                (SelectValue, null, _, _) when (InferPairFacts(call.Call) & PairFacts.Integer) != 0 => IntegerTypeBits,
                (ExactEqualTest, null, _, _) => ReadCallResultUnion(call.Call),
                _ => 0
            };
        }

        private void EmitRegisterCase(
            RegisterCase plan,
            int frame,
            BeamSourceLocation previous,
            int selectorType = 0,
            int? preparedFailure = null,
            (RegisterCaseResult Result, int Label)? sharedReturn = null,
            bool exactTupleTest = false
        )
        {
            // A prepared result has the same redundant boolean edges as
            // an ordinary case, provided no other branch owns either exit.
            if (preparedFailure is null && sharedReturn is null && !exactTupleTest
                && selectorType == 0 && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && plan.Opcode == ExactEqualTest && plan.Key is { } key
                && plan == new RegisterCase(
                    ExactEqualTest,
                    key,
                    new RegisterCaseResult(null, Term.A(ErlangBooleanAtoms.True)),
                    new RegisterCaseResult(null, Term.A(ErlangBooleanAtoms.False))
                ))
            {
                EmitExactPredicate(key);
                owner.EmitFrameReturn(frame);

                return;
            }

            // The two-key select became a single equality test. Only the edge
            // directly testing its literal can reuse the selector as the result.
            if (plan.ExhaustedChoice is { } source && plan.Key is Atom)
            {
                selectorType = 0;
                if (parentFunction is { } caller && entries.TryGetValue((caller.Name, caller.Arity), out int entry))
                {
                    owner.exhaustedAtomSelections.Add((entry, source.Function, source.Arguments.Count));
                }
            }

            int selectorLineCount = owner.lineInstructions;
            bool inheritedFallback = sharedReturn is { } outer && outer.Result == plan.Fallback;
            int? fallbackLabel = inheritedFallback ? sharedReturn!.Value.Label : null;
            if (fallbackLabel is null && preparedFailure is null
                && plan.Fallback == new RegisterCaseResult(plan.Fallback.Slot, plan.Fallback.Constant)
                && ((plan.Tests ?? [plan]).Any(test => test.Match?.NestedCase?.Plan.Fallback == plan.Fallback)
                    || plan.Dispatch?.Any(arm => arm.Result.NestedCase?.Plan.Fallback == plan.Fallback) == true))
            {
                fallbackLabel = Label();
            }

            if (plan.Dispatch is { } dispatch)
            {
                var labels = new int[dispatch.Count];
                var representatives = new Dictionary<RegisterCaseResult, int>();
                for (int index = labels.Length - 1; index >= 0; index--)
                {
                    RegisterCaseResult result = dispatch[index].Result;
                    if (plan.Fallback.FailureLocation is not null && representatives.TryGetValue(result, out int shared))
                    {
                        labels[index] = labels[shared];
                        continue;
                    }

                    labels[index] = Label();
                    representatives.TryAdd(result, index);
                }

                int fallback = fallbackLabel ?? Label();
                owner.EmitMembershipSelect(
                    0,
                    fallback,
                    dispatch.Select((branch, index) => (branch.Key, labels[index])),
                    selectorType
                );
                for (int index = labels.Length - 1; index >= 0; index--)
                {
                    RegisterCaseResult result = dispatch[index].Result;
                    if (plan.Fallback.FailureLocation is null || representatives[result] == index)
                    {
                        Mark(labels[index]);
                        EmitResult(result);
                    }
                }

                if (!inheritedFallback)
                {
                    Mark(fallback);
                    EmitResult(plan.Fallback);
                }

                return;
            }

            if (preparedFailure is null && !inheritedFallback && plan.Fallback.FailureLocation is not null
                && plan.Tests is { Count: > 1 } tupleTests
                && tupleTests.All(test => test is
                {
                    Opcode: IsTaggedTuple,
                    Key: Atom,
                    KnownTupleTag: false,
                    FieldRegister: 0,
                    NestedField: null,
                    FieldSlot: null
                } && test.Match == new RegisterCaseResult(null, null) && test.TupleArity == plan.TupleArity)
                && tupleTests.Select(test => test.Key).Distinct().Count() == tupleTests.Count)
            {
                RegisterCase[] ordered = tupleTests.ToArray();
                Array.Sort(ordered, (left, right) => TermOrder.Compare(right.Key!, left.Key!, exact: true));
                int[] labels = ordered.Select(_ => Label()).ToArray();
                int failure = Label();
                owner.EmitTupleCheck(0, plan.TupleArity, failure);
                EmitRegisterCaseTagSelection(
                    ordered.Select((test, index) => ((Atom)test.Key!, labels[index])).Reverse().ToArray(),
                    failure
                );
                for (int index = 0; index < ordered.Length; index++)
                {
                    Mark(labels[index]);
                    if (ordered[index].Field >= 0)
                    {
                        owner.EmitTuplePart(0, ordered[index].Field, 0);
                    }

                    EmitResult(ordered[index].Match!);
                }

                Mark(failure);
                EmitResult(plan.Fallback);

                return;
            }

            var mixedTests = plan.Tests;
            if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && mixedTests is [
                { Opcode: ExactEqualTest, Key: Atom } atomArm,
                { Opcode: IsTaggedTuple, Field: -1, KnownTupleTag: false } tupleArm
                ]
                && tupleArm.Match == new RegisterCaseResult(null, null))
            {
                // The atom and tuple domains are disjoint. The checked tuple stays in X0.
                mixedTests = [tupleArm, atomArm];
            }

            if (preparedFailure is null && plan.Fallback.FailureLocation is not null
                && mixedTests is [
                { Opcode: IsTaggedTuple } tupleTest,
                { Opcode: ExactEqualTest } literalTest
                ])
            {
                int literalBranch = Label();
                int failure = Label();
                owner.Op(IsTuple, LabelTag, literalBranch);
                owner.Operand(XRegisterTag, 0);
                EmitTest(tupleTest, failure, knownTuple: true);
                Mark(literalBranch);
                EmitTest(literalTest, failure);
                Mark(failure);
            }
            else
            {
                var tests = plan.Tests ?? [plan];
                for (int index = 0; index < tests.Count; index++)
                {
                    int? common = index == tests.Count - 1 ? fallbackLabel : null;
                    int next = common ?? preparedFailure ?? Label();
                    EmitTest(tests[index], next);
                    if (common is null)
                    {
                        Mark(next);
                    }
                }
            }

            if (inheritedFallback)
            {
                return;
            }

            if (fallbackLabel is int label)
            {
                Mark(label);
            }

            EmitResult(plan.Fallback);

            void EmitTest(RegisterCase test, int next, bool knownTuple = false)
            {
                if (exactTupleTest)
                {
                    owner.Op(IsTuple, LabelTag, next);
                    owner.EmitTypedRegister(0, selectorType);
                }
                else if (test.KnownTupleTag && test.Opcode == IsTaggedTuple)
                {
                    if (!knownTuple)
                    {
                        if (test.Key is Atom tag)
                        {
                            owner.RecordConstrainedKeyFindTupleTest(next, test.TupleArity, tag);
                        }

                        owner.Op(IsTuple, LabelTag, next);
                        owner.Operand(XRegisterTag, 0);
                    }

                    owner.Op(TestArity, LabelTag, next);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, test.TupleArity);
                }
                else
                {
                    owner.Op(test.Opcode, LabelTag, next);
                    if (knownTuple)
                    {
                        owner.EmitTypedRegister(0, TupleTypeBits);
                    }
                    else if (selectorType == 0 || plan.Tests is not null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.EmitTypedRegister(0, selectorType);
                    }

                    if (test.TupleArity != 0)
                    {
                        owner.Operand(BeamWire.UnsignedTag, test.TupleArity);
                    }

                    if (test.Key is Term key)
                    {
                        owner.LiteralOperand(key);
                    }
                }

                if (test.NestedField is { } nested)
                {
                    owner.Op(GetTupleElement, XRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, nested.Field);
                    owner.Operand(YRegisterTag, 0);
                    EmitTupleShapeTest(
                        YRegisterTag,
                        0,
                        nested.Arity,
                        next
                    );
                }

                if ((preparedFailure is not null || test.Opcode == IsTuple) && test.Field >= 0
                    && test.Match is { Tuple: { } constructed, TupleCall: null })
                {
                    EmitCaseTuple(constructed, (test.Field, test.FieldRegister));
                    owner.EmitFrameReturn(frame);
                }
                else
                {
                    bool heapChecked = false;
                    if (test.Field >= 0)
                    {
                        if (test.FieldSlot is int fieldSlot)
                        {
                            if (test.Match?.NestedCase?.Selector.RegisterConstructions is { } construction)
                            {
                                int words = construction.Constructions.Sum(item => item.HeapWords);
                                if (words > 0)
                                {
                                    owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                                    owner.Operand(BeamWire.UnsignedTag, Math.Max(1, construction.Live));
                                    heapChecked = true;
                                }
                            }

                            owner.Op(GetTupleElement, XRegisterTag, 0);
                            owner.Operand(BeamWire.UnsignedTag, test.Field);
                            owner.Operand(YRegisterTag, fieldSlot);
                        }
                        else
                        {
                            owner.EmitTuplePart(0, test.Field, test.FieldRegister);
                        }
                    }

                    EmitResult(test.Match!, heapChecked);
                }
            }

            void EmitResult(RegisterCaseResult result, bool heapChecked = false)
            {
                if (result.NestedCase is { } nested)
                {
                    var selector = nested.Selector;
                    if (nested.Spill is { } spill)
                    {
                        EmitSavedCallArguments(
                            new SavedCallStep(
                                selector,
                                spill.Slot,
                                spill.Reuse,
                                []
                            ),
                            Enumerable.Range(0, frame).ToArray()
                        );
                    }
                    else if (selector.RegisterConstructions is { } construction)
                    {
                        EmitCallArgumentConstructions(construction, -1, heapChecked: heapChecked);
                    }
                    else
                    {
                        owner.EmitOrderedTailMoves(selector.Moves, selector.Constants, selector.SavedInputs);
                    }

                    if (nested.ExpiredSlots.Length != 0)
                    {
                        owner.EmitSlotKills(nested.ExpiredSlots);
                    }

                    owner.EmitCallLine(selector.Call, previous);
                    Call(selector.Module, selector.Call.Function, selector.Call.Arguments.Count);
                    EmitRegisterCase(
                        nested.Plan,
                        frame,
                        CallLocation(selector.Call, previous),
                        RegisterCaseSelectorType(selector, nested.Plan.Opcode == IsTaggedTuple ? IsTuple : nested.Plan.Opcode),
                        sharedReturn: fallbackLabel is int target && nested.Plan.Fallback == plan.Fallback
                            ? (plan.Fallback, target) : null
                    );

                    return;
                }

                if (result.Sequence is { } sequence)
                {
                    EmitRegisterCaseCallSequence(sequence, previous, frame);

                    return;
                }

                if (result.FailureLocation is { } failure)
                {
                    if (failure != previous || selectorLineCount != owner.lineInstructions)
                    {
                        owner.EmitLine(failure);
                    }

                    owner.Op(CaseEnd, XRegisterTag, 0);

                    return;
                }

                if (result.Tail is { } tail)
                {
                    if (result.Cons is { } cons)
                    {
                        owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
                        owner.Operand(BeamWire.UnsignedTag, 0);
                        owner.instructions.WriteByte(PutList);
                        EmitCaseOperand(cons.Head);
                        EmitCaseOperand(cons.Tail);
                        owner.Operand(XRegisterTag, cons.Destination);
                    }

                    owner.EmitOrderedTailMoves(tail.Moves, tail.Constants, tail.SavedInputs);
                    EmitPreparedFrameTail(tail, previous, frame);

                    return;
                }

                if (result.Tuple is { } tuple)
                {
                    int trimmed = 0;
                    Dictionary<int, int>? relocated = null;
                    if (result.TupleCall is { } untrimmedCall && result.KeepFrame)
                    {
                        owner.EmitOrderedTailMoves(untrimmedCall.Moves, untrimmedCall.Constants, untrimmedCall.SavedInputs);
                        owner.EmitCallLine(untrimmedCall.Call, previous);
                        Call(untrimmedCall.Module, untrimmedCall.Call.Function, untrimmedCall.Call.Arguments.Count);
                    }
                    else if (result.TupleCall is { } call)
                    {
                        var live = tuple.Steps.SelectMany(step => step.Operands)
                            .Where(operand => operand.Tag == YRegisterTag).Select(operand => operand.Register).ToHashSet();
                        if (result.DeferredField is { } field)
                        {
                            live.Add(field.Slot);
                        }

                        int hole = frame - 1;
                        while (trimmed < frame)
                        {
                            if (live.Contains(trimmed))
                            {
                                if (call.Module is not null && (result.DeferredField is null || IsPureTupleResultConversion(call)))
                                {
                                    break;
                                }

                                while (hole > trimmed && live.Contains(hole))
                                {
                                    hole--;
                                }

                                if (hole <= trimmed)
                                {
                                    break;
                                }

                                (relocated ??= []).Add(trimmed, hole);
                                live.Remove(trimmed);
                                live.Add(hole);
                                hole--;
                            }

                            trimmed++;
                        }

                        int[] expired = Enumerable.Range(trimmed, frame - trimmed)
                            .Where(slot => !live.Contains(slot)).ToArray();
                        int x0Constant = trimmed == 0 ? -1 : call.Constants.FindIndex(move => move.Destination == 0);
                        owner.EmitOrderedTailMoves(
                            call.Moves,
                            call.Constants,
                            call.SavedInputs,
                            expired,
                            deferX0Constant: x0Constant >= 0
                        );
                        if (relocated is not null)
                        {
                            foreach (var (source, destination) in relocated)
                            {
                                owner.MoveRegister(
                                    YRegisterTag,
                                    source,
                                    YRegisterTag,
                                    destination
                                );
                            }
                        }

                        if (trimmed != 0)
                        {
                            owner.Op(TrimFrame, BeamWire.UnsignedTag, trimmed);
                            owner.Operand(BeamWire.UnsignedTag, frame - trimmed);
                        }

                        if (x0Constant >= 0)
                        {
                            owner.EmitConstant(call.Constants[x0Constant].Value, 0);
                        }

                        owner.EmitCallLine(call.Call, previous);
                        Call(call.Module, call.Call.Function, call.Call.Arguments.Count);
                    }

                    EmitCaseTuple(
                        tuple,
                        trimmed: trimmed,
                        relocated: relocated,
                        deferred: result.DeferredField
                    );
                    owner.EmitFrameReturn(frame - trimmed);

                    return;
                }

                if (result.Slot is int slot)
                {
                    Load(slot);
                }
                else if (result.Constant is Term literal)
                {
                    owner.EmitConstant(literal, 0);
                }
                else if (result.Register is int register)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        register,
                        XRegisterTag,
                        0
                    );
                }

                owner.EmitFrameReturn(frame);
            }
        }

        private static bool IsPureTupleResultConversion(EntryCall call) =>
            call.Module == ErlangModuleNames.Module
            && (call.Call.Function, call.Call.Arguments.Count) is
                (AutoImportNames.AtomToList or AutoImportNames.ListToAtom or AutoImportNames.TupleToList
                    or AutoImportNames.ListToTuple or AutoImportNames.IntegerToList or AutoImportNames.ListToBinary, 1)
                or (AutoImportNames.ListToInteger, 1 or 2)
                or (AutoImportNames.BinaryToList, 1 or 3);

        private void EmitCaseTuple(
            CaseTuplePlan tuple,
            (int Field, int Register)? extraction = null,
            int trimmed = 0,
            IReadOnlyDictionary<int, int>? relocated = null,
            (int Slot, int Field)? deferred = null,
            int extractionSource = 0
        )
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.HeapWords);
            owner.Operand(BeamWire.UnsignedTag, tuple.EntryLive ?? (tuple.UsesSelector ? tuple.SelectorRegister + 1 : extraction is not null ? 1 : 0));
            if (extraction is { } field)
            {
                owner.EmitTuplePart(extractionSource, field.Field, field.Register);
            }

            if (deferred is { } saved)
            {
                owner.Op(GetTupleElement, YRegisterTag, SlotAfterTrim(saved.Slot));
                owner.Operand(BeamWire.UnsignedTag, saved.Field);
                owner.Operand(XRegisterTag, 1);
            }

            foreach (var (destination, operands) in tuple.Steps)
            {
                owner.EmitTupleHeader(XRegisterTag, operands.Length, destination);
                foreach (var operand in operands)
                {
                    EmitCaseOperand(operand.Tag == YRegisterTag
                        ? operand with { Register = SlotAfterTrim(operand.Register) }
                        : operand);
                }
            }

            int SlotAfterTrim(int slot) => (relocated?.GetValueOrDefault(slot, slot) ?? slot) - trimmed;
        }

        private void EmitCaseOperand(CaseTupleOperand operand)
        {
            if (operand.Literal is Term constant)
            {
                owner.LiteralOperand(constant);
            }
            else
            {
                owner.Operand(operand.Tag, operand.Register);
            }
        }

        private readonly record struct CaseTupleOperand(
            int Tag,
            int Register,
            Term? Literal,
            bool OriginalSelector = false
        );

        private sealed record CaseTuplePlan(
            int HeapWords,
            bool UsesSelector,
            List<(int Destination, CaseTupleOperand[] Operands)> Steps,
            int SelectorRegister = 0,
            int? EntryLive = null
        );

        private static CaseTuplePlan? ReadCaseTuple(
            Expr.Tuple tuple,
            string? selector,
            Dictionary<string, int> saved,
            int selectorRegister = 0,
            string? deferredName = null,
            bool reuseX0ForSelector = false
        )
        {
            int remaining = selector is null ? 0 : CountSelectorUses(tuple);
            bool usesSelector = remaining != 0;
            int nextRegister = Math.Max(usesSelector ? selectorRegister + 1 : 1, deferredName is null ? 1 : 2);
            int words = 0;
            var steps = new List<(int Destination, CaseTupleOperand[] Operands)>();

            return ReadTuple(tuple, root: true) is not null ? new CaseTuplePlan(
                words,
                usesSelector,
                steps,
                selectorRegister
            ) : null;

            int CountSelectorUses(Expr expression) => expression switch
            {
                Expr.Variable variable when variable.Name == selector => 1,
                Expr.Tuple nested => nested.Items.Sum(CountSelectorUses),
                _ => 0
            };

            CaseTupleOperand? ReadTuple(Expr.Tuple value, bool root)
            {
                var operands = new CaseTupleOperand[value.Items.Count];
                for (int index = 0; index < operands.Length; index++)
                {
                    Expr item = value.Items[index];
                    if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                    {
                        operands[index] = new CaseTupleOperand(0, 0, constant);
                    }
                    else if (item is Expr.Variable variable && variable.Name == selector)
                    {
                        operands[index] = new CaseTupleOperand(
                            XRegisterTag,
                            selectorRegister,
                            null,
                            OriginalSelector: true
                        );
                    }
                    else if (item is Expr.Variable field && field.Name == deferredName)
                    {
                        operands[index] = new CaseTupleOperand(XRegisterTag, 1, null);
                    }
                    else if (item is Expr.Variable savedInput && saved.TryGetValue(savedInput.Name, out int slot))
                    {
                        operands[index] = new CaseTupleOperand(YRegisterTag, slot, null);
                    }
                    else if (item is Expr.Tuple nested && ReadTuple(nested, root: false) is { } operand)
                    {
                        operands[index] = operand;
                    }
                    else
                    {
                        return null;
                    }
                }

                remaining -= operands.Count(operand => operand.OriginalSelector);
                bool consumesX0 = operands.Any(operand => operand.Tag == XRegisterTag && operand.Register == 0);
                bool consumesSelector = reuseX0ForSelector && operands.Any(operand => operand.OriginalSelector);
                int destination = root || (consumesX0 || consumesSelector) && remaining == 0 ? 0 : nextRegister++;
                if (destination >= FirstReservedXRegister)
                {
                    return null;
                }

                words += operands.Length + 1;
                steps.Add((destination, operands));

                return new CaseTupleOperand(XRegisterTag, destination, null);
            }
        }

        private void EmitCatch(Expr.Catch caught)
        {
            if (AttributeLiteral.TryNormalizeConstant(caught.Operand, out Term constant))
            {
                owner.EmitConstant(constant, 0);

                return;
            }

            int initialSlot = nextSlot;
            var scope = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            int token = Slot();
            int handler = Label();
            EnterCatch(token, handler);
            Expression(caught.Operand);
            EndCatch(token, handler);
            variables = scope;
            nextSlot = initialSlot;
        }

        private void EnterCatch(int token, int handler)
        {
            owner.Op(CatchEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
        }

        private void EndCatch(int token, int handler)
        {
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, token);
        }
    }
}
