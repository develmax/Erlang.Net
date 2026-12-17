using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReceiveState(
            string Alias,
            Atom Tag,
            string Parent,
            string Reference,
            string Context,
            string Index
        )
        {
            internal bool Fresh(params Pattern.Variable[] variables) => DistinctBindings(variables)
                && variables.All(v => v.Name != Alias && v.Name != Parent && v.Name != Reference
                    && v.Name != Context && v.Name != Index);
        }

        private bool HasClosedReceiveState(FunctionDefinition function, ReceiveState state)
        {
            if (function.Clauses is not [{ Body: Expr.Receive { Clauses: var arms } }])
            {
                return false;
            }

            bool initialized = false;

            return HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (ReferenceEquals(caller, function))
                {
                    // Equal spelling in an inner fun or comprehension is not
                    // evidence that the argument denotes the original packet.
                    return call.Arguments is [Expr.Variable v] && v.Name == state.Alias
                        && arms.Any(arm => arm.Body is Expr.Sequence { Items: [.., var tail] } && ReferenceEquals(tail, call));
                }

                if (caller.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable parent, Pattern.Variable data],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Variable token, Value: Expr.Call
                                {
                                    DynamicRemote: false,
                                    Function: AutoImportNames.Monitor, Arguments: [_, Expr.Variable source]
                                } monitor
                            },
                        Expr.Call { Arguments: [var construction] } seed]
                        }
                    }]
                    || !ReferenceEquals(seed, call) || !DistinctBindings(parent, data, token)
                    || !owner.ResolvesErlangBif(monitor) || source.Name != parent.Name
                    || ReadProjectionFields(construction) is not [Expr.Literal tag, Expr.Variable pid, Expr.Variable reference, _, _]
                    || !state.Tag.Equals(tag.Value) || pid.Name != parent.Name || reference.Name != token.Name
                    || owner.IsDeclaredNative((caller.Name, 2)))
                {
                    return false;
                }

                initialized = true;

                return HasOnlyLocalCalls(
                    caller,
                    2,
                    (origin, site) => origin.Clauses.Any(row =>
                    row is
                    {
                        Guard: null, Body: Expr.Sequence
                        {
                            Items: [
                        _, Expr.Match
                            {
                                Pattern: Pattern.Variable current,
                                Value: Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self
                            }, _,
                        Expr.Call
                            {
                                Arguments: [_, Expr.Call
                                {
                                    Arguments: [Expr.Fun
                                    {
                                        SelfName: null, Clauses: [
                                            { Guard: null, Patterns: [], Body: Expr.Call { Arguments: [Expr.Variable ownerPid, _] } start }]
                                    }]
                                }]
                            }, _]
                        }
                    }
                    && ReferenceEquals(start, site) && !IsWildcard(current)
                    && current.Name == ownerPid.Name && owner.ResolvesErlangBif(self))
                );
            }
            ) && initialized;
        }

        private sealed record IndexedEdges(
            int Target,
            int Common,
            int Direct,
            int Fetch,
            int Missing,
            int Absent,
            int CommitFailed,
            int WriteFailed,
            int Unmatched,
            int Duplicate
        )
        {
            internal SortedDictionary<int, Action> Failures { get; } = [];
        }

        private sealed record ReceiveActions(
            Atom ExitTag,
            Atom Category,
            Expr.Call Terminate,
            Atom Stop,
            Term Response,
            Expr.Call Return,
            Atom Wide,
            Action<IndexedEdges> EmitWide,
            Atom Short,
            Action<IndexedEdges> EmitShort,
            Atom Persist,
            Action<IndexedEdges> EmitPersist,
            Atom Query,
            Action<IndexedEdges> EmitQuery,
            Atom Insert,
            Action<IndexedEdges> EmitInsert,
            Atom Ensure,
            Action<IndexedEdges> EmitEnsure
        );

        private ReceiveActions? ReadIndexedActions(FunctionDefinition function, ReceiveState state, IReadOnlyList<Clause> arms)
        {
            if (arms.Count != 8 || arms.Any(arm => arm.Guard is not null || arm.Patterns is not [Erlang.Pattern.Tuple]))
            {
                return null;
            }

            var recurring = new List<Clause>();
            Clause? stop = null;
            Clause? exit = null;
            foreach (var arm in arms)
            {
                if (arm.Body is Expr.Sequence
                    {
                        Items: [.., Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable again]
                        } back]
                    } body && back.Function == function.Name && again.Name == state.Alias)
                {
                    recurring.Add(arm with { Body = new Expr.Sequence(body.Items.SkipLast(1).ToArray()) });
                }
                else if (arm.Patterns[0] is Pattern.Tuple { Items.Count: 5 })
                {
                    exit = arm;
                }
                else
                {
                    stop = arm;
                }
            }

            if (recurring.Count != 6 || exit is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                    Pattern.Literal { Value: Atom exited }, Pattern.Variable token, Pattern.Literal { Value: Atom type },
                    Pattern.Variable pid, Pattern.Variable reason]
                    }], Body: Expr.Call { Arguments: [Expr.Variable why] } terminate
                }
                || token.Name != state.Reference || pid.Name != state.Parent || why.Name != reason.Name || !state.Fresh(reason)
                || !TryResolveOrdinaryCallTarget(terminate, out _, allowControlTransfer: true)
                || stop is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable client, Pattern.Literal { Value: Atom close }] }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable receiver, var answer] } done
                }
                || !state.Fresh(client) || client.Name != receiver.Name || !entries.ContainsKey((done.Function, 2))
                || !AttributeLiteral.TryNormalizeConstant(answer, out Term response))
            {
                return null;
            }

            var wide = recurring.Find(arm => arm.Patterns[0] is Pattern.Tuple { Items.Count: 4 });
            var small = recurring.Find(arm => arm.Patterns[0] is Pattern.Tuple { Items.Count: 3 }
                && arm.Body is Expr.Sequence { Items.Count: 2 });
            var persist = recurring.Find(arm => arm.Patterns[0] is Pattern.Tuple { Items.Count: 3 }
                && arm.Body is Expr.Sequence { Items.Count: 4 });
            var query = recurring.Find(arm => arm.Patterns[0] is Pattern.Tuple { Items: [_, Pattern.Tuple { Items.Count: 3 }] }
                && arm.Body is Expr.Sequence { Items.Count: 1 });
            var insert = recurring.Find(arm => arm.Patterns[0] is Pattern.Tuple { Items: [_, Pattern.Tuple { Items.Count: 3 }] }
                && arm.Body is Expr.Sequence { Items.Count: 5 });
            var ensure = recurring.Find(arm => arm.Patterns[0] is Pattern.Tuple { Items: [_, Pattern.Tuple { Items.Count: 4 }] });
            if (ReadIndexedWrite(wide, state, true) is not { } a || ReadIndexedWrite(small, state, false) is not { } b
                || ReadIndexedPersistence(persist, state) is not { } c || ReadIndexedQuery(query, state) is not { } d
                || ReadIndexedInsert(insert, state) is not { } e || ReadIndexedEnsure(ensure, state) is not { } f
                || b.Tag.Equals(c.Tag) || d.Tag.Equals(e.Tag))
            {
                return null;
            }

            return new(
                exited,
                type,
                terminate,
                close,
                response,
                done,
                a.Tag,
                a.Emit,
                b.Tag,
                b.Emit,
                c.Tag,
                c.Emit,
                d.Tag,
                d.Emit,
                e.Tag,
                e.Emit,
                f.Tag,
                f.Emit
            );
        }

        private bool TryEmitIndexedReceive(FunctionDefinition function)
        {
            if (function.Arity != 1 || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || !CanUseEntryTypeFacts() || !owner.ReceiveOptimizationEnabled || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [AliasPattern alias],
                        Body: Expr.Receive { Timeout: null, After: null, Clauses: var arms }
                    }]
                || !TryReadPatternAlias(alias, out var saved, out var pattern)
                || pattern is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable parent,
                    Pattern.Variable reference, Pattern.Variable context, Pattern.Variable index]
                }
                || !DistinctBindings(
                    saved,
                    parent,
                    reference,
                    context,
                    index
                ))
            {
                return false;
            }

            var state = new ReceiveState(
                saved.Name,
                tag,
                parent.Name,
                reference.Name,
                context.Name,
                index.Name
            );
            if (!HasClosedReceiveState(function, state) || ReadIndexedActions(function, state, arms) is not { } plan)
            {
                return false;
            }

            const int slots = 6;
            int target = owner.LocalCallTarget(function.Name, 1, entries[(function.Name, 1)]);
            int loop = Label();
            int terminate = Label();
            int wide = Label();
            int triple = Label();
            bool writeFirst = CompareAtoms(plan.Short, plan.Persist) > 0;
            int first = Label();
            int second = Label();
            int pair = Label();
            int ensure = Label();
            int direct = Label();
            int fetch = Label();
            int missing = Label();
            int inner = Label();
            bool insertFirst = CompareAtoms(plan.Insert, plan.Query) > 0;
            int high = Label();
            int next = Label();
            int last = Label();
            int low = insertFirst ? next : last;
            int absent = insertFirst ? last : next;
            int common = Label();
            int stop = Label();
            int skip = Label();
            int wait = Label();
            int commitFailed = Label();
            int writeFailed = Label();
            int unmatched = Label();
            int duplicate = Label();

            var edges = new IndexedEdges(
                target,
                common,
                direct,
                fetch,
                missing,
                absent,
                commitFailed,
                writeFailed,
                unmatched,
                duplicate
            );
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, slots - 1);
            for (int i = 1; i <= 4; i++)
            {
                SaveRequestField(0, i, slots - 1 - i);
            }

            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, pair), (3, triple), (4, wide), (5, terminate)]);
            Mark(terminate);
            for (int i = 0; i < 4; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            owner.EmitAtomTest(1, plan.ExitTag.Name, skip);
            owner.EmitAtomTest(3, plan.Category.Name, skip);
            EmitReceiveCompare(
                2,
                3,
                skip,
                reference: true
            );
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 4);
            owner.EmitTypedRegister(4, PidTypeBits, registerTag: YRegisterTag);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, 4, 0);
            EmitBranchTail(plan.Terminate, slots, location);

            Mark(wide);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Wide.Name, skip);
            plan.EmitWide(edges);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            Select(
                1,
                plan.Short,
                plan.Persist,
                writeFirst,
                first,
                second
            );
            foreach (int label in new[] { first, second })
            {
                Mark(label);
                if ((label == first) == writeFirst)
                {
                    plan.EmitShort(edges);
                }
                else
                {
                    plan.EmitPersist(edges);
                }
            }

            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleArityDispatch(skip, [(3, inner), (4, ensure)], typeFailure: stop);
            Mark(ensure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, plan.Ensure.Name, skip);
            plan.EmitEnsure(edges);
            Mark(inner);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            Select(
                2,
                plan.Insert,
                plan.Query,
                insertFirst,
                high,
                low
            );
            foreach (int label in new[] { high, low })
            {
                Mark(label);
                if ((label == high) == insertFirst)
                {
                    plan.EmitInsert(edges);
                }
                else
                {
                    plan.EmitQuery(edges);
                    if (label == high)
                    {
                        JumpTo(common);
                    }
                }
            }

            Mark(common);
            ReloadOutgoingY(slots - 1, 0);
            EmitTailLocal(target, 1, slots);
            Mark(stop);
            owner.EmitAtomTest(0, plan.Stop.Name, skip);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(plan.Response, 1);
            EmitTailLocal(owner.LocalCallTarget(plan.Return.Function, 2, entries[(plan.Return.Function, 2)]), 2, slots);
            EmitWaitEdges(loop, skip, wait);
            foreach (var (label, emit) in edges.Failures)
            {
                Mark(label);
                emit();
            }

            return true;

            void Select(
                int register,
                Atom a,
                Atom b,
                bool descending,
                int highLabel,
                int lowLabel
            )
            {
                owner.EmitAtomSelection(
                    register,
                    skip,
                    descending ? b.Name : a.Name,
                    lowLabel,
                    descending ? a.Name : b.Name,
                    highLabel
                );
            }
        }

        private (Atom Tag, Action<IndexedEdges> Emit)? ReadIndexedWrite(Clause? arm, ReceiveState state, bool wide)
        {
            if (arm is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                Pattern.Variable item, Pattern.Variable value, ..]
                    } packet],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable table, Value: Expr.Call
                            { Arguments: [Expr.Variable index, Expr.Variable key, var position] } find
                        },
                    Expr.Call { Arguments: [Expr.Variable destination, var payload] } put]
                    }
                }
                || index.Name != state.Index || key.Name != item.Name || destination.Name != table.Name
                || !TryResolveOrdinaryCallTarget(find, out _) || !TryResolveOrdinaryCallTarget(put, out _)
                || !AttributeLiteral.TryNormalizeConstant(position, out Term field))
            {
                return null;
            }

            if (wide)
            {
                if (packet.Items is not [_, _, _, Pattern.Variable extra] || !state.Fresh(
                    item,
                    value,
                    extra,
                    table
                )
                    || payload is not Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                    || left.Name != value.Name || right.Name != extra.Name)
                {
                    return null;
                }
            }
            else if (packet.Items.Count != 3 || !state.Fresh(item, value, table)
                || payload is not Expr.Variable single || single.Name != value.Name)
            {
                return null;
            }

            return (tag, edges =>
            {
                if (!wide)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                }

                SaveOutgoingX(0, 4);
                owner.instructions.WriteByte(RemoveMessage);
                if (wide)
                {
                    owner.EmitTuplePart(0, 1, 1);
                }

                owner.EmitConstant(field, 2);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(4, 2);
                var previous = EmitBranchCall(find, location);
                if (wide)
                {
                    EmitOwnedRecordHeap(3, 1);
                    EmitSavedTuplePart(
                        0,
                        2,
                        XRegisterTag,
                        1
                    );
                    EmitSavedTuplePart(
                        0,
                        3,
                        XRegisterTag,
                        2
                    );
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 2);
                }
                else
                {
                    ReloadOutgoingY(0, 1);
                }

                EmitRangeTrim(1, 1);
                EmitBranchCall(put, previous);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(edges.Target, 1, 1);
            }
            );
        }

        private (Atom Tag, Action<IndexedEdges> Emit)? ReadIndexedPersistence(Clause? arm, ReceiveState state)
        {
            if (arm is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                Pattern.Variable path, Pattern.Variable item]
                    }], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable table, Value: Expr.Call
                            { Arguments: [Expr.Variable index, Expr.Variable key, var position] } find
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable temporary, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Variable basePath, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Call
                                    {
                                        Arguments: [
                                Expr.Call { DynamicRemote: false, Module: not null, Arguments: [var options] } generate]
                                    } convert,
                                    Right: var suffix
                                } inner
                            } outer
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom stored }, Value: Expr.Call
                            { Arguments: [Expr.Variable source, Expr.Variable output] } save
                        } wrote,
                    Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom moved }, Value: Expr.Call
                            { Arguments: [Expr.Variable previousPath, Expr.Variable newPath] } commit
                        } committed]
                    }
                }
                || !state.Fresh(
                    path,
                    item,
                    table,
                    temporary
                ) || index.Name != state.Index || key.Name != item.Name
                || basePath.Name != path.Name || source.Name != table.Name || output.Name != temporary.Name
                || previousPath.Name != temporary.Name || newPath.Name != path.Name
                || !TryResolveOrdinaryCallTarget(find, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !(TryResolveOrdinaryCallTarget(generate, out _)
                    || generate is { Module: ErlangModuleNames.Module, Function: ErlangClockNames.UniqueInteger })
                || !TryResolveOrdinaryCallTarget(save, out _) || !TryResolveOrdinaryCallTarget(commit, out _)
                || !AttributeLiteral.TryNormalizeConstant(options, out Term flags)
                || !AttributeLiteral.TryNormalizeConstant(position, out Term field)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out Term end))
            {
                return null;
            }

            return (tag, edges =>
            {
                SaveOutgoingX(2, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(field, 2);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1, 2, 3]);
                var previous = EmitBranchCall(find, location);
                SaveOutgoingX(0, 3);
                owner.EmitConstant(flags, 0);
                previous = EmitBranchCall(generate, previous);
                previous = EmitBranchCall(convert, previous);
                owner.EmitConstant(end, 1);
                owner.EmitArithmeticLine(inner.SourceLine, ref previous);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(4, 0);
                owner.EmitArithmeticLine(outer.SourceLine, ref previous);
                EmitAppend();
                ReloadOutgoingY(3, 1);
                SaveOutgoingX(0, 3);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                previous = EmitBranchCall(save, previous);
                owner.EmitAtomTest(0, stored.Name, edges.WriteFailed);
                ReloadOutgoingY(4, 1);
                ReloadOutgoingY(3, 0);
                owner.EmitSlotKills([3, 4]);
                EmitBranchCall(commit, previous);
                owner.EmitAtomTest(0, moved.Name, edges.CommitFailed);
                JumpTo(edges.Common);
                edges.Failures.Add(edges.WriteFailed, () => EmitAccumulatorMatchFailure(
                    wrote,
                    save,
                    XRegisterTag,
                    0
                ));
                edges.Failures.Add(edges.CommitFailed, () => EmitAccumulatorMatchFailure(
                    committed,
                    commit,
                    XRegisterTag,
                    0
                ));
            }
            );
        }

        private (Atom Tag, Action<IndexedEdges> Emit)? ReadIndexedInsert(Clause? arm, ReceiveState state)
        {
            if (arm is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Variable from, Pattern.Tuple
                        { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item, Pattern.Variable value] }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: var nil, Value: Expr.Call { Arguments: [Expr.Variable index, Expr.Variable key] } lookup } assertion,
                    Expr.Match
                        {
                            Pattern: Pattern.Variable table, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Call
                                {
                                    Arguments: [Expr.Call
                                    {
                                        Arguments: [Expr.List
                                        {
                                            Tail: null,
                                            Items: [var prefix, Expr.Variable id]
                                        }]
                                    } concat]
                                } transform, var options]
                            } create
                        },
                    Expr.Call { Arguments: [Expr.Variable registry, Expr.Tuple { Items: [Expr.Variable subject, Expr.Variable target] }] } publish,
                    Expr.Call
                        {
                            Arguments: [Expr.Variable newTable, Expr.Tuple
                            {
                                Items: [var marker,
                        Expr.Call { Arguments: [Expr.Variable data] } encode]
                            }]
                        } put,
                    Expr.Call { Arguments: [Expr.Variable recipient, var response] } reply]
                    }
                }
                || !state.Fresh(
                    from,
                    item,
                    value,
                    table
                ) || !IsEmptyListPattern(nil)
                || index.Name != state.Index || registry.Name != state.Index || key.Name != item.Name || id.Name != item.Name
                || subject.Name != item.Name || target.Name != table.Name || newTable.Name != table.Name
                || data.Name != value.Name || recipient.Name != from.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(concat, out _)
                || !TryResolveOrdinaryCallTarget(transform, out _) || !TryResolveOrdinaryCallTarget(create, out _)
                || !TryResolveOrdinaryCallTarget(publish, out _) || !TryResolveOrdinaryCallTarget(encode, out _)
                || !TryResolveOrdinaryCallTarget(put, out _) || !TryResolveOrdinaryCallTarget(reply, out _)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term start)
                || !AttributeLiteral.TryNormalizeConstant(options, out Term flags)
                || !AttributeLiteral.TryNormalizeConstant(marker, out Term label)
                || !AttributeLiteral.TryNormalizeConstant(response, out Term answer))
            {
                return null;
            }

            return (tag, edges =>
            {
                SaveOutgoingX(3, 2);
                SaveOutgoingX(0, 3);
                SaveOutgoingX(1, 4);
                owner.instructions.WriteByte(RemoveMessage);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 0);
                var previous = EmitBranchCall(lookup, location);
                owner.Op(IsNil, LabelTag, edges.Duplicate);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(4, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 0);
                EmitBranchCons(() => owner.LiteralOperand(start), 0, 0);
                previous = EmitBranchCall(concat, previous);
                previous = EmitBranchCall(transform, previous);
                owner.EmitConstant(flags, 1);
                previous = EmitBranchCall(create, previous);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(2, 4);
                previous = EmitBranchCall(publish, previous);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 3);
                previous = EmitBranchCall(encode, previous);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(label);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 2);
                previous = EmitBranchCall(put, previous);
                owner.EmitConstant(answer, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(reply, previous);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(edges.Target, 1, 1);
                edges.Failures.Add(edges.Duplicate, () => EmitAccumulatorMatchFailure(
                    assertion,
                    lookup,
                    XRegisterTag,
                    0
                ));
            }
            );
        }


        private bool HasPairOrMiss(Expr.Call call, Atom tag, Atom miss)
        {
            if (call is not { Module: null, DynamicRemote: false }
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                || owner.ReadClosedTaggedCallResult(
                    target,
                    2,
                    tag.Name,
                    localFunctions,
                    allowAtom: true
                )
                    != (TupleTypeBits | AtomTypeBits))
            {
                return false;
            }

            // A type union cannot by itself remove the test for the
            // particular atom. Require that every atom-valued exit agrees.
            var visited = new HashSet<(string, int)>();
            var pending = new Stack<Expr>();
            pending.Push(call);
            while (pending.TryPop(out var value))
            {
                switch (value)
                {
                    case Expr.Sequence { Items: [.., var tail] }:
                        pending.Push(tail);
                        break;
                    case Expr.Case decision:
                        foreach (var row in decision.Clauses)
                        {
                            pending.Push(row.Body);
                        }

                        break;
                    case Expr.Call { Module: null, DynamicRemote: false } site
                        when localFunctions.TryGetValue((site.Function, site.Arguments.Count), out var callee):
                        if (visited.Add((site.Function, site.Arguments.Count)))
                        {
                            foreach (var row in callee.Clauses)
                            {
                                pending.Push(row.Body);
                            }
                        }

                        break;
                    case Expr.Literal literal when literal.Value.Equals(miss):
                    case Expr.Tuple { Items: [Expr.Literal key, _] } when key.Value.Equals(tag):
                        break;
                    default:
                        return false;
                }
            }

            return true;
        }

        private (Atom Tag, Action<IndexedEdges> Emit)? ReadIndexedQuery(Clause? arm, ReceiveState state)
        {
            if (arm is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Variable client, Pattern.Tuple
                        {
                            Items: [
                    Pattern.Literal { Value: Atom tag }, Pattern.Variable item, Pattern.Variable key]
                        }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Call
                            { Arguments: [Expr.Variable index, Expr.Variable id, Expr.Variable context] } search,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom found }, Pattern.Variable table] }],
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Variable receiver, Expr.Call
                                    { Arguments: [Expr.Variable handle, Expr.Variable field] } read]
                                } answer
                            },
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom miss }],
                                Body: Expr.Call { Arguments: [Expr.Variable other, var response] } absent
                            }]
                        }]
                    }
                }
                || !state.Fresh(
                    client,
                    item,
                    key,
                    table
                ) || index.Name != state.Index || context.Name != state.Context
                || id.Name != item.Name || field.Name != key.Name || receiver.Name != client.Name || other.Name != client.Name
                || handle.Name != table.Name || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(answer, out _)
                || !TryResolveOrdinaryCallTarget(absent, out _) || !AttributeLiteral.TryNormalizeConstant(response, out Term fallback)
                || !HasPairOrMiss(search, found, miss))
            {
                return null;
            }

            return (tag, edges =>
            {
                SaveOutgoingX(0, 3);
                SaveOutgoingX(1, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1, 2]);
                var previous = EmitBranchCall(search, location);
                owner.Op(IsTuple, LabelTag, edges.Absent);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.EmitTuplePart(0, 1, 0);
                ReloadOutgoingY(3, 1);
                owner.EmitSlotKills([3]);
                previous = EmitBranchCall(read, previous);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([4]);
                EmitBranchCall(answer, previous);
                JumpTo(edges.Common);
                Mark(edges.Absent);
                owner.EmitConstant(fallback, 1);
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([3, 4]);
                EmitBranchCall(absent, location);
            }
            );
        }

        private (Atom Tag, Action<IndexedEdges> Emit)? ReadIndexedEnsure(Clause? arm, ReceiveState state)
        {
            if (arm is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Variable client, Pattern.Tuple
                        {
                            Items: [
                    Pattern.Literal { Value: Atom tag }, Pattern.Variable item, Pattern.Variable option, Pattern.Variable bound]
                        }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Call
                            { Arguments: [Expr.Variable index, Expr.Variable id] } exists
                        } choice]
                    }
                }
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Call { Arguments: [Expr.Variable a, var known] } direct
                || no is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [
                    Expr.Variable key, Expr.Variable mode, Expr.Variable limit, Expr.Variable context]
                    } fetch, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom found }, Pattern.Variable table] }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Call
                            {
                                Arguments: [Expr.Variable registry,
                                Expr.Tuple { Items: [Expr.Variable name, Expr.Variable value] }]
                            } insert,
                                Expr.Call { Arguments: [Expr.Variable b, var answer] } accept]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom miss }],
                        Body: Expr.Call { Arguments: [Expr.Variable c, var failure] } absent
                    }]
                }
                || !state.Fresh(
                    client,
                    item,
                    option,
                    bound,
                    table
                ) || index.Name != state.Index || registry.Name != state.Index
                || a.Name != client.Name || b.Name != client.Name || c.Name != client.Name
                || id.Name != item.Name || name.Name != item.Name || key.Name != item.Name || mode.Name != option.Name
                || limit.Name != bound.Name || context.Name != state.Context || value.Name != table.Name
                || !TryResolveOrdinaryCallTarget(exists, out _) || !TryResolveOrdinaryCallTarget(direct, out _)
                || !TryResolveOrdinaryCallTarget(insert, out _) || !TryResolveOrdinaryCallTarget(accept, out _)
                || !TryResolveOrdinaryCallTarget(absent, out _) || !AttributeLiteral.TryNormalizeConstant(known, out Term present)
                || !AttributeLiteral.TryNormalizeConstant(answer, out Term success)
                || !AttributeLiteral.TryNormalizeConstant(failure, out Term fallback) || !HasPairOrMiss(fetch, found, miss))
            {
                return null;
            }

            return (tag, edges =>
            {
                SaveOutgoingX(1, 3);
                SaveOutgoingX(0, 4);
                owner.instructions.WriteByte(RemoveMessage);
                SaveRequestField(0, 1, 0);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                var previous = EmitBranchCall(exists, location);
                EmitBooleanSelector(edges.Direct, edges.Fetch, edges.Unmatched);
                Reply(
                    direct,
                    present,
                    [0, 1, 2, 3, 4],
                    previous
                );
                Mark(edges.Fetch);
                EmitSavedTuplePart(
                    4,
                    2,
                    XRegisterTag,
                    1
                );
                EmitSavedTuplePart(
                    4,
                    3,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(2, 3);
                owner.EmitSlotKills([2, 4]);
                ReloadOutgoingY(0, 0);
                previous = EmitBranchCall(fetch, previous);
                owner.Op(IsTuple, LabelTag, edges.Missing);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([0, 1]);
                var at = EmitBranchCall(insert, previous);
                Reply(
                    accept,
                    success,
                    [3],
                    at
                );
                Mark(edges.Missing);
                Reply(
                    absent,
                    fallback,
                    [0, 1, 3],
                    previous
                );
                edges.Failures.Add(edges.Unmatched, () => EmitCaseEnd(CaseSourceLocation(choice)));

                void Reply(
                    Expr.Call reply,
                    Term constant,
                    int[] dead,
                    BeamSourceLocation preceding
                )
                {
                    owner.EmitConstant(constant, 1);
                    ReloadOutgoingY(3, 0);
                    owner.EmitSlotKills(dead);
                    EmitBranchCall(reply, preceding);
                    JumpTo(edges.Common);
                }
            }
            );
        }
    }
}
