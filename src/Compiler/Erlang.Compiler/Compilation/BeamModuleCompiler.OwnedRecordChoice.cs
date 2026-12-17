using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private IReadOnlySet<Atom>? ReadClosedProjectionKeys(FunctionDefinition function, int column)
        {
            var signature = (function.Name, function.Arity);
            var source = owner.layoutProbeSource ?? owner;

            return ReadFiniteAtomArguments(function, column, admitGuardFacts: true)
                ?? (source.HasGuardedAtomInput(signature, column)
                    ? source.guardedFieldFacts?.ReadOnlyAtoms(signature, column)
                    : null);
        }

        // A guard may narrow the second column independently of the
        // discriminator. Only a closed pair permits the second arm to
        // accept the complement of the first without another test.
        private bool TryEmitClosedProjectionChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }, Pattern.Literal { Value: Atom simple }, var ignored], Body: var immediate },
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom same }, Pattern.Literal { Value: Atom complex }, var shape],
                    Body: Expr.Call { Arguments: [var prefix, Expr.List { Tail: null, Items: [Expr.Variable field, Expr.Call first, Expr.Call second] }] } consume
                },
                {
                    Guard: null, Patterns: [var left, var right, Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.Call { Arguments: [var before, Expr.Call prepare, var after] } transform },
                        Expr.Call { Arguments: [var fallback, Expr.List { Tail: null, Items: [Expr.Variable output] }] } alternative
                    ]
                    }
                }
                ]
                || !tag.Equals(same) || simple.Equals(complex)
                || !(IsEffectWildcard(ignored) || ignored is Pattern.Variable)
                || !IsEffectWildcard(left) || !IsEffectWildcard(right) || !DistinctBindings(input, bound)
                || !MatchesVariables(prepare.Arguments, input) || output.Name != bound.Name
                || ReadEventRecord(shape) is not { Alias: { } record, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(field.Name, out int position)
                || !MatchesVariables(first.Arguments, record) || !MatchesVariables(second.Arguments, record)
                || !TryFoldSourceConstant(immediate, out var literal) || !TryFoldSourceConstant(prefix, out var intro)
                || !TryFoldSourceConstant(before, out var start) || !TryFoldSourceConstant(after, out var stop)
                || !TryFoldSourceConstant(fallback, out var other)
                || !TryResolveOrdinaryCallTarget(first, out var one) || !TryResolveOrdinaryCallTarget(second, out var two)
                || !TryResolveOrdinaryCallTarget(consume, out var target) || !TryResolveOrdinaryCallTarget(prepare, out var initial)
                || !TryResolveOrdinaryCallTarget(transform, out var next) || !TryResolveOrdinaryCallTarget(alternative, out var final)
                || !HasCheckedRecordEdge(
                    function,
                    2,
                    row.Tag.Name,
                    row.Count
                )
                || ReadClosedProjectionKeys(function, 1) is not { } keys
                || !keys.SetEquals([simple, complex]))
            {
                return false;
            }

            int low = Label();
            int remaining = Label();
            EmitColumnComparison(0, tag, remaining);
            bool simpleFirst = AtomDispatchOrder.Compare(simple, complex) > 0;
            EmitColumnComparison(1, simpleFirst ? simple : complex, low);
            EmitChoice(simpleFirst);
            Mark(low);
            EmitChoice(!simpleFirst);
            Mark(remaining);
            EmitFrameAllocation(function.Arity, 0);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(prepare with { Module = initial }, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(stop, 2);
            owner.EmitConstant(start, 0);
            at = EmitBranchCall(transform with { Module = next }, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(other, 0);
            EmitPreparedFrameTail(new EntryCall(
                alternative,
                final,
                [],
                []
            ), at, 0);

            return true;

            void EmitChoice(bool direct)
            {
                if (direct)
                {
                    owner.EmitLiteralReturn(literal);

                    return;
                }

                // The argument itself is already live through both calls.
                // Its proven field is safe to read after the reservation.
                EmitFrameAllocation(function.Arity, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(2, 1);
                owner.MoveToX0(XRegisterTag, 2);
                var previous = EmitBranchCall(first with { Module = one }, location);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(1, 0);
                previous = EmitBranchCall(second with { Module = two }, previous);
                EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
                EmitSavedRecordField(1, position, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
                owner.EmitConstant(intro, 0);
                EmitPreparedFrameTail(new EntryCall(
                    consume,
                    target,
                    [],
                    []
                ), previous, 2);
            }
        }

        private bool TryEmitDominatingRecordReads(FunctionDefinition function)
        {
            if (TryEmitClosedProjectionChoice(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            return TryEmitGatedRecordLookups(clause)
                || TryEmitProjectedRecordCalls(function, clause)
                || TryEmitCaughtRecordPair(clause)
                || TryEmitJoinedRecordLists(function, clause);
        }

        private bool HasDominatingRecordRead(FunctionDefinition function, int argument, Expr.RecordAccess field)
        {
            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (call.Arguments[argument] is not Expr.Variable record)
                {
                    return false;
                }

                // Each ordinary operand has finished before entering the function. In a case, the
                // selector must have succeeded before any branch runs. Do not propagate across binders.
                return call.Arguments.OfType<Expr.RecordAccess>().Any(Checked)
                    || caller.Clauses.Any(clause => clause.Body is Expr.Case choice
                        && (choice.Value is Expr.RecordAccess selector && Checked(selector)
                            || choice.Value is Expr.Call { DynamicRemote: false } probe
                                && probe.Arguments.OfType<Expr.RecordAccess>().Any(Checked))
                        && choice.Clauses.Any(branch => HasUnshadowedInvocation(branch, call)));

                bool Checked(Expr.RecordAccess access) =>
                    access.Value is Expr.Variable input && input.Name == record.Name
                    && access.Name == field.Name && access.Arity == field.Arity;
            }
            );
        }

        private bool TryEmitProjectedRecordCalls(FunctionDefinition function, Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable root] || IsWildcard(root)
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call producer } match, Expr.Call tail
                ]
                } sequence || !DistinctBindings(root, result)
                || producer.Arguments is not [Expr.RecordAccess first, ..]
                || first.Value is not Expr.Variable input || input.Name != root.Name
                || !producer.Arguments.All(arg => arg is Expr.RecordAccess)
                || !tail.Arguments.Any(arg => arg is Expr.RecordAccess)
                || !tail.Arguments.OfType<Expr.Variable>().Any(arg => arg.Name == root.Name)
                || !tail.Arguments.OfType<Expr.Variable>().Any(arg => arg.Name == result.Name))
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var aliases = new Dictionary<int, string>();
            foreach (var access in producer.Arguments.Concat(tail.Arguments).OfType<Expr.RecordAccess>())
            {
                if (!SameRecord(access, first) || aliases.ContainsKey(access.Index))
                {
                    return false;
                }
                string name = FormattableString.Invariant($"$projection{access.Index}");
                if (name == root.Name || name == result.Name)
                {
                    return false;
                }
                fields.Add(name, access.Index);
                aliases.Add(access.Index, name);
            }

            if (!HasDominatingRecordRead(function, 0, first))
            {
                return false;
            }

            // Once shape is proven on all incoming edges a checked access is an ordinary tuple projection.
            var layout = new TupleRangeInput(
                0,
                [root.Name],
                Term.A(first.Name),
                first.Arity,
                fields
            );
            var body = sequence with { Items = [match with { Value = Replace(producer) }, Replace(tail)] };
            if (ReadTupleRangeCalls(clause with { Body = body }, layout, null) is not { } emit)
            {
                return false;
            }
            emit();

            return true;

            Expr.Call Replace(Expr.Call call) => call with
            {
                Arguments = call.Arguments.Select(arg => arg is Expr.RecordAccess access
                    ? new Expr.Variable(aliases[access.Index]) : arg).ToArray()
            };
        }

        private bool TryEmitGatedRecordLookups(Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable record] || IsWildcard(record)
                || clause.Body is not Expr.Case
                {
                    Value: Expr.RecordAccess { Value: Expr.Variable source } gate,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal key], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Literal firstKey, Expr.RecordAccess data] } first,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Tuple
                                {
                                    Items: [
                                    Expr.Literal { Value: Atom reply }, Expr.RecordAccess result
                                ]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Literal secondKey, Expr.RecordAccess again] } second,
                                    Clauses: [
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom alternate }], Body: Expr.Call tail },
                                    { Guard: null, Patterns: [Pattern.Variable present], Body: var found }
                                    ]
                                }
                            }
                            ]
                        } choice
                    },
                    { Guard: null, Patterns: [Pattern.Variable other], Body: var fallback }
                    ]
                } || record.Name != source.Name || present.Name == source.Name || other.Name == source.Name
                || !SameRecord(gate, data) || !SameField(data, result) || !SameField(data, again)
                || !HasDiscardedTupleFields(tuple, record.Name) || !IsRecordReply(found, reply, data)
                || !IsRecordReply(fallback, reply, data)
                || !TryResolveOrdinaryCallTarget(first, out var firstModule)
                || !TryResolveOrdinaryCallTarget(second, out var secondModule)
                || ReadEntryCall(tail, [], [record.Name]) is not { } continuation)
            {
                return false;
            }

            int absent = Label();
            int respond = Label();
            int bypass = Label();
            int badCase = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                Term.A(gate.Name),
                gate.Arity
            );
            owner.EmitTuplePart(0, gate.Index, 1);
            owner.Op(ExactEqualTest, LabelTag, bypass);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(key.Value);
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(0, data.Index, 1);
            owner.EmitConstant(firstKey.Value, 0);
            EmitEntryCall(new EntryCall(
                first,
                firstModule,
                [],
                []
            ));
            owner.Op(IsTuple, LabelTag, absent);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, badCase);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            Reply(true);

            Mark(absent);
            owner.EmitAtomTest(0, missing.Name, badCase);
            EmitSavedRecordField(0, data.Index, 1);
            owner.EmitConstant(secondKey.Value, 0);
            EmitEntryCall(new EntryCall(
                second,
                secondModule,
                [],
                []
            ), CallLocation(first, location));
            owner.EmitAtomTest(0, alternate.Name, respond);
            owner.EmitOrderedTailMoves(continuation.Moves, continuation.Constants, continuation.SavedInputs);
            EmitPreparedFrameTail(continuation, CallLocation(second, location), 1);

            Mark(respond);
            Reply(true);
            Mark(bypass);
            Reply(false);
            Mark(badCase);
            EmitCaseEnd(CaseSourceLocation(choice));
            EmitCheckedResultRecordFailure(invalid, new(gate.PreprocessorFile ?? location.File, gate.SourceLine));

            return true;

            void Reply(bool framed)
            {
                EmitOwnedRecordHeap(3, framed ? 0 : 1);
                owner.EmitTuplePart(
                    0,
                    data.Index,
                    0,
                    framed ? YRegisterTag : XRegisterTag
                );
                EmitFieldPair(
                    reply,
                    XRegisterTag,
                    0,
                    0
                );
                if (framed)
                {
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }

        private void EmitFieldPair(
            Term key,
            int tag,
            int source,
            int target
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2, target);
            owner.LiteralOperand(key);
            owner.Operand(tag, source);
        }

        private bool TryEmitCaughtRecordPair(Clause clause)
        {
            if (clause.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable record] },
                        Value: Expr.Call first
                    } match,
                Expr.Match
                    {
                        Pattern: Pattern.Variable transformed, Value: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable input } field] } convert },
                            Clauses: [
                            {
                                Patterns: [Pattern.Variable candidate],
                                Guard: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable tested] } guard,
                                Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Literal key, Expr.Variable value] }], Tail: null }
                            },
                            { Patterns: [Pattern.Variable fallback], Guard: null, Body: var nil }
                    ]
                        }
                    },
                Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
            ]
                } || !DistinctBindings(record, transformed, candidate) || !owner.ResolvesErlangBif(guard)
                || tested.Name != candidate.Name || value.Name != candidate.Name || !IsNilExpression(nil)
                || input.Name != record.Name || left.Name != record.Name || right.Name != transformed.Name
                || fallback.Name == record.Name || !TryResolveOrdinaryCallTarget(convert, out var module))
            {
                return false;
            }

            string[] inputs = clause.Patterns.Cast<Pattern.Variable>().Select(item => item.Name).ToArray();
            if (inputs.Contains(record.Name) || inputs.Contains(transformed.Name) || inputs.Contains(candidate.Name)
                || fallback.Name != VariableScopeNames.Wildcard && inputs.Contains(fallback.Name)
                || ReadEntryCall(first, inputs) is not { } producer)
            {
                return false;
            }

            int handler = Label();
            int empty = Label();
            int invalid = Label();
            int rejected = Label();
            EmitGeneralFrame(inputs.Length, slots: 2);
            EmitEntryCall(producer);
            owner.EmitRecordTest(
                rejected,
                XRegisterTag,
                0,
                tag,
                2
            );
            EmitRangeProjection(0, 1, 0);
            EnterCatch(1, handler);
            owner.EmitRecordTest(
                invalid,
                YRegisterTag,
                0,
                Term.A(field.Name),
                field.Arity
            );
            EmitSavedRecordField(0, field.Index, 0);
            EmitEntryCall(new EntryCall(
                convert,
                module,
                [],
                []
            ), CallLocation(first, location));
            EndCatch(1, handler);
            owner.Op(IsList, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3 + ConsHeapWords + 3, 1);
            EmitFieldPair(
                key.Value,
                XRegisterTag,
                0,
                0
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            Finish(false);
            Mark(empty);
            EmitOwnedRecordHeap(3, 0);
            Finish(true);

            // The record access belongs inside the protected region. Only the input match escapes.
            Mark(invalid);
            EmitSavedRecordFailure(field, 0);
            Mark(rejected);
            owner.EmitLine(match.SourceLine > 0 ? new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine)
                : CallLocation(first, location));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            void Finish(bool missing)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                if (missing)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
                owner.EmitFrameReturn(2);
            }
        }

        private void EmitSavedRecordFailure(Expr.RecordAccess access, int slot)
        {
            if (access.SourceLine > 0)
            {
                owner.EmitLine(new(access.PreprocessorFile ?? location.File, access.SourceLine));
            }
            owner.Op(BadRecord, YRegisterTag, slot);
        }


        private sealed record JoinedPair(Term Key, int Slot, EntryCall? Compute);

        private sealed record JoinedLists(
            Expr.RecordAccess Selector,
            Term Key,
            JoinedPair[] Matched,
            JoinedPair[] Default
        );

        private JoinedLists? ReadJoinedLists(
            Expr.Case decision,
            Pattern.Variable context,
            Pattern.Variable record,
            Pattern.Variable rest,
            Pattern.Variable retained,
            Pattern.Variable temporary,
            HashSet<string> bound
        )
        {
            if (decision is not
                {
                    Value: Expr.RecordAccess { Value: Expr.Variable root } selector,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal key], Body: Expr.List matched },
                    { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.List other }
                ]
                } || root.Name != context.Name || bound.Contains(fallback.Name)
                || Read(matched) is not { } accepted || Read(other) is not { } rejected)
            {
                return null;
            }

            return new(
                selector,
                key.Value,
                accepted,
                rejected
            );

            JoinedPair[]? Read(Expr.List list)
            {
                if (list.Tail is not Expr.Variable suffix || suffix.Name != rest.Name || list.Items.Count == 0)
                {
                    return null;
                }

                var pairs = new List<JoinedPair>();
                bool computed = false;
                foreach (var item in list.Items)
                {
                    if (item is not Expr.Tuple { Items: [Expr.Literal label, var operand] })
                    {
                        return null;
                    }
                    if (operand is Expr.Variable member && (member.Name == temporary.Name || member.Name == retained.Name))
                    {
                        pairs.Add(new(label.Value, member.Name == temporary.Name ? 0 : 1, null));
                    }
                    else if (!computed && operand is Expr.Call { Arguments: [Expr.Variable argument] } call
                        && argument.Name == record.Name && ReadEntryCall(call, [record.Name]) is { } invoke)
                    {
                        computed = true;
                        pairs.Add(new(label.Value, -1, invoke));
                    }
                    else
                    {
                        return null;
                    }
                }

                return pairs.ToArray();
            }
        }

        private void EmitJoinedLists(
            JoinedPair[] items,
            BeamSourceLocation previous,
            int sourceSlot,
            int suffixSlot,
            int destination
        )
        {
            // Literals and variable reads cannot fail. Evaluate the only effectful value before
            // building the immutable spine, then keep its result rooted until its pair is built.
            var produced = items.FirstOrDefault(item => item.Compute is not null)?.Compute;
            bool live = produced is not null;
            if (produced is not null)
            {
                owner.MoveToX0(YRegisterTag, sourceSlot);
                EmitEntryCall(produced, previous);
            }
            EmitOwnedRecordHeap(items.Length * (3 + ConsHeapWords), live ? 1 : 0);
            int tag = YRegisterTag;
            int tail = suffixSlot;
            for (int index = items.Length - 1; index >= 0; index--)
            {
                var pair = items[index];
                int scratch = 0;
                if (pair.Compute is not null)
                {
                    EmitFieldPair(
                        pair.Key,
                        XRegisterTag,
                        0,
                        0
                    );
                    live = false;
                }
                else
                {
                    scratch = live ? 1 : 0;
                    if (tag == XRegisterTag && scratch == tail)
                    {
                        scratch++;
                    }
                    EmitFieldPair(
                        pair.Key,
                        YRegisterTag,
                        pair.Slot,
                        scratch
                    );
                }

                int result = index == 0 ? destination : scratch;
                owner.Op(PutList, XRegisterTag, scratch);
                owner.Operand(tag, tail);
                owner.Operand(XRegisterTag, result);
                tail = result;
                tag = XRegisterTag;
            }
        }

        private sealed record JoinedListReply(
            Atom Reply,
            Term Key,
            Term Nested,
            Term Code,
            Term RetainedKey,
            Expr.RecordAccess Data
        );

        private static JoinedListReply? ReadJoinedListReply(
            Expr.Tuple tuple,
            Expr.RecordAccess selector,
            Expr.RecordAccess projected,
            Pattern.Variable retained
        )
        {
            if (tuple.Items is not [
                Expr.Literal { Value: Atom reply },
                Expr.List
                {
                    Items: [
                        Expr.Tuple
                    {
                        Items: [Expr.Literal key, Expr.Tuple
                        {
                            Items: [
                            Expr.Literal nested, Expr.Literal code, Expr.RecordAccess again
                        ]
                        }]
                    },
                        Expr.Tuple { Items: [Expr.Literal retainedKey, Expr.Variable field] }
                    ],
                    Tail: Expr.RecordAccess data
                }
            ] || field.Name != retained.Name || !SameField(projected, again) || !SameRecord(selector, data))
            {
                return null;
            }

            return new(
                reply,
                key.Value,
                nested.Value,
                code.Value,
                retainedKey.Value,
                data
            );
        }

        private void EmitJoinedListReply(JoinedListReply plan, Expr.RecordAccess measured)
        {
            // After the second trim the retained value, original record and projected record occupy Y0..Y2.
            EmitOwnedRecordHeap(4 + 3 * 3 + 2 * ConsHeapWords, 0);
            EmitSavedRecordField(1, plan.Data.Index, 0);
            EmitSavedRecordField(2, measured.Index, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(plan.Nested);
            owner.LiteralOperand(plan.Code);
            owner.Operand(XRegisterTag, 1);
            EmitFieldPair(
                plan.RetainedKey,
                YRegisterTag,
                0,
                2
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
            EmitFieldPair(
                plan.Key,
                XRegisterTag,
                1,
                1
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitFieldPair(
                plan.Reply,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(3);
        }

        private Action? ReadJoinedListFailure(
            Clause branch,
            HashSet<string> inputs,
            Pattern.Variable context,
            Pattern.Variable seed,
            JoinedListReply reply,
            BeamSourceLocation previous
        )
        {
            if (branch is not
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable reason] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable status, Value: Expr.Call invoke },
                    Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom response }, Expr.List
                            {
                                Items: [Expr.Tuple { Items: [Expr.Literal key, Expr.Variable result] }],
                                Tail: Expr.RecordAccess data
                            }
                    ]
                        }
                ]
                    }
                } || !DistinctBindings(reason, status) || inputs.Contains(reason.Name) || inputs.Contains(status.Name)
                || status.Name != result.Name || !reply.Reply.Equals(response) || !SameField(reply.Data, data)
                || ReadEntryCall(invoke, [], [
                    string.Empty, string.Empty, string.Empty, reason.Name, context.Name, seed.Name
                ]) is not { } call)
            {
                return null;
            }

            return () =>
            {
                owner.EmitOrderedTailMoves(call.Moves, call.Constants, call.SavedInputs);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    YRegisterTag,
                    5
                );
                EmitRangeTrim(5, 1);
                EmitEntryCall(call with { Moves = [], Constants = [], SavedInputs = null }, previous);
                EmitOwnedRecordHeap(3 + ConsHeapWords + 3, 1);
                EmitSavedRecordField(0, data.Index, 1);
                EmitFieldPair(
                    key.Value,
                    XRegisterTag,
                    0,
                    0
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                EmitFieldPair(
                    response,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
            };
        }

        private bool TryEmitJoinedRecordLists(FunctionDefinition function, Clause clause)
        {
            if (clause.Patterns is not [.., Pattern.Variable seed, Pattern.Variable context]
                || !DistinctBindings(seed, context)
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call selector,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom accepted }, Pattern.Variable resource
                            ]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable record, Pattern.Variable suffix] },
                                Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable original] } lookup
                            },
                                Expr.Match { Pattern: Pattern.Variable interim, Value: Expr.Call { Arguments: [Expr.Variable source] } transform },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable retained, Value: Expr.Call
                                {
                                    Arguments: [
                                    Expr.RecordAccess { Value: Expr.Variable carrier } access, Expr.Variable prior, var defaultValue
                                ]
                                } combine
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable temporary, Value: Expr.Call
                                {
                                    Arguments: [Expr.RecordAccess { Value: Expr.Variable ownerValue } measured]
                                } convert
                            },
                                Expr.Match { Pattern: Pattern.Variable list, Value: Expr.Case lists },
                                Expr.Call { Arguments: [Expr.Variable input, var option, Expr.Variable supplied, Expr.Variable handle] } effect,
                                Expr.Call { Arguments: [Expr.Variable release] } finish,
                                Expr.Tuple output
                            ]
                        }
                    },
                    { Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom rejected }, _] }] } other
                    ]
                } decision || accepted.Equals(rejected) || CompareAtoms(accepted, rejected) <= 0
                || seed.Name != original.Name || source.Name != seed.Name || carrier.Name != context.Name
                || prior.Name != interim.Name || ownerValue.Name != record.Name || input.Name != context.Name
                || supplied.Name != list.Name || handle.Name != resource.Name || release.Name != resource.Name
                || !AttributeLiteral.TryNormalizeConstant(defaultValue, out var constant)
                || !AttributeLiteral.TryNormalizeConstant(option, out var argument)
                || !TryResolveOrdinaryCallTarget(combine, out var combineModule)
                || !TryResolveOrdinaryCallTarget(convert, out var convertModule)
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule)
                || ReadEntryCall(finish, [resource.Name]) is not { } closePlan
                || ReadEntryCall(lookup, [seed.Name]) is not { Module: null } lookupPlan
                || ReadEntryCall(transform, [seed.Name]) is not { } transformPlan
                || owner.IsDeclaredNative((lookup.Function, 1)) || !ReturnsTuple(
                    lookup,
                    2,
                    [],
                    exact: true
                ))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var inputs = parameters.Where(name => name != VariableScopeNames.Wildcard).ToHashSet(StringComparer.Ordinal);
            var bound = new HashSet<string>(inputs, StringComparer.Ordinal);
            if (!BindOnce(
                bound,
                resource,
                record,
                suffix,
                interim,
                retained,
                temporary,
                list
            )
                || ReadEntryCall(selector, parameters) is not { } start
                || ReadJoinedLists(
                    lists,
                    context,
                    record,
                    suffix,
                    retained,
                    temporary,
                    bound
                ) is not { } selection
                || !SameRecord(access, selection.Selector)
                || ReadJoinedListReply(
                    output,
                    access,
                    measured,
                    retained
                ) is not { } reply
                || ReadJoinedListFailure(
                    other,
                    inputs,
                    context,
                    seed,
                    reply,
                    CallLocation(selector, location)
                ) is not { } failure
                || !HasDominatingRecordRead(function, function.Arity - 1, access))
            {
                return false;
            }

            int success = Label();
            int otherwise = Label();
            int join = Label();
            int error = Label();
            int invalid = Label();
            int badCase = Label();
            // Last-use order from the join outwards. The seed slot changes owner as soon as its final use is prepared.
            string[] slots = [temporary.Name, retained.Name, suffix.Name, resource.Name, context.Name, seed.Name];
            int frame = slots.Length;
            int sourceSlot = Array.IndexOf(slots, seed.Name);
            int contextSlot = Array.IndexOf(slots, context.Name);
            int resourceSlot = Array.IndexOf(slots, resource.Name);
            int suffixSlot = Array.IndexOf(slots, suffix.Name);
            int retainedSlot = Array.IndexOf(slots, retained.Name);
            int temporarySlot = Array.IndexOf(slots, temporary.Name);
            EmitGeneralFrame(function.Arity, 2, frame);
            owner.MoveRegister(
                XRegisterTag,
                function.Arity - 1,
                YRegisterTag,
                contextSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                function.Arity - 2,
                YRegisterTag,
                sourceSlot
            );
            EmitEntryCall(start);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                badCase
            );
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, resourceSlot);
            EmitAtomMatrixSelection(1, badCase, [(rejected, error), (accepted, success)]);

            Mark(success);
            owner.MoveToX0(YRegisterTag, sourceSlot);
            EmitEntryCall(lookupPlan, CallLocation(selector, location));
            EmitRangeProjection(0, 1, suffixSlot);
            owner.Op(Swap, YRegisterTag, sourceSlot);
            owner.Operand(XRegisterTag, 0);
            EmitEntryCall(transformPlan, CallLocation(lookup, location));
            EmitSavedRecordField(contextSlot, access.Index, 1);
            owner.EmitConstant(constant, 2);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            EmitEntryCall(new EntryCall(
                combine,
                combineModule,
                [],
                []
            ), CallLocation(transform, location));

            // Delay the first projection until the call has killed all other uses of the pair.
            owner.Op(GetTupleElement, YRegisterTag, sourceSlot);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, sourceSlot);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                retainedSlot
            );
            owner.EmitRecordTest(
                invalid,
                YRegisterTag,
                sourceSlot,
                Term.A(measured.Name),
                measured.Arity
            );
            EmitSavedRecordField(sourceSlot, measured.Index, 0);
            EmitEntryCall(new EntryCall(
                convert,
                convertModule,
                [],
                []
            ), CallLocation(combine, location));
            EmitSavedRecordField(contextSlot, selection.Selector.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                temporarySlot
            );
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(selection.Key);

            var at = CallLocation(convert, location);
            EmitJoinedLists(
                selection.Matched,
                at,
                sourceSlot,
                suffixSlot,
                2
            );
            JumpTo(join);
            Mark(otherwise);
            EmitJoinedLists(
                selection.Default,
                at,
                sourceSlot,
                suffixSlot,
                2
            );

            Mark(join);
            owner.EmitConstant(argument, 1);
            owner.MoveRegister(
                YRegisterTag,
                resourceSlot,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                retainedSlot,
                YRegisterTag,
                suffixSlot
            );
            EmitRangeTrim(suffixSlot, frame - suffixSlot);
            owner.MoveToX0(YRegisterTag, contextSlot - suffixSlot);
            EmitEntryCall(new EntryCall(
                effect,
                effectModule,
                [],
                []
            ), at);
            owner.MoveToX0(YRegisterTag, resourceSlot - suffixSlot);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                resourceSlot - suffixSlot
            );
            EmitRangeTrim(resourceSlot - suffixSlot, frame - resourceSlot);
            EmitEntryCall(closePlan, CallLocation(effect, location));
            EmitJoinedListReply(reply, measured);

            Mark(error);
            failure();
            Mark(invalid);
            EmitSavedRecordFailure(measured, sourceSlot);
            Mark(badCase);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitRecordAccumulatorPaths(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitClosedCallbackRows(function) || TryEmitCheckedEmptyFields(function),
                2 => TryEmitCaughtAccumulator(function) || TryEmitNestedRecordReduction(function),
                3 => TryEmitElementReplacement(function),
                _ => false
            };
        }

        private bool TryEmitClosedCallbackRows(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable original],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Call
                        {
                            Arguments: [
                    Expr.Variable input, Expr.List { Items.Count: > 1, Tail: null } list
                ]
                        } tail]
                    } body
                } clause] || original.Name == VariableScopeNames.Wildcard || original.Name != input.Name
                || list.Items.Count >= FirstReservedXRegister || !TryResolveOrdinaryCallTarget(tail, out var module))
            {
                return false;
            }

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (Expr item in body.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Pattern.Variable variable, Value: var value }
                    || variable.Name == original.Name || variable.Name == VariableScopeNames.Wildcard
                    || !AttributeLiteral.TryNormalizeConstant(value, out var literal, constants)
                    || !constants.TryAdd(variable.Name, literal))
                {
                    return false;
                }
            }

            var callbacks = new List<Action>();
            var rows = new List<EntryConstructedArgument>();
            int words = 0;
            foreach (var item in list.Items)
            {
                if (item is not Expr.Tuple tuple)
                {
                    return false;
                }
                int register = callbacks.Count + 1;
                var fields = new (int? Source, Term? Constant)[tuple.Items.Count];
                for (int index = 0; index < fields.Length; index++)
                {
                    Expr element = tuple.Items[index];
                    if (element is Expr.FunctionReference reference && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                    {
                        callbacks.Add(() => owner.EmitDeclaredFunctionReference(reference, entry, register));
                        fields[index] = (register, null);
                    }
                    else if (element is Expr.Fun { SelfName: null } fun
                        && ReadUsedEntryParameters(new Clause(
                            [.. clause.Patterns, .. constants.Keys.Select(name => new Pattern.Variable(name))],
                            null,
                            fun
                        )) is { Count: 0 })
                    {
                        callbacks.Add(() => EmitGeneralClosure(fun, heapChecked: true, destination: register));
                        fields[index] = (register, null);
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(element, out var literal, constants))
                    {
                        fields[index] = (null, literal);
                    }
                    else
                    {
                        return false;
                    }
                }

                if (callbacks.Count != register)
                {
                    return false;
                }
                var row = new EntryConstructedArgument(register, true, fields);
                rows.Add(row);
                words += row.HeapWords + ConsHeapWords;
            }

            owner.EmitClosureAllocation(words, function.Arity, callbacks.Count);
            foreach (var callback in callbacks)
            {
                callback();
            }
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                int x = rows[i].Register;
                EmitEntryConstruction(rows[i]);
                EmitBranchCons(() => owner.Operand(XRegisterTag, x), i + 1 == rows.Count ? null : x + 1, x);
            }
            EmitRegisterTailTarget(tail with { Module = module }, 2);

            return true;
        }

        private bool TryEmitCheckedEmptyFields(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable record, Value: Expr.Call read },
                    Expr.Match { Pattern: Pattern.Tuple tuple, Value: Expr.Variable checkedValue } check,
                    Expr.Call { Arguments: [Expr.Variable selected] } tail
                ]
                    }
                }] || !DistinctBindings(input, record) || checkedValue.Name != record.Name
                || !HasTupleTag(tuple, out var tag) || ReadEntryCall(read, [input.Name]) is not { } producer
                || ReadEntryCall(tail, [selected.Name]) is not { } consumer)
            {
                return false;
            }

            int project = -1;
            var tests = new List<int>();
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (IsEmptyListPattern(tuple.Items[index]))
                {
                    tests.Add(index);
                }
                else if (!IsWildcard(tuple.Items[index]))
                {
                    if (project >= 0 || tuple.Items[index] is not Pattern.Variable member
                        || !DistinctBindings(input, record, member) || member.Name != selected.Name)
                    {
                        return false;
                    }
                    project = index;
                }
            }
            if (project < 0 || tests.Count == 0)
            {
                return false;
            }

            int failure = Label();
            EmitFrameAllocation(1, 0);
            EmitEntryCall(producer);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            foreach (int test in tests)
            {
                owner.EmitTuplePart(0, test, 1);
                owner.EmitNilTest(XRegisterTag, 1, failure);
            }
            owner.EmitTuplePart(0, project, 0);
            EmitPreparedFrameTail(consumer, CallLocation(read, location), 0);
            Mark(failure);
            EmitAccumulatorMatchFailure(
                check,
                read,
                XRegisterTag,
                0
            );

            return true;
        }

        private void EmitAccumulatorMatchFailure(
            Expr.Match match,
            Expr.Call read,
            int tag,
            int slot
        )
        {
            owner.EmitLine(match.SourceLine > 0
                ? new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine) : CallLocation(read, location));
            owner.Op(BadMatch, tag, slot);
        }

        private bool TryEmitCaughtAccumulator(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }, Pattern.Variable acc
                    ],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call operation,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Variable updated],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable remaining, Expr.Variable result
                            ]
                                } success
                            }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                                Pattern.Literal { Value: Atom kind }, Pattern.Literal { Value: Atom reason }, var trace
                            ]
                                }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous }
                            ]
                                } recovery
                            }]
                    }
                },
                { Guard: null, Patterns: [var nil, Pattern.Variable finish], Body: Expr.Variable returned }
            ] || !IsEmptyListPattern(nil) || finish.Name != returned.Name || finish.Name == VariableScopeNames.Wildcard
                || !DistinctBindings(
                    head,
                    tail,
                    acc,
                    updated
                ) || !IsWildcard(trace)
                || remaining.Name != tail.Name || result.Name != updated.Name || rest.Name != tail.Name
                || item.Name != head.Name || previous.Name != acc.Name
                || success.Function != function.Name || recovery.Function != function.Name
                || ReadEntryCall(operation, [string.Empty, acc.Name], [tail.Name, head.Name]) is not { } invoke)
            {
                return false;
            }

            int fail = owner.nextLabel - 2;
            int handler = Label();
            int propagate = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(2, 4);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                2
            );
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            owner.EmitOrderedTailMoves(invoke.Moves, invoke.Constants, invoke.SavedInputs);
            EmitEntryCall(invoke with { Moves = [], Constants = [], SavedInputs = null });
            owner.Op(TryEnd, YRegisterTag, 3);
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 0)]);
            EmitPreparedFrameTail(new EntryCall(
                success,
                null,
                [],
                []
            ), location, 4);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitAtomTest(1, reason.Name, propagate);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                recovery,
                null,
                [],
                []
            ), location, 4);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, fail);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitElementReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [
                        Pattern.Variable item, Pattern.Variable position,
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }
                    ],
                    Guard: Expr.Binary { Left: Expr.Call left, Right: Expr.Call right } compare,
                    Body: Expr.List { Items: [Expr.Variable replacement], Tail: Expr.Variable suffix }
                },
                {
                    Guard: null, Patterns: [
                        Pattern.Variable value, Pattern.Variable index,
                        Pattern.List { Items: [Pattern.Variable original], Tail: Pattern.Variable more }
                    ],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable keep],
                        Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable first, Expr.Variable second, Expr.Variable remaining
                        ]
                        } recur
                    }
                },
                { Guard: null, Patterns: [_, _, var empty], Body: Expr.Call thrown } fallback
            ] || !IsEmptyListPattern(empty) || !HasUnconditionalParameters(fallback with { Patterns = fallback.Patterns.Take(2).ToArray() })
                || !DistinctBindings(
                    item,
                    position,
                    head,
                    tail
                ) || !DistinctBindings(
                    value,
                    index,
                    original,
                    more
                )
                || compare.Operator is not (ErlangOperators.NumericEqual or ErlangOperators.ExactEqual)
                || !Element(left, item) || !Element(right, head) || replacement.Name != item.Name || suffix.Name != tail.Name
                || keep.Name != original.Name || first.Name != value.Name || second.Name != index.Name || remaining.Name != more.Name
                || recur.Function != function.Name || ReadStackFreeThrow(thrown, requireCallerHandler: true) is not
                {
                    Arguments: [Expr.Literal exception, Expr.Literal reason, Expr.Literal { Value: Nil }]
                } raised)
            {
                return false;
            }

            Integer? selector = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) => ReferenceEquals(call, recur)
                    || call.Arguments[1] is Expr.Literal { Value: Integer literal } && (selector ??= literal).Equals(literal)
            )
                || selector is null)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int retry = Label();
            int done = Label();
            owner.EmitNonemptyList(2, done);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            ElementBif(0, 4);
            ElementBif(3, 5);
            owner.Op(compare.Operator == ErlangOperators.NumericEqual ? NumericEqualTest : ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 5);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
            owner.instructions.WriteByte(Return);
            Mark(retry);
            EmitFrameAllocation(4, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                YRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                recur,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            if (owner.ReadResultAlternatives()?.Proves((function.Name, function.Arity), 2, nonempty: false) != true)
            {
                owner.EmitNilTest(XRegisterTag, 2, failure);
            }
            owner.EmitConstant(reason.Value, 1);
            owner.EmitConstant(exception.Value, 0);
            // The successful nil test supplies the empty stack argument in X2.
            EmitRegisterTailTarget(raised, 3);

            return true;

            bool Element(Expr.Call call, Pattern.Variable tuple) =>
                call is { Function: AutoImportNames.Element, Arguments: [Expr.Variable n, Expr.Variable t] }
                && owner.ResolvesErlangBif(call) && n.Name == position.Name && t.Name == tuple.Name;

            void ElementBif(int source, int destination)
            {
                owner.Op(BifTwo, LabelTag, retry);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
                owner.LiteralOperand(selector!);
                owner.Operand(XRegisterTag, source);
                owner.Operand(XRegisterTag, destination);
            }
        }


        private sealed record AccumulatorClause(
            Atom Category,
            Atom Tag,
            int Width,
            (int Index, string Name)[] Payload,
            Expr.Match Check,
            EntryCall Read,
            EntryCall Tail,
            int ErrorSlot,
            Action<int> Emit
        );

        private bool TryEmitNestedRecordReduction(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, Pattern.Variable original], Body: Expr.Variable result
                } || original.Name == VariableScopeNames.Wildcard || original.Name != result.Name || ignored.Name == original.Name)
            {
                return false;
            }

            var groups = new Dictionary<Atom, Dictionary<int, AccumulatorClause>>();
            (Atom Tag, int Width, int Selector, int Payload)? envelope = null;
            foreach (Clause clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple outer, Pattern.Variable context], Body: Expr.Sequence sequence
                    } || context.Name == VariableScopeNames.Wildcard || !HasTupleTag(outer, out var tag))
                {
                    return false;
                }

                var tested = outer.Items.Select((field, index) => (Field: field, Index: index)).Skip(1)
                    .Where(item => !IsWildcard(item.Field)).ToArray();
                if (tested is not [(Pattern.Literal { Value: Atom category }, var selector), (Pattern.Tuple payload, var position)]
                    || !HasTupleTag(payload, out var inner))
                {
                    return false;
                }
                var shape = (tag, outer.Items.Count, selector, position);
                if (envelope is { } previous && !previous.Equals(shape))
                {
                    return false;
                }

                envelope = shape;
                if (!groups.TryGetValue(category, out var alternatives))
                {
                    groups.Add(category, alternatives = []);
                }
                if (ReadAccumulatorClause(
                    category,
                    inner,
                    payload,
                    context,
                    sequence
                ) is not { } plan
                    || !alternatives.TryAdd(payload.Items.Count, plan))
                {
                    return false;
                }
            }

            if (envelope is not { } common || groups.Count < 2)
            {
                return false;
            }

            // All rejections return the untouched second argument. Distinct sizes admit one arity dispatch.
            var table = groups.OrderByDescending(group => group.Key, AtomDispatchOrder)
                .Select(group => (group.Key, Target: Label(), Arms: group.Value.OrderByDescending(pair => pair.Key).ToArray())).ToArray();
            var entries = table.Select(group => group.Arms.Select(pair =>
                (Arm: pair.Value, Target: group.Arms.Length > 1 ? Label() : group.Target)).ToArray()).ToArray();
            int fallback = Label();
            var failures = entries.SelectMany(group => group).Select(entry => (entry.Arm, Error: Label())).ToArray();
            int errorIndex = 0;
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                common.Tag,
                common.Width
            );
            owner.EmitTuplePart(0, common.Selector, 2);
            owner.EmitTuplePart(0, common.Payload, 0);
            EmitAtomMatrixSelection(2, fallback, table.Reverse().Select(group => (group.Key, group.Target)));
            for (int group = 0; group < table.Length; group++)
            {
                Mark(table[group].Target);
                var arms = entries[group];
                if (arms.Length > 1)
                {
                    owner.EmitTupleArityDispatch(fallback, arms.Reverse().Select(item => (item.Arm.Width, item.Target)).ToArray());
                }
                foreach (var (arm, label) in arms)
                {
                    if (arms.Length > 1)
                    {
                        Mark(label);
                        owner.EmitTuplePart(0, 0, 2);
                    }
                    else
                    {
                        owner.EmitRecordTest(
                            fallback,
                            XRegisterTag,
                            0,
                            arm.Tag,
                            arm.Width
                        );
                    }

                    // One field can replace its owner. Two or more retain a single table root across the call.
                    if (arm.Payload.Length == 1)
                    {
                        owner.EmitTuplePart(0, arm.Payload[0].Index, 0);
                    }
                    if (arms.Length > 1)
                    {
                        owner.EmitAtomTest(2, arm.Tag.Name, fallback);
                    }
                    arm.Emit(failures[errorIndex++].Error);
                }
            }

            Mark(fallback);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            foreach (var (arm, error) in failures)
            {
                Mark(error);
                EmitAccumulatorMatchFailure(
                    arm.Check,
                    arm.Read.Call,
                    arm.ErrorSlot < 0 ? XRegisterTag : YRegisterTag,
                    Math.Max(0, arm.ErrorSlot)
                );
            }

            return true;
        }

        private AccumulatorClause? ReadAccumulatorClause(
            Atom category,
            Atom tag,
            Pattern.Tuple payload,
            Pattern.Variable context,
            Expr.Sequence sequence
        )
        {
            if (sequence.Items.Count is < 2 or > 3 || sequence.Items[0] is not Expr.Match check
                || sequence.Items[^1] is not Expr.Call
                {
                    Arguments: [
                    Expr.RecordUpdate { Value: Expr.Variable modified, Fields.Count: > 0 } update, Expr.Variable receiver
                ]
                } tail || receiver.Name != context.Name || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return null;
            }

            Pattern.Tuple state;
            Pattern.Variable binding;
            Expr.Call read;
            if (check is { Pattern: Pattern.Tuple pattern, Value: Expr.Match { Pattern: Pattern.Variable name, Value: Expr.Call get } })
            {
                state = pattern;
                binding = name;
                read = get;
            }
            else if (check is { Pattern: AliasPattern alias, Value: Expr.Call invoke }
                && TryReadPatternAlias(alias, out binding, out var shape) && shape is Pattern.Tuple pair)
            {
                state = pair;
                read = invoke;
            }
            else
            {
                return null;
            }

            if (modified.Name != binding.Name || !HasTupleTag(state, out var recordTag)
                || recordTag.Name != update.Name || state.Items.Count != update.Arity
                || read.Arguments is not [Expr.Variable actual] || actual.Name != context.Name
                || ReadEntryCall(read, [context.Name]) is not { } getPlan
                || update.Fields.Select(field => field.Index).Distinct().Count() != update.Fields.Count)
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, context, binding))
            {
                return null;
            }
            var values = new List<(int Index, string Name)>();
            for (int index = 1; index < payload.Items.Count; index++)
            {
                if (IsWildcard(payload.Items[index]))
                {
                    continue;
                }
                if (payload.Items[index] is not Pattern.Variable value || !BindOnce(names, value))
                {
                    return null;
                }
                values.Add((index, value.Name));
            }

            var members = new List<(int Index, string Name)>();
            var stacks = new List<(int Index, string Head, string Tail)>();
            for (int index = 1; index < state.Items.Count; index++)
            {
                Pattern member = state.Items[index];
                if (IsWildcard(member))
                {
                    continue;
                }
                if (member is Pattern.Variable simple && BindOnce(names, simple))
                {
                    members.Add((index, simple.Name));
                }
                else if (member is Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }
                    && BindOnce(names, head, rest))
                {
                    stacks.Add((index, head.Name, rest.Name));
                }
                else
                {
                    return null;
                }
            }

            (string Binding, Expr.Tuple Tuple)? constructed = null;
            if (sequence.Items.Count == 3)
            {
                if (sequence.Items[1] is not Expr.Match { Pattern: Pattern.Variable temporary, Value: Expr.Tuple tuple }
                    || !BindOnce(names, temporary))
                {
                    return null;
                }
                constructed = (temporary.Name, tuple);
            }

            var tailPlan = new EntryCall(
                tail,
                target,
                [],
                []
            );
            int saved = -1;
            var emit = stacks.Count == 0
                ? ReadAccumulatorPush(
                    getPlan,
                    recordTag,
                    members,
                    values,
                    constructed,
                    update,
                    tailPlan
                )
                : ReadAccumulatorPop(
                    getPlan,
                    recordTag,
                    members,
                    values,
                    constructed,
                    update,
                    tailPlan,
                    stacks,
                    out saved
                );

            return emit is null ? null : new(
                category,
                tag,
                payload.Items.Count,
                values.ToArray(),
                check,
                getPlan,
                tailPlan,
                saved,
                emit
            );
        }

        private Action<int>? ReadAccumulatorPush(
            EntryCall read,
            Atom recordTag,
            List<(int Index, string Name)> fields,
            List<(int Index, string Name)> payload,
            (string Binding, Expr.Tuple Tuple)? build,
            Expr.RecordUpdate update,
            EntryCall tail
        )
        {
            int frame = payload.Count == 0 ? 1 : 2;
            // Keep the original record in X0 through all projections. Reuse dead argument registers for constructors.
            var places = new Dictionary<string, (int Tag, int Register)>(StringComparer.Ordinal);
            int next = 1;
            foreach (var field in fields)
            {
                places.Add(field.Name, (XRegisterTag, next++));
            }
            foreach (var field in payload)
            {
                places.Add(field.Name, payload.Count == 1 ? (YRegisterTag, 0) : (XRegisterTag, next++));
            }

            var uses = update.Fields.SelectMany(field => LocalFunctionEntries.Walk(field.Value))
                .Concat(build is { } tuple ? LocalFunctionEntries.Walk(tuple.Tuple) : [])
                .OfType<Expr.Variable>().GroupBy(item => item.Name, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            int heap = update.Arity + 1;
            var operations = new List<Action>();
            if (build is { } pack)
            {
                if (pack.Tuple.Items.Count == 0 || !pack.Tuple.Items.All(item => item is Expr.Variable)
                    || !uses.ContainsKey(pack.Binding))
                {
                    return null;
                }
                var sources = pack.Tuple.Items.Cast<Expr.Variable>().Select(item => item.Name).ToArray();
                if (!sources.All(places.ContainsKey))
                {
                    return null;
                }
                int result = Recycle(sources);
                heap += sources.Length + 1;
                places.Add(pack.Binding, (XRegisterTag, result));
                operations.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, sources.Length, result);
                    foreach (string source in sources)
                    {
                        Operand(source);
                    }
                });
            }

            var replacements = new List<(int Index, Term? Constant, int Register)>();
            foreach (var field in update.Fields)
            {
                if (AttributeLiteral.TryNormalizeConstant(field.Value, out var literal))
                {
                    replacements.Add((field.Index, literal, -1));
                    continue;
                }
                if (field.Value is not Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable rest }
                    || !places.ContainsKey(head.Name) || !places.ContainsKey(rest.Name)
                    || update.Fields.Count == 1 && !fields.Contains((field.Index, rest.Name)))
                {
                    return null;
                }
                int output = Recycle([head.Name, rest.Name]);
                heap += ConsHeapWords;
                operations.Add(() =>
                {
                    owner.instructions.WriteByte(PutList);
                    Operand(head.Name);
                    Operand(rest.Name);
                    owner.Operand(XRegisterTag, output);
                });
                replacements.Add((field.Index, null, output));
            }

            if (next > FirstReservedXRegister || replacements.All(field => field.Constant is not null)
                || uses.Values.Any(count => count != 0))
            {
                return null;
            }

            return failure =>
            {
                EmitFrameAllocation(2, frame);
                if (frame > 1)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                }
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    frame - 1
                );
                owner.MoveToX0(XRegisterTag, 1);
                EmitEntryCall(read);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    recordTag,
                    update.Arity
                );
                EmitOwnedRecordHeap(heap, 1);
                foreach (var field in fields)
                {
                    owner.EmitTuplePart(0, field.Index, places[field.Name].Register);
                }
                if (payload.Count > 1)
                {
                    foreach (var field in payload)
                    {
                        owner.EmitTuplePart(
                            0,
                            field.Index,
                            places[field.Name].Register,
                            YRegisterTag
                        );
                    }
                }
                foreach (var operation in operations)
                {
                    operation();
                }

                // A cons extending the old field cannot be equal to that field.
                owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, replacements.Count * 2);
                foreach (var replacement in replacements.OrderBy(field => field.Index))
                {
                    owner.Operand(BeamWire.UnsignedTag, replacement.Index + 1);
                    if (replacement.Constant is { } constant)
                    {
                        owner.LiteralOperand(constant);
                    }
                    else
                    {
                        owner.EmitTypedRegister(replacement.Register, ConsTypeBits);
                    }
                }
                owner.MoveRegister(
                    YRegisterTag,
                    frame - 1,
                    XRegisterTag,
                    1
                );
                EmitPreparedFrameTail(tail, CallLocation(read.Call, location), frame);
            };

            void Operand(string name)
            {
                var value = places[name];
                owner.Operand(value.Tag, value.Register);
            }

            int Recycle(string[] names)
            {
                int output = int.MaxValue;
                foreach (string name in names)
                {
                    if (--uses[name] == 0 && places[name].Tag == XRegisterTag)
                    {
                        output = Math.Min(output, places[name].Register);
                    }
                }

                return output == int.MaxValue ? next++ : output;
            }
        }

        private Action<int>? ReadAccumulatorPop(
            EntryCall read,
            Atom recordTag,
            List<(int Index, string Name)> fields,
            List<(int Index, string Name)> payload,
            (string Binding, Expr.Tuple Tuple)? build,
            Expr.RecordUpdate update,
            EntryCall tail,
            List<(int Index, string Head, string Tail)> stacks,
            out int errorSlot
        )
        {
            errorSlot = -1;
            if (payload.Count != 1 || build is not { } pack || pack.Tuple.Items is not [Expr.Variable first, Expr.Call, ..]
                || first.Name != payload[0].Name || update.Fields.Count < 2)
            {
                return null;
            }

            var calls = new List<(int Position, EntryCall Plan)>();
            foreach (var item in pack.Tuple.Items.Skip(1))
            {
                if (item is not Expr.Call { Arguments: [Expr.Variable arg] } call
                    || ReadEntryCall(call, [arg.Name]) is not { } plan)
                {
                    return null;
                }
                int position = fields.FindIndex(field => field.Name == arg.Name);
                if (position < 0)
                {
                    return null;
                }
                calls.Add((fields[position].Index, plan));
            }

            // Two saved arguments, the checked record, head/tail pairs, and all but the last call result.
            int size = 3 + 2 * stacks.Count + calls.Count - 1;
            if (size >= FirstReservedXRegister)
            {
                return null;
            }
            int context = size - 1;
            int payloadSlot = context - 1;
            int record = payloadSlot - 1;
            var slots = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < stacks.Count; i++)
            {
                slots.Add(stacks[i].Head, record - 1 - i * 2);
                slots.Add(stacks[i].Tail, record - 2 - i * 2);
            }

            int previous = -1;
            var replacements = new List<(int Field, int Tag, int Register, int Type)>();
            foreach (var field in update.Fields.OrderBy(field => field.Index))
            {
                if (field.Value is Expr.Variable value && slots.TryGetValue(value.Name, out int slot))
                {
                    replacements.Add((field.Index, YRegisterTag, slot, 0));
                }
                else if (previous < 0 && field.Value is Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable rest }
                    && head.Name == pack.Binding && slots.TryGetValue(rest.Name, out previous))
                {
                    replacements.Add((field.Index, XRegisterTag, 0, ConsTypeBits));
                }
                else
                {
                    return null;
                }
            }
            if (previous < 0)
            {
                return null;
            }

            errorSlot = record;

            return failure =>
            {
                EmitGeneralFrame(2, 2, size);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    payloadSlot
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    context
                );
                owner.MoveToX0(XRegisterTag, 1);
                EmitEntryCall(read);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    record
                );
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    recordTag,
                    update.Arity
                );

                // Keep the unmatched term available on every failing list test.
                owner.EmitTuplePart(0, stacks[0].Index, 0);
                for (int i = 0; i < stacks.Count; i++)
                {
                    int input = i % 2;
                    owner.EmitNonemptyList(input, failure);
                    if (i + 1 < stacks.Count)
                    {
                        owner.EmitTuplePart(
                            record,
                            stacks[i + 1].Index,
                            1 - input,
                            YRegisterTag
                        );
                    }
                    owner.EmitListParts(
                        input,
                        YRegisterTag,
                        slots[stacks[i].Head],
                        YRegisterTag,
                        slots[stacks[i].Tail]
                    );
                }

                var at = CallLocation(read.Call, location);
                for (int i = 0; i < calls.Count; i++)
                {
                    var (position, call) = calls[i];
                    owner.EmitTuplePart(
                        record,
                        position,
                        i == 0 ? 0 : 1,
                        YRegisterTag
                    );
                    if (i > 0)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            YRegisterTag,
                            calls.Count - i - 1
                        );
                        owner.MoveToX0(XRegisterTag, 1);
                    }
                    EmitEntryCall(call, at);
                    at = CallLocation(call.Call, at);
                }

                EmitOwnedRecordHeap(update.Arity + 1 + pack.Tuple.Items.Count + 1 + ConsHeapWords, 1);
                owner.EmitTupleHeader(XRegisterTag, pack.Tuple.Items.Count);
                owner.Operand(YRegisterTag, payloadSlot);
                for (int slot = calls.Count - 2; slot >= 0; slot--)
                {
                    owner.Operand(YRegisterTag, slot);
                }
                owner.Operand(XRegisterTag, 0);
                EmitRecordCons(YRegisterTag, previous);
                EmitStackRecordUpdate(
                    update.Arity,
                    record,
                    false,
                    replacements.ToArray()
                );
                owner.MoveRegister(
                    YRegisterTag,
                    context,
                    XRegisterTag,
                    1
                );
                EmitPreparedFrameTail(tail, at, size);
            };
        }

        private bool TryEmitTaggedCallbackPaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Clauses switch
            {
                [{ Guard: null } clause] => TryEmitExtendedPairResult(clause) || TryEmitWrappedPairDispatch(clause),
                [_, _, _] => TryEmitAlternativeRecordChanges(function) || TryEmitTaggedStateRequests(function),
                [_, _, _, _] => TryEmitTaggedStateSignals(function),
                _ => false
            };
        }

        private bool TryEmitExtendedPairResult(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable argument, var options] } begin,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match
                                {
                                    Pattern: Pattern.Variable extra,
                                    Value: Expr.Call { Arguments: [Expr.Variable supplied] } project
                                },
                                        Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable saved, Expr.Variable added] }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable returned }]
                    }
                }
                || !DistinctBindings(input, value, extra) || !DistinctBindings(input, other)
                || argument.Name != input.Name || supplied.Name != value.Name || saved.Name != value.Name
                || added.Name != extra.Name || returned.Name != other.Name
                || !AttributeLiteral.TryNormalizeConstant(options, out Term initial)
                || !TryResolveOrdinaryCallTarget(begin, out _) || !TryResolveOrdinaryCallTarget(project, out _))
            {
                return false;
            }

            int passthrough = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(initial, 2);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(begin, location);
            owner.EmitRecordTest(
                passthrough,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(project, at);
            EmitStateReply(
                reply.Value,
                1,
                4,
                true
            );
            Mark(passthrough);
            owner.EmitFrameReturn(1);

            return true;
        }

        // A chain of literal-key pairs (or one-field records) may wrap a single dynamic value.
        // Each construction is pure, and consumes its immediate predecessor in X0.
        private (int Words, Action Emit)? ReadCallbackWrappers(
            Expr expression,
            string name,
            int tag,
            int register
        )
        {
            var layers = new Stack<(Term Prefix, Term? Suffix)>();
            int words = 0;
            while (expression is Expr.Tuple or Expr.RecordConstruction)
            {
                if (expression is Expr.RecordConstruction record)
                {
                    if (record.Definition.Fields.Count != 1 || record.Fields.Count != 1 || record.Wildcard is not null)
                    {
                        return null;
                    }

                    expression = RecordExpressions.Create(record);
                }

                var tuple = (Expr.Tuple)expression;
                if (tuple.Items.Count is not (2 or 3)
                    || !AttributeLiteral.TryNormalizeConstant(tuple.Items[0], out Term prefix))
                {
                    return null;
                }

                Term? suffix = null;
                if (tuple.Items.Count == 3)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(tuple.Items[2], out Term tail))
                    {
                        return null;
                    }

                    suffix = tail;
                }

                layers.Push((prefix, suffix));
                words += tuple.Items.Count + 1;
                expression = tuple.Items[1];
            }

            if (layers.Count == 0 || expression is not Expr.Variable leaf || leaf.Name != name)
            {
                return null;
            }

            return (words, () =>
            {
                int inputTag = tag;
                int source = register;
                foreach (var layer in layers)
                {
                    owner.EmitTupleHeader(XRegisterTag, layer.Suffix is null ? 2 : 3);
                    owner.LiteralOperand(layer.Prefix);
                    owner.Operand(inputTag, source);
                    if (layer.Suffix is not null)
                    {
                        owner.LiteralOperand(layer.Suffix);
                    }

                    inputTag = XRegisterTag;
                    source = 0;
                }
            }
            );
        }

        private bool TryEmitWrappedPairDispatch(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable ignored], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [Expr.Literal first, Expr.Literal second] } effect,
                            Expr.Case { Value: Expr.Call { Arguments: [] } producer, Clauses.Count: >= 2 } choice]
                    }
                }
                || !TryResolveOrdinaryCallTarget(producer, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _) && !(effect is
                {
                    DynamicRemote: false, Module: null or ErlangModuleNames.Module, Function: AutoImportNames.ProcessFlag
                } && owner.ResolvesErlangBif(effect)))
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, (int Words, Action Emit)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (Clause branch in choice.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable value] }] }
                    || value.Name == ignored.Name || value.Name == VariableScopeNames.Wildcard
                    || ReadCallbackWrappers(
                        branch.Body,
                        value.Name,
                        XRegisterTag,
                        2
                    ) is not { } plan
                    || !arms.TryAdd(key, plan))
                {
                    return false;
                }
            }

            var blocks = arms.Reverse().Select(arm => (Key: arm.Key, Target: Label(), Plan: arm.Value)).ToArray();
            int error = Label();
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(second.Value, 1);
            owner.EmitConstant(first.Value, 0);
            var at = EmitBranchCall(effect, location);
            EmitBranchCall(producer, at);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                error
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, error, blocks.Reverse().Select(block => (block.Key, block.Target)));
            foreach (var block in blocks)
            {
                Mark(block.Target);
                EmitOwnedRecordHeap(block.Plan.Words, 3);
                block.Plan.Emit();
                owner.EmitFrameReturn();
            }

            Mark(error);
            EmitCaseEnd(null);

            return true;
        }

        private bool TryEmitAlternativeRecordChanges(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom mode }, Pattern.Variable ignored] }, _, _] } first,
                { Patterns: [Pattern.Variable any, _, _] } second,
                {
                    Guard: null, Patterns: [_, Pattern.Variable retained, _],
                    Body: Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable original] }
                } fallback]
                || !HasUnconditionalParameters(fallback) || retained.Name != original.Name || retained.Name == VariableScopeNames.Wildcard
                || ReadChange(first, ignored) is not { } restricted || ReadChange(second, any) is not { } general
                || restricted.Width != general.Width || !restricted.Tag.Equals(general.Tag))
            {
                return false;
            }

            int alternative = Label();
            int unchanged = Label();
            owner.EmitRecordTest(
                alternative,
                XRegisterTag,
                0,
                mode,
                2
            );
            // The second arm tests exactly the same state shape. A shape failure skips both arms,
            // whereas a selector mismatch must still try the second arm.
            restricted.Emit(unchanged, alternative);
            Mark(alternative);
            general.Emit(unchanged, unchanged);
            Mark(unchanged);
            EmitOwnedRecordHeap(3, 2);
            EmitStateEnvelope(
                [reply.Value],
                XRegisterTag,
                1,
                null
            );

            return true;

            (Atom Tag, int Width, Action<int, int> Emit)? ReadChange(Clause branch, Pattern.Variable unused)
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [_, var input, Pattern.Literal { Value: Atom selector }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable result,
                                Value: Expr.Call { Arguments: [Expr.Variable argument] } convert
                            },
                                var returned]
                        }
                    }
                    || ReadStateHead(input) is not { Fields: [_, Pattern.Variable field] } state
                    || !DistinctBindings(state.Alias, field, result) || unused.Name == state.Alias.Name
                    || unused.Name == field.Name || unused.Name == result.Name || argument.Name != field.Name
                    || !TryResolveOrdinaryCallTarget(convert, out _) || ReadStateResult(returned, state) is not { } output
                    || output.Update.Fields is not [{ Index: 1, Value: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable data] } }]
                    || data.Name != result.Name)
                {
                    return null;
                }

                return (state.Tag, state.Width, (badState, badSelector) =>
                {
                    owner.EmitRecordTest(
                        badState,
                        XRegisterTag,
                        1,
                        state.Tag,
                        state.Width
                    );
                    owner.EmitAtomTest(2, selector.Name, badSelector);
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(1, 1, 0);
                    EmitBranchCall(convert, location);
                    EmitOwnedRecordHeap(3 + state.Width + 1 + output.Words, 1);
                    EmitResultWrapper(tag, XRegisterTag, 0);
                    EmitStackRecordUpdate(
                        state.Width,
                        0,
                        false,
                        (1, XRegisterTag, 0, TupleTypeBits)
                    );
                    EmitStateEnvelope(
                        output.Prefix,
                        XRegisterTag,
                        0,
                        1
                    );
                }
                );
            }
        }

        private bool TryEmitTaggedStateRequests(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom read }, Pattern.Variable unused, var first],
                    Body: Expr.Tuple { Items: [Expr.Literal response, Expr.Variable projected, Expr.Variable original] }
                },
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom write }, Pattern.Variable ignored, var second],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [Expr.Variable argument] } effect,
                            Expr.Match { Pattern: Pattern.Variable a, Value: Expr.Literal left },
                            Expr.Match { Pattern: Pattern.Variable b, Value: Expr.Literal right },
                            Expr.Tuple { Items: [Expr.Literal changed, Expr.Variable x, Expr.Variable y, Expr.Variable preserved] }]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable request, Pattern.Variable sender, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            Arguments: [Expr.Literal message, Expr.List { Tail: null, Items: [Expr.Variable from, Expr.Variable received] }]
                        } warn,
                            Expr.Tuple { Items: [Expr.Literal rejected, var reason, Expr.Variable retained] }]
                    }
                }]
                || read.Equals(write) || ReadStateHead(first) is not { Fields: [_, Pattern.Variable value] } simple
                || !DistinctBindings(value, simple.Alias) || unused.Name == value.Name || unused.Name == simple.Alias.Name
                || projected.Name != value.Name || original.Name != simple.Alias.Name
                || ReadStateHead(second) is not
                {
                    Fields: [_, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom child }, Pattern.Variable payload] }]
                } nested
                || !DistinctBindings(
                    nested.Alias,
                    payload,
                    a,
                    b
                )
                || !IsWildcard(ignored) && !DistinctBindings(
                    nested.Alias,
                    payload,
                    a,
                    b,
                    ignored
                )
                || argument.Name != payload.Name || x.Name != a.Name || y.Name != b.Name || preserved.Name != nested.Alias.Name
                || !DistinctBindings(request, sender, state) || from.Name != sender.Name || received.Name != request.Name || retained.Name != state.Name
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(warn, out _)
                || ReadCallbackWrappers(
                    reason,
                    request.Name,
                    YRegisterTag,
                    1
                ) is not { } wrap)
            {
                return false;
            }

            int earlier = Label();
            int later = Label();
            int fallback = Label();
            bool readFirst = CompareAtoms(read, write) < 0;
            owner.EmitAtomSelection(
                0,
                fallback,
                readFirst ? read.Name : write.Name,
                later,
                readFirst ? write.Name : read.Name,
                earlier
            );
            Mark(earlier);
            EmitRequest(!readFirst);
            Mark(later);
            EmitRequest(readFirst);
            Mark(fallback);
            EmitFrameAllocation(3, 2, 4);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.EmitConstant(message.Value, 0);
            EmitBranchCall(warn, location);
            EmitOwnedRecordHeap(wrap.Words + 4, 0);
            wrap.Emit();
            EmitStateReply(
                rejected.Value,
                2,
                0,
                false
            );

            return true;

            void EmitRequest(bool projection)
            {
                if (projection)
                {
                    owner.EmitRecordTest(
                        fallback,
                        XRegisterTag,
                        2,
                        simple.Tag,
                        simple.Width
                    );
                    EmitOwnedRecordHeap(4, 3);
                    owner.EmitTuplePart(2, 1, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(response.Value);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(Return);

                    return;
                }

                owner.EmitRecordTest(
                    fallback,
                    XRegisterTag,
                    2,
                    nested.Tag,
                    nested.Width
                );
                owner.EmitTuplePart(2, 1, 3);
                owner.EmitRecordTest(
                    fallback,
                    XRegisterTag,
                    3,
                    child,
                    2
                );
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(2, 0);
                owner.EmitTuplePart(3, 1, 0);
                EmitBranchCall(effect, location);
                EmitOwnedRecordHeap(5, 0);
                EmitStateEnvelope(
                    [changed.Value, left.Value, right.Value],
                    YRegisterTag,
                    0,
                    1
                );
            }
        }

        private bool TryEmitTaggedStateSignals(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable id, Pattern.Variable detail] }, var input],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } check } decision
                },
                {
                    Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom same }, Pattern.Variable tested, Pattern.Variable ignored] },
                        Pattern.Variable state],
                    Guard: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.IsPort,
                        Arguments: [Expr.Variable subject]
                    } guard,
                    Body: Expr.Tuple { Items: [Expr.Literal accepted, Expr.Variable untouched] }
                },
                {
                    Guard: null,
                    Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom again }, Pattern.Variable key, Pattern.Variable payload] },
                        Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            Arguments: [Expr.Literal format, Expr.List { Tail: null, Items: [Expr.Variable a, Expr.Variable b] }]
                        } warn,
                            Expr.Tuple { Items: [Expr.Literal handled, Expr.Variable preserved] }]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable message, Pattern.Variable current],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            Arguments: [Expr.Literal otherFormat, Expr.List { Tail: null, Items: [Expr.Variable item] }]
                        } fallback,
                            Expr.Tuple { Items: [Expr.Literal otherwise, Expr.Variable unchanged] }]
                    }
                }]
                || !tag.Equals(same) || !tag.Equals(again)
                || ReadStateHead(input) is not
                {
                    Fields: [_, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom nested }, Pattern.Variable value] }]
                } record
                || !DistinctBindings(
                    id,
                    detail,
                    record.Alias,
                    value
                ) || first.Name != id.Name || second.Name != value.Name
                || !DistinctBindings(tested, state) || ignored.Name == tested.Name || ignored.Name == state.Name
                || !owner.ResolvesErlangBif(guard) || subject.Name != tested.Name || untouched.Name != state.Name
                || !DistinctBindings(key, payload, saved) || a.Name != key.Name || b.Name != payload.Name || preserved.Name != saved.Name
                || !DistinctBindings(message, current) || item.Name != message.Name || unchanged.Name != current.Name
                || !TryResolveOrdinaryCallTarget(check, out _) || !TryResolveOrdinaryCallTarget(warn, out _)
                || !TryResolveOrdinaryCallTarget(fallback, out _) || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Tuple { Items: [Expr.Literal negative, Expr.Variable original] } || original.Name != record.Alias.Name
                || yes is not Expr.Sequence
                {
                    Items: [
                        Expr.Call
                    {
                        Arguments: [Expr.Literal description, Expr.List { Tail: null, Items: [Expr.Variable origin, Expr.Variable reason] }]
                    } log,
                        Expr.Tuple
                    {
                        Items: [
                                Expr.Literal positive,
                                Expr.Tuple { Items: [Expr.Literal failure, Expr.Variable source, Expr.Variable error] },
                                Expr.Variable retained]
                    }]
                }
                || !TryResolveOrdinaryCallTarget(log, out _) || origin.Name != id.Name || reason.Name != detail.Name
                || source.Name != id.Name || error.Name != detail.Name || retained.Name != record.Alias.Name)
            {
                return false;
            }

            int matched = Label();
            int rejected = Label();
            int testPort = Label();
            int unexpected = Label();
            int other = Label();
            int badCase = Label();
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                0,
                tag,
                3
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitRecordTest(
                testPort,
                XRegisterTag,
                1,
                record.Tag,
                record.Width
            );
            owner.EmitTuplePart(1, 1, 3);
            owner.EmitRecordTest(
                testPort,
                XRegisterTag,
                3,
                nested,
                2
            );
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(3, 1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(check, location);
            // A remote predicate may return an arbitrary term. Preserve the original case_clause failure.
            owner.EmitAtomSelection(
                0,
                badCase,
                ErlangBooleanAtoms.False,
                rejected,
                ErlangBooleanAtoms.True,
                matched
            );
            Mark(matched);
            EmitOwnedRecordHeap(4, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            owner.EmitConstant(description.Value, 0);
            EmitBranchCall(log, at);
            EmitOwnedRecordHeap(8, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(failure.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(positive.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(3);

            Mark(rejected);
            EmitOwnedRecordHeap(3, 0);
            EmitStateEnvelope(
                [negative.Value],
                YRegisterTag,
                2,
                3
            );
            Mark(testPort);
            owner.Op(IsPort, LabelTag, unexpected);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(3, 2);
            EmitStateEnvelope(
                [accepted.Value],
                XRegisterTag,
                1,
                null
            );
            Mark(unexpected);
            EmitFrameAllocation(3, 1, 4);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 1);
            owner.EmitConstant(format.Value, 0);
            EmitBranchCall(warn, location);
            EmitOwnedRecordHeap(3, 0);
            EmitStateEnvelope(
                [handled.Value],
                YRegisterTag,
                0,
                1
            );
            Mark(other);
            EmitFrameAllocation(2, 1, 2);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(otherFormat.Value, 0);
            EmitBranchCall(fallback, location);
            EmitOwnedRecordHeap(3, 0);
            EmitStateEnvelope(
                [otherwise.Value],
                YRegisterTag,
                0,
                1
            );
            Mark(badCase);
            EmitCaseEnd(at);

            return true;
        }

        private bool TryEmitRecordArithmeticPaths(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitComputedRecordPair(function, failure) || TryEmitProvenRecordChoice(function, failure);
        }

        private bool TryEmitComputedRecordPair(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable calculated,
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } compute
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable adjusted,
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable operand] } adjust
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable updated,
                            Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable source,
                                Fields: [{ Value: Expr.Variable earlier } first, { Value: Expr.Variable later } second]
                            } update
                        },
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable result] } finish]
                    }
                },
                {
                    Guard: { } guard, Patterns: [Pattern.Tuple { Items: [Pattern.Variable unwrapped, Pattern.Literal { Value: Atom marker }] }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur
                }]
                || !TryReadPatternAlias(alias, out var record, out var shape) || shape is not Pattern.Tuple tuple
                || !ReadRecordColumns(tuple, out Atom tag, out var fields) || fields.Length != compute.Arguments.Count + 1
                || fields.Any(field => field.Value is not Erlang.Pattern.Variable)
                || !DistinctBindings([record, calculated, adjusted, updated, .. fields.Select(field => (Pattern.Variable)field.Value)])
                || !DistinctBindings(unwrapped) || next.Name != unwrapped.Name || recur.Function != function.Name
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable checkedInput } check
                || checkedInput.Name != unwrapped.Name || !tag.Equals(check.Name) || check.Arity != tuple.Items.Count
                || update.Name != tag.Name || update.Arity != tuple.Items.Count || record.Name != source.Name
                || first.Index != fields[0].Index || second.Index != fields[^1].Index || ((Pattern.Variable)fields[^1].Value).Name != operand.Name
                || earlier.Name != calculated.Name || later.Name != adjusted.Name || result.Name != updated.Name
                || !entries.TryGetValue((finish.Function, 1), out int tail)
                || !localFunctions.TryGetValue((compute.Function, compute.Arguments.Count), out var arithmetic)
                || !localFunctions.TryGetValue((adjust.Function, 1), out var adjustment)
                || owner.IsDeclaredNative((arithmetic.Name, arithmetic.Arity)) || owner.IsDeclaredNative((adjustment.Name, adjustment.Arity))
                || ReadArithmeticClamp(arithmetic) is not { } clamp || ReadIdentityArithmetic(adjustment) is null)
            {
                return false;
            }

            for (int index = 0; index < compute.Arguments.Count; index++)
            {
                if (compute.Arguments[index] is not Expr.Variable input || input.Name != ((Pattern.Variable)fields[index].Value).Name)
                {
                    return false;
                }
            }

            int main = Label();
            int wrapped = Label();
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                wrapped,
                tuple.Items.Count,
                main,
                failure
            );
            Mark(main);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, tag.Name, failure);

            // The tagged input dominates both the final projection and the update. Keep it in one slot.
            EmitBranchFrame(1, 1);
            owner.EmitTuplePart(0, fields[0].Index, 0);
            for (int index = 1; index < compute.Arguments.Count; index++)
            {
                EmitSavedTuplePart(
                    1,
                    fields[index].Index,
                    XRegisterTag,
                    index
                );
            }

            var at = EmitBranchCall(compute, location);
            EmitSavedTuplePart(
                1,
                fields[^1].Index,
                XRegisterTag,
                1
            );
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(adjust, at);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, update.Arity);
            owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, update.Fields.Count * 2);
            owner.Operand(BeamWire.UnsignedTag, first.Index + 1);
            owner.EmitTypedRegister(
                0,
                NumberTypeBits,
                lower: (long)clamp.Minimum.Value,
                registerTag: YRegisterTag
            );
            owner.Operand(BeamWire.UnsignedTag, second.Index + 1);
            owner.EmitTypedRegister(0, AtomTypeBits | IntegerTypeBits);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, 1, tail), 1, 2);

            Mark(wrapped);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                tuple.Items.Count
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(2, marker.Name, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(recur, location);

            return true;
        }

        private bool TryEmitProvenRecordChoice(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.Clauses is not [
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable a, Expr.Variable initial] } },
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable b, Expr.Tuple { Items: [Expr.Variable nested, Expr.Literal marker] }] } },
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                            Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable tested]
                        } test,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Variable checkedValue, Right: Expr.Literal { Value: Integer threshold }
                        }
                    },
                    Body: Expr.Tuple { Items: [Expr.Variable c, Expr.Variable unchanged] }
                },
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable d, Expr.Literal fallback] } }]
                || !owner.ResolvesErlangBif(test) || threshold.Value < long.MinValue || threshold.Value >= long.MaxValue)
            {
                return false;
            }

            var heads = new List<(Atom Name, int Width, int Projection, int Selector, Pattern Key)>();
            string[] fields = [a.Name, b.Name, c.Name, d.Name];
            string[] aliases = [initial.Name, nested.Name, unchanged.Name];
            for (int index = 0; index < function.Clauses.Count; index++)
            {
                if (function.Clauses[index].Patterns is not [AliasPattern alias]
                    || !TryReadPatternAlias(alias, out var record, out var pattern) || pattern is not Pattern.Tuple tuple
                    || !ReadRecordColumns(tuple, out var tag, out var columns)
                    || columns is not [(var projection, Pattern.Variable field), (var selector, var key)]
                    || !DistinctBindings(record, field) || field.Name != fields[index]
                    || index < aliases.Length && record.Name != aliases[index]
                    || key is Pattern.Variable variable && !DistinctBindings(record, field, variable))
                {
                    return false;
                }

                heads.Add((tag, tuple.Items.Count, projection, selector, key));
            }

            var common = heads[0];
            if (heads.Any(head => !common.Name.Equals(head.Name) || head.Width != common.Width
                || head.Projection != common.Projection || head.Selector != common.Selector)
                || heads[0].Key is not Pattern.Literal { Value: Atom direct }
                || heads[1].Key is not Pattern.Literal { Value: Atom wrapped }
                || direct.Equals(wrapped)
                || heads[2].Key is not Pattern.Variable count || count.Name != tested.Name || count.Name != checkedValue.Name
                || heads[3].Key is not Pattern.Literal { Value: Integer exact } || exact.Value > threshold.Value
                || !HasGuardedRecordCallers(function, common.Name, common.Width))
            {
                return false;
            }

            int wrap = Label();
            int numeric = Label();
            int shared = Label();
            int literal = Label();
            owner.EmitTuplePart(0, common.Projection, 1);
            owner.EmitTuplePart(0, common.Selector, 2);
            EmitAtomMatrixSelection(
                2,
                numeric,
                new[] { (Key: direct, Target: shared), (Key: wrapped, Target: wrap) }
                    .OrderBy(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(wrap);
            EmitOwnedRecordHeap(6, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            EmitPairReturn(null);

            Mark(numeric);
            owner.Op(IsInteger, LabelTag, literal);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsGreaterOrEqual, LabelTag, literal);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(Term.I((long)threshold.Value + 1));
            Mark(shared);
            EmitOwnedRecordHeap(3, 2);
            EmitPairReturn(null);

            Mark(literal);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(exact);
            EmitOwnedRecordHeap(3, 2);
            EmitPairReturn(fallback.Value);

            return true;

            void EmitPairReturn(Term? replacement)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                if (replacement is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(replacement);
                }

                owner.instructions.WriteByte(Return);
            }
        }

        private bool HasGuardedRecordCallers(FunctionDefinition function, Atom tag, int width)
        {
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(signature) || sites.Indirect.Contains(signature)
                || !sites.Direct.TryGetValue(signature, out var calls) || calls.Count == 0)
            {
                return false;
            }

            foreach (var site in calls)
            {
                if (site.InNestedScope)
                {
                    return false;
                }

                Expr argument = site.Call.Arguments[0];
                if (argument is Expr.Variable variable)
                {
                    if (site.Clause.Guard is { } guard
                        && owner.ReadRecordTest(guard) is { Value: Expr.Variable tested } check
                        && tested.Name == variable.Name && check.Name.Equals(tag) && check.Arity == width)
                    {
                        continue;
                    }

                    if (FindPriorAtomBinding(site, variable.Name) is not { } binding)
                    {
                        return false;
                    }

                    argument = binding;
                }

                // Only normal returns of an actual record construction or checked update supply this edge.
                if (argument is Expr.RecordConstruction record && record.Definition.Name == tag.Name
                    && record.Definition.Fields.Count + 1 == width)
                {
                    continue;
                }

                if (argument is not Expr.RecordUpdate update || update.Name != tag.Name || update.Arity != width)
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryEmitSharedPatternResults(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitCheckedPrefixRetry(function, failure)
                || TryEmitSharedRecordHead(function, failure)
                || TryEmitClosedRecordListUpdate(function, failure)
                || TryEmitClosedBooleanTupleResult(function);
        }

        private bool TryEmitCheckedPrefixRetry(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var absent },
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Literal delimiter], Tail: Pattern.Variable rest }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.List { Items.Count: > 0, Tail: Pattern.Variable suffix } prefix],
                            Body: var success
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable otherwise],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable retry] } recur
                        }]
                    }
                },
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable skipped], Tail: Pattern.Variable tail }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } advance
                }]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(absent, out var empty)
                || !TryFoldSourceConstant(success, out var result)
                || rest.Name == VariableScopeNames.Wildcard || rest.Name != selector.Name || rest.Name != retry.Name
                || suffix.Name == rest.Name || otherwise.Name == rest.Name
                || skipped.Name == tail.Name || tail.Name == VariableScopeNames.Wildcard || next.Name != tail.Name
                || prefix.Items.Any(item => item is not Erlang.Pattern.Literal)
                || recur.Function != function.Name || advance.Function != function.Name
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            // X0 is the retry argument. Prefix tests can consume X2, but no
            // failed comparison may skip an additional input element.
            int resume = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            CompareHead(delimiter.Value);
            int source = 0;
            for (int i = 0; i < prefix.Items.Count; i++)
            {
                owner.EmitNonemptyList(source, resume);
                if (i == prefix.Items.Count - 1)
                {
                    owner.Op(GetHead, XRegisterTag, source);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.EmitListParts(
                        source,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    source = 2;
                }

                CompareHead(((Pattern.Literal)prefix.Items[i]).Value);
            }

            owner.EmitLiteralReturn(result);
            Mark(resume);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, null);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(empty);

            return true;

            void CompareHead(Term literal)
            {
                owner.Op(ExactEqualTest, LabelTag, resume);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(literal);
            }
        }

        private bool TryEmitSharedRecordHead(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple first], Tail: Pattern.Variable unused }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input] } select,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal test], Body: var accepted },
                        { Guard: null, Patterns: [Pattern.Variable fallback], Body: var rejected }]
                    }
                },
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple second], Tail: Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [var constant, Expr.List { Items: [Expr.Variable supplied], Tail: null }] } effect,
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur]
                    }
                }]
                || !ReadRecordColumns(first, out var tag, out var columns)
                || columns is not [(var keyIndex, Pattern.Literal key), (var valueIndex, Pattern.Variable value)]
                || !ReadRecordColumns(second, out var same, out var others)
                || others is not [(var observed, Pattern.Variable other)] || observed != keyIndex
                || first.Items.Count != second.Items.Count || !tag.Equals(same)
                || value.Name == unused.Name || input.Name != value.Name || fallback.Name == unused.Name && !IsWildcard(fallback)
                || fallback.Name == value.Name || !DistinctBindings(other, rest) || supplied.Name != other.Name
                || next.Name != rest.Name || recur.Function != function.Name || !entries.TryGetValue((function.Name, 1), out int entry)
                || !TryResolveOrdinaryCallTarget(select, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(constant, out var argument)
                || !TryFoldSourceConstant(accepted, out var yes) || !TryFoldSourceConstant(rejected, out var no))
            {
                return false;
            }

            int alternative = Label();
            int skip = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                first.Items.Count
            );
            owner.EmitTuplePart(1, keyIndex, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, valueIndex, 0);
            EmitBranchCall(select, location);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(test.Value);
            owner.EmitConstant(yes, 0);
            owner.EmitFrameReturn();
            Mark(alternative);
            owner.EmitConstant(no, 0);
            owner.EmitFrameReturn();

            // Only the mismatching key reaches the effect. The list shape,
            // tuple tag and key have already been established above.
            Mark(skip);
            EmitFrameAllocation(3, 1, ConsHeapWords);
            SaveOutgoingX(2, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(argument, 0);
            EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, 1);

            return true;
        }

        private bool TryEmitClosedRecordListUpdate(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom unchanged }, Pattern.Variable list],
                    Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [
                        Pattern.Variable mode,
                        Pattern.List { Items: [AliasPattern head], Tail: Pattern.Variable rest }],
                    Body: Expr.List
                    {
                        Items: [Expr.RecordUpdate { Value: Expr.Variable source, Fields.Count: >= 2 } update],
                        Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable forwarded, Expr.Variable next]
                        } recur
                    }
                },
                { Guard: null, Patterns: [Pattern.Variable _, var nil], Body: var absent }]
                || list.Name == VariableScopeNames.Wildcard || list.Name != returned.Name
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(absent, out var end)
                || !TryReadPatternAlias(head, out var record, out var shape)
                || shape is not Pattern.Tuple tuple || !ReadRecordColumns(tuple, out var tag, out var columns)
                || columns is not [(var testIndex, Pattern.Literal test), (var fieldIndex, Pattern.Variable field)]
                || !DistinctBindings(
                    mode,
                    record,
                    rest,
                    field
                ) || source.Name != record.Name
                || forwarded.Name != mode.Name || next.Name != rest.Name || recur.Function != function.Name
                || update.Arity != tuple.Items.Count || update.Name != tag.Name
                || update.Fields.Select(item => item.Index).Distinct().Count() != update.Fields.Count
                || ReadAlternativeMode(function, recur, unchanged) is not { } selected)
            {
                return false;
            }

            var changes = new List<(int Index, int Tag, int Source, Term? Literal)>();
            bool projected = false;
            foreach (var change in update.Fields.OrderBy(item => item.Index))
            {
                if (change.Value is Expr.Variable input && input.Name == field.Name)
                {
                    changes.Add((change.Index, XRegisterTag, 1, null));
                    projected = true;
                }
                else if (TryFoldSourceConstant(change.Value, out var literal))
                {
                    changes.Add((change.Index, 0, 0, literal));
                }
                else
                {
                    return false;
                }
            }

            if (!projected)
            {
                return false;
            }

            int transform = Label();
            int empty = Label();
            int restore = Label();
            owner.Op(ExactEqualTest, LabelTag, transform);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(unchanged);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            // The other mode is a singleton. Reuse X0 for the record, but
            // preserve X1 until all tests that can raise function_clause pass.
            Mark(transform);
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                restore,
                XRegisterTag,
                0,
                tag,
                update.Arity
            );
            owner.EmitTuplePart(0, testIndex, 3);
            owner.Op(ExactEqualTest, LabelTag, restore);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(test.Value);
            EmitFrameAllocation(3, 1, update.Arity + 1);
            EmitFrameInitialization(0, 1);
            owner.EmitTuplePart(0, fieldIndex, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                0,
                0,
                changes.ToArray(),
                targetTag: YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(selected, 0);
            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, restore);
            owner.EmitLiteralReturn(end);
            Mark(restore);
            owner.EmitConstant(selected, 0);
            JumpTo(failure);

            return true;
        }

        private Atom? ReadAlternativeMode(FunctionDefinition function, Expr.Call recur, Atom unchanged)
        {
            var values = new HashSet<Atom>();
            if (!HasOnlyLocalCalls(function, function.Arity, (_, call) =>
                ReferenceEquals(call, recur) || CollectModes(call.Arguments[0]))
                || values.Count != 2 || !values.Remove(unchanged))
            {
                return null;
            }

            return values.Single();

            bool CollectModes(Expr input)
            {
                if (input is not Expr.Call { Module: null, DynamicRemote: false } producer)
                {
                    return CollectReturnedAtoms(input, values);
                }

                var signature = (producer.Function, producer.Arguments.Count);
                if (!localFunctions.TryGetValue(signature, out var definition) || owner.IsDeclaredNative(signature)
                    || definition.IsInlineFailure)
                {
                    return false;
                }

                // Tail recursion contributes no new result values. All other
                // normal exits must independently provide finite atom sets.
                foreach (var clause in definition.Clauses)
                {
                    var body = clause.Body;
                    if (body is Expr.Sequence { Items.Count: > 0 } sequence)
                    {
                        body = sequence.Items[^1];
                    }

                    if (body is Expr.Call { Module: null, DynamicRemote: false } loop
                        && (loop.Function, loop.Arguments.Count) == signature)
                    {
                        continue;
                    }

                    if (!CollectReturnedAtoms(body, values))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private bool TryEmitClosedBooleanTupleResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } read,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } },
                                Pattern.Variable a, Pattern.Variable b]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable left, Expr.Variable right, Expr.Variable data]
                            } tail
                        },
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Pattern.Variable c, Pattern.Variable d]
                            }],
                            Body: Expr.List
                            {
                                Items: [
                                    Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } build,
                                    Expr.Variable saved],
                                Tail: null
                            }
                        }]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(a, b) || !DistinctBindings(c, d)
                || a.Name != left.Name || b.Name != right.Name || c.Name != first.Name || d.Name != second.Name
                || saved.Name != data.Name || saved.Name == VariableScopeNames.Wildcard
                || !TryResolveOrdinaryCallTarget(tail, out _) || !TryResolveOrdinaryCallTarget(build, out _))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(input => input.Name).ToArray();
            int slot = Array.IndexOf(parameters, saved.Name);
            if (slot < 0 || parameters.Contains(a.Name) || parameters.Contains(b.Name)
                || parameters.Contains(c.Name) || parameters.Contains(d.Name)
                || ReadEntryCall(read, parameters) is not { Module: null } producer
                || !ReturnsBooleanTriple(read))
            {
                return false;
            }

            // All normal exits of the local producer return the same shape.
            // The final projection kills X0, leaving X1 for the boolean test.
            int alternative = Label();
            EmitFrameAllocation(Math.Max(slot + 1, EntryCallLiveCount(producer, parameters)), 1);
            SaveOutgoingX(slot, 0);
            EmitEntryCall(producer);
            var at = CallLocation(read, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            PassFields();
            EmitBranchCall(build, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.EmitFrameReturn(1);
            Mark(alternative);
            PassFields();
            ReloadOutgoingY(0, 2);
            EmitBranchTail(tail, 1, at);

            return true;

            void PassFields()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
            }
        }

        private bool ReturnsBooleanTriple(Expr.Call read)
        {
            var signature = (read.Function, read.Arguments.Count);
            if (!localFunctions.TryGetValue(signature, out var definition)
                || owner.IsDeclaredNative(signature) || definition.IsInlineFailure)
            {
                return false;
            }

            bool hasExit = false;
            foreach (var branch in definition.Clauses)
            {
                var body = branch.Body;
                if (body is Expr.Sequence { Items.Count: > 0 } sequence)
                {
                    body = sequence.Items[^1];
                }

                if (body is Expr.Call { Module: null, DynamicRemote: false } self
                    && (self.Function, self.Arguments.Count) == signature)
                {
                    continue;
                }

                if (body is not Expr.Tuple { Items: [var flag, _, _] }
                    || !IsBooleanResult(flag) && !IsExhaustiveLocalBooleanSelector(flag))
                {
                    return false;
                }

                hasExit = true;
            }

            return hasExit;
        }

        private bool TryEmitOwnedRecordChoice(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || !entries.TryGetValue(signature, out int entry)
                || function.Clauses is not [var readClause, var constantClause, var callbackClause]
                || ReadOwnedRecordTail(function.Name, readClause) is not { } checkedTail
                || ReadOwnedRecordTail(function.Name, constantClause) is not { } directTail
                || checkedTail.Read is not { } read || directTail.Read is not null
                || checkedTail.Tag.Name == directTail.Tag.Name
                || checkedTail.Update.Name != directTail.Update.Name || checkedTail.Update.Arity != directTail.Update.Arity
                || checkedTail.Update.Fields[0].Index != directTail.Update.Fields[0].Index
                || ReadOwnedRecordCallback(callbackClause, directTail.Update) is not { } callback
                || !ProveOwnedRecordInput(function, checkedTail, directTail))
            {
                return false;
            }

            int directLabel = Label();
            int readLabel = Label();
            int callbackLabel = Label();
            int retainLabel = Label();
            int recordFailure = Label();
            int matchFailure = Label();

            owner.EmitTupleCheck(0, 2, callbackLabel);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            bool readFirst = TermOrder.Compare(checkedTail.Tag, directTail.Tag, exact: true) < 0;
            if (readFirst)
            {
                owner.EmitAtomSelection(
                    2,
                    callbackLabel,
                    checkedTail.Tag.Name,
                    readLabel,
                    directTail.Tag.Name,
                    directLabel
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    2,
                    callbackLabel,
                    directTail.Tag.Name,
                    directLabel,
                    checkedTail.Tag.Name,
                    readLabel
                );
            }

            int arity = checkedTail.Update.Arity;
            int field = checkedTail.Update.Fields[0].Index;
            Mark(directLabel);
            EmitOwnedRecordHeap(arity + 1, 4);
            EmitOwnedRecordUpdate(
                arity,
                XRegisterTag,
                1,
                1,
                [(field, XRegisterTag, 3, null)]
            );
            owner.EmitConstant(directTail.Constant!, 0);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);

            Mark(readLabel);
            EmitFrameAllocation(4, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(read.Call, location);
            Call(read.Call.Module, read.Call.Function, 1);
            EmitDetailRecordTest(
                0,
                2,
                read.Tag,
                matchFailure
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                read.Member.Arity,
                Term.A(read.Member.Name),
                recordFailure
            );
            EmitOwnedRecordHeap(arity + 4, 1);
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                1,
                1,
                [(field, YRegisterTag, 0, null)]
            );
            owner.EmitTuplePart(0, read.Member.Index, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(read.ResultTag.Name)), (XRegisterTag, 0));
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 2);

            Mark(callbackLabel);
            EmitFrameAllocation(2, 2);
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
            owner.EmitTuplePart(1, field, 1);
            owner.EmitTuplePart(
                0,
                callback.ModuleIndex,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                callback.FunctionIndex,
                2,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                callback.ValueIndex,
                3,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.EmitCallLine(callback.Call, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            owner.Op(ExactEqualTest, LabelTag, retainLabel);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(callback.Key);
            EmitOwnedRecordHeap(arity + 1, 0);
            owner.EmitTuplePart(
                0,
                callback.ResetIndex,
                0,
                YRegisterTag
            );
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                0,
                0,
                [(field, 0, 0, callback.ResetFile), (callback.ValueIndex, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(2);

            Mark(retainLabel);
            EmitOwnedRecordHeap(arity + 1, 1);
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                0,
                0,
                [(callback.ValueIndex, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(2);

            Mark(recordFailure);
            owner.EmitLine(read.Member.SourceLine == 0 ? location : new(read.Member.PreprocessorFile, read.Member.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);
            Mark(matchFailure);
            owner.EmitLine(CallLocation(read.Call, location));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private static OwnedRecordTail? ReadOwnedRecordTail(string function, Clause clause)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable payload] }, Pattern.Variable state]
                }
                || !DistinctBindings(payload, state))
            {
                return null;
            }

            Expr.Call? read = null;
            Pattern.Variable? saved = null;
            Atom? readTag = null;
            Expr body = clause.Body;
            if (body is Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom matchTag }, Pattern.Variable binding] },
                        Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable input] } call
                    },
                        var tail
                    ]
                }
                && input.Name == payload.Name && DistinctBindings(payload, state, binding))
            {
                read = call;
                saved = binding;
                readTag = matchTag;
                body = tail;
            }

            if (body is not Expr.Call
                {
                    Module: null,
                    DynamicRemote: false,
                    Arguments: [var key, Expr.RecordUpdate { Value: Expr.Variable source, Fields: [var field] } update]
                } recur
                || recur.Function != function || source.Name != state.Name
                || field.Value is not Expr.Variable replacement || replacement.Name != payload.Name
                || update.Arity >= RecordUpdateArityLimit)
            {
                return null;
            }

            if (read is null && AttributeLiteral.TryNormalizeConstant(key, out Term literal))
            {
                return new(
                    tag,
                    recur,
                    update,
                    literal,
                    null
                );
            }

            if (read is null || key is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom resultTag }, Expr.RecordAccess { Value: Expr.Variable record } member]
                }
                || record.Name != saved!.Name)
            {
                return null;
            }

            return new(
                tag,
                recur,
                update,
                null,
                new(
                    read,
                    readTag!,
                    member,
                    resultTag
                )
            );
        }

        private static OwnedRecordCallback? ReadOwnedRecordCallback(Clause clause, Expr.RecordUpdate state)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable eventArg, AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable newValue,
                            Value: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments:
                                    [
                                        Expr.Variable module, Expr.Variable function,
                                        Expr.List { Items: [Expr.Variable value, Expr.Variable file, Expr.Variable input], Tail: null }
                                    ]
                            } call
                        },
                            Expr.Case
                        {
                            Value: Expr.Variable key,
                            Clauses:
                                [
                                { Guard: null, Patterns: [var resetPattern], Body: Expr.RecordUpdate reset },
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                    Body: Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable retained,
                                        Fields: [var retainField]
                                    } retain
                                }
                                ]
                        }
                        ]
                    }
                }
                || !TryReadPatternAlias(alias, out var saved, out var pattern)
                || pattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tag.Name != state.Name || tuple.Items.Count != state.Arity
                || !DistinctBindings(saved, eventArg, newValue)
                || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Skip(1).Cast<Pattern.Variable>()
                    .Where(variable => variable.Name != VariableScopeNames.Wildcard)
                    .Concat([saved, eventArg, newValue]).ToArray())
                || input.Name != eventArg.Name || key.Name != eventArg.Name
                || reset.Value is not Expr.Variable resetSource || resetSource.Name != saved.Name || retained.Name != saved.Name
                || reset.Name != state.Name || reset.Arity != state.Arity || retain.Name != state.Name || retain.Arity != state.Arity
                || reset.Fields.Count != 2 || retainField.Value is not Expr.Variable result || result.Name != newValue.Name
                || resetPattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom resetTag }, Pattern.Literal { Value: Integer resetCode }] })
            {
                return null;
            }

            int fileIndex = FindField(file);
            int moduleIndex = FindField(module);
            int functionIndex = FindField(function);
            int valueIndex = FindField(value);
            var resetFile = reset.Fields.SingleOrDefault(field => field.Index == fileIndex);
            var resetValue = reset.Fields.SingleOrDefault(field => field.Index == valueIndex);
            if (fileIndex != state.Fields[0].Index || moduleIndex <= fileIndex || functionIndex <= moduleIndex
                || valueIndex <= functionIndex || retainField.Index != valueIndex
                || resetFile is null || resetValue?.Value is not Expr.Variable resetBinding
                || !AttributeLiteral.TryNormalizeConstant(resetFile.Value, out Term resetTerm)
                || FindField(resetBinding) is not (>= 1 and var resetIndex) || resetIndex == valueIndex
                || resetIndex == fileIndex || resetIndex == moduleIndex || resetIndex == functionIndex)
            {
                return null;
            }

            return new(
                call,
                new TupleTerm([resetTag, resetCode]),
                moduleIndex,
                functionIndex,
                valueIndex,
                resetIndex,
                resetTerm
            );

            int FindField(Expr.Variable binding) => Array.FindIndex(tuple.Items.ToArray(),
                item => item is Pattern.Variable variable && variable.Name == binding.Name);
        }

        private bool ProveOwnedRecordInput(FunctionDefinition function, OwnedRecordTail first, OwnedRecordTail second)
        {
            var signature = (function.Name, function.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature))
            {
                return false;
            }

            var witnesses = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance) { first.Call, second.Call };
            bool seeded = false;
            foreach (var caller in localFunctions.Values)
            {
                foreach (var expression in OwnedRecordExpressions(caller))
                {
                    if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                    {
                        return false;
                    }

                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || (call.Function, call.Arguments.Count) != signature || witnesses.Contains(call))
                    {
                        continue;
                    }

                    if (!CreatesOwnedRecord(call.Arguments[1], first.Update)
                        && !ReadOwnedRecordReceive(caller, call, first.Update))
                    {
                        return false;
                    }

                    seeded = true;
                }
            }

            return seeded;
        }

        private bool ReadOwnedRecordReceive(FunctionDefinition caller, Expr.Call step, Expr.RecordUpdate state)
        {
            var signature = (caller.Name, caller.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || caller.Clauses is not
                [
                    {
                        Guard: null, Patterns: [Pattern.Variable initial], Body: Expr.Receive
                        {
                            Clauses:
                            [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable payload] }],
                                Body: Expr.Sequence
                                {
                                    Items:
                                        [
                                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call actualStep },
                                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur
                                        ]
                                }
                            },
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom }] }
                            ],
                            Timeout: null,
                            After: null
                        }
                    }
                ]
                || !DistinctBindings(initial, payload, result) || recur.Function != caller.Name || next.Name != result.Name
                || !ReferenceEquals(step, actualStep)
                || step.Arguments[1] is not Expr.Variable carried || carried.Name != initial.Name)
            {
                return false;
            }

            bool seeded = false;
            foreach (var expression in localFunctions.Values.SelectMany(OwnedRecordExpressions))
            {
                if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                {
                    return false;
                }

                if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                    || (call.Function, call.Arguments.Count) != signature || ReferenceEquals(call, recur))
                {
                    continue;
                }

                if (!CreatesOwnedRecord(call.Arguments[0], state))
                {
                    return false;
                }

                seeded = true;
            }

            return seeded;
        }

        private static IEnumerable<Expr> OwnedRecordExpressions(FunctionDefinition source) =>
            LocalFunctionEntries.ClauseExpressions(source.Clauses).SelectMany(LocalFunctionEntries.Walk);

        private bool CreatesOwnedRecord(Expr value, Expr.RecordUpdate state)
        {
            if (value is Expr.Call { Module: null, DynamicRemote: false } call
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                && !owner.IsDeclaredNative((call.Function, call.Arguments.Count)))
            {
                return target.Clauses.Count != 0 && target.Clauses.All(clause => IsStateConstruction(clause.Body));
            }

            return IsStateConstruction(value);

            bool IsStateConstruction(Expr expr) => expr is Expr.RecordConstruction record
                && record.Definition.Name == state.Name && record.Definition.Fields.Count + 1 == state.Arity;
        }

        private void EmitOwnedRecordHeap(int words, int live)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, words);
            owner.Operand(BeamWire.UnsignedTag, live);
        }

        private void EmitOwnedRecordUpdate(
            int arity,
            int tag,
            int source,
            int target,
            (int Index, int Tag, int Source, Term? Literal)[] fields,
            int targetTag = XRegisterTag,
            bool unique = false,
            int operandType = 0,
            bool forceCopy = false,
            int? operandUnit = null,
            IReadOnlyDictionary<int, (int Type, long? Lower)>? fieldTypes = null
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(unique ? UniqueRecordUpdateHint : !forceCopy && fields.Length == 1 ? "reuse" : "copy"));
            owner.Operand(BeamWire.UnsignedTag, arity);
            owner.EmitTypedRegister(source, TupleTypeBits, registerTag: tag);
            owner.Operand(targetTag, target);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            foreach (var field in fields)
            {
                owner.Operand(BeamWire.UnsignedTag, field.Index + 1);
                if (field.Literal is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else if (fieldTypes is not null && fieldTypes.TryGetValue(field.Index, out var fact))
                {
                    owner.EmitTypedRegister(
                        field.Source,
                        fact.Type,
                        lower: fact.Lower,
                        registerTag: field.Tag
                    );
                }
                else if (operandType != 0)
                {
                    owner.EmitTypedRegister(
                        field.Source,
                        operandType,
                        registerTag: field.Tag,
                        unit: operandUnit
                    );
                }
                else
                {
                    owner.Operand(field.Tag, field.Source);
                }
            }
        }

        private sealed record OwnedRecordTail(
            Atom Tag,
            Expr.Call Call,
            Expr.RecordUpdate Update,
            Term? Constant,
            OwnedRecordRead? Read
        );

        private sealed record OwnedRecordRead(
            Expr.Call Call,
            Atom Tag,
            Expr.RecordAccess Member,
            Atom ResultTag
        );

        private sealed record OwnedRecordCallback(
            Expr.Call Call,
            Term Key,
            int ModuleIndex,
            int FunctionIndex,
            int ValueIndex,
            int ResetIndex,
            Term ResetFile
        );
    }
}
