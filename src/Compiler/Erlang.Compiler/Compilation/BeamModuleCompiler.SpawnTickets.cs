using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsSpawnClosure(Expr.Call launch, Expr.Fun closure, params Pattern.Variable[] inputs)
        {
            if (launch.DynamicRemote || launch.Function is not (AutoImportNames.Spawn or AutoImportNames.SpawnLink)
                || !owner.ResolvesErlangBif(launch) || closure.SelfName is not null
                || closure.Clauses is not [{ Patterns.Count: 0, Guard: null }])
            {
                return false;
            }

            var scope = inputs.ToDictionary(input => input.Name, _ => (Term)Nil.Value);

            return ClosureCaptures.Capture(closure, scope).Keys.ToHashSet().SetEquals(scope.Keys);
        }

        // place_frames and fix_receives: the dispatch value dies at the
        // test. Only the unchanged prefix lives through spawn and wait.
        private bool TryEmitSpawnReceiveTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity < 3 || function.Arity > FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Pattern.Literal { Value: Atom initial }],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Pattern.Variable parent, Value: Expr.Call self },
                                Expr.Call { Arguments: [Expr.Fun closure] } launch,
                                Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable reply] }],
                                    Body: Expr.Literal
                                }]
                        },
                                Expr.Call { Module: null, DynamicRemote: false } tail]
                    }
                } start,
                {
                    Guard: null, Patterns: [_, Pattern.Literal { Value: Atom stop }, .., Pattern.Variable endState],
                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Literal done] }
                } finish,
                {
                    Guard: null, Patterns: [_, Pattern.Variable arg, .., Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable result] },
                            Value: Expr.Call update
                        },
                                Expr.Variable returned]
                    }
                } step]
                || !IsReceiverSelf(self)
                || closure.Clauses is not [{ Body: Expr.Call { Module: null, DynamicRemote: false } invoke }]
                || !MatchesVariables(invoke.Arguments, parent) || !entries.ContainsKey((invoke.Function, 1))
                || !IsSpawnClosure(launch, closure, parent)
                || !MatchesVariables(effect.Arguments, endState) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !HasUnconditionalParameters(step) || !DistinctBindings(arg, state, result)
                || step.Patterns.OfType<Pattern.Variable>().Any(v => v.Name == result.Name)
                || !MatchesVariables(update.Arguments, state, arg) || !TryResolveOrdinaryCallTarget(update, out _)
                || returned.Name != result.Name || tail.Function != function.Name)
            {
                return false;
            }

            int live = function.Arity - 1;
            var inputs = start.Patterns.Take(live).OfType<Pattern.Variable>().ToArray();
            var parameters = finish.Patterns.OfType<Pattern.Variable>().ToArray();
            if (inputs.Length != live || !DistinctBindings([.. inputs, parent, reply])
                || !MatchesVariables(tail.Arguments, [.. inputs, reply])
                || parameters.Length != live || IsWildcard(endState)
                || !DistinctBindings(parameters.Where(v => !IsWildcard(v)).ToArray()))
            {
                return false;
            }

            int scan = Label();
            int skip = Label();
            int wait = Label();
            int next = Label();
            int other = Label();
            int bad = Label();
            owner.EmitAtomTest(live, initial.Name, next);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, live);
            owner.EmitClosureHeap(1, live, 1);
            for (int x = live - 1; x >= 0; x--)
            {
                SaveOutgoingX(x, live - 1 - x);
            }

            EmitReceiverSelf(0);
            EmitGeneralClosure(closure, heapChecked: true, x0Capture: parent.Name);
            EmitBranchCall(launch, location);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                skip
            );
            // The projection is needed only by the continuation. Rejected
            // messages must remain in the mailbox.
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, 1, live);
            for (int x = live - 1; x >= 0; x--)
            {
                ReloadOutgoingY(live - 1 - x, x);
            }

            EmitTerminalCallTail(
                tail,
                null,
                true,
                live
            );
            EmitWaitEdges(scan, skip, wait);

            Mark(next);
            owner.EmitAtomTest(1, stop.Name, other);
            EmitFrameAllocation(function.Arity, 0);
            owner.MoveRegister(
                XRegisterTag,
                live,
                XRegisterTag,
                0
            );
            EmitBranchCall(effect, location);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn();

            Mark(other);
            EmitFrameAllocation(function.Arity, 0);
            owner.MoveRegister(
                XRegisterTag,
                live,
                XRegisterTag,
                0
            );
            EmitBranchCall(update, location);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                bad
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn();
            Mark(bad);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        // A contiguous run of tuples ending in local fun references has
        // no intervening GC boundary. Materialize all funs in source order,
        // then consume those registers from the tail of the list.
        private Action? PlanDeclaredCallbackList(Expr.List list)
        {
            var prefix = new List<Term>();
            var suffix = new List<Term>();
            var callbacks = new List<(Term[] Fields, Expr.FunctionReference Reference, int Entry)>();
            foreach (var item in list.Items)
            {
                if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                {
                    (callbacks.Count == 0 ? prefix : suffix).Add(constant);
                    continue;
                }

                if (item is not Expr.Tuple { Items: [.., Expr.FunctionReference reference] } tuple
                    || suffix.Count != 0 || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    return null;
                }

                var fields = new Term[tuple.Items.Count - 1];
                for (int i = 0; i < fields.Length; i++)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(tuple.Items[i], out fields[i]))
                    {
                        return null;
                    }
                }

                callbacks.Add((fields, reference, entry));
            }

            if (callbacks.Count == 0 || callbacks.Count > FirstReservedXRegister || list.Tail is not null)
            {
                return null;
            }

            return () =>
            {
                int words = prefix.Count * 2 + callbacks.Sum(item => item.Fields.Length + 2 + 2);
                owner.EmitClosureAllocation(words, 0, callbacks.Count);
                for (int i = 0; i < callbacks.Count; i++)
                {
                    owner.EmitDeclaredFunctionReference(callbacks[i].Reference, callbacks[i].Entry, i);
                }

                for (int i = callbacks.Count - 1; i >= 0; i--)
                {
                    var fields = callbacks[i].Fields;
                    owner.EmitTupleHeader(XRegisterTag, fields.Length + 1, i);
                    foreach (Term field in fields)
                    {
                        owner.LiteralOperand(field);
                    }

                    owner.Operand(XRegisterTag, i);
                    owner.Op(PutList, XRegisterTag, i);
                    if (i == callbacks.Count - 1)
                    {
                        owner.LiteralOperand(Term.List(suffix.ToArray()));
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, i + 1);
                    }

                    owner.Operand(XRegisterTag, i);
                }

                for (int i = prefix.Count - 1; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 0, 0);
                }
            };
        }

        private bool TryEmitDeclaredCallbackWait(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable parent],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Call
                            {
                                Function: AutoImportNames.ProcessFlag, DynamicRemote: false,
                                Arguments: [Expr.Literal flag, Expr.Literal value]
                            } set,
                            Expr.Match { Pattern: Pattern.Variable options, Value: Expr.List list },
                            Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable state] },
                                Value: Expr.Call open
                            } match,
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call fetch },
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                Right: Expr.Tuple { Items: [Expr.Literal ready, Expr.Variable payload] }
                            } send,
                            Expr.Receive
                            {
                                Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable expected,
                                            Pattern.Literal { Value: Atom reason }]
                                    }],
                                    Body: Expr.Literal done
                                }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    parent,
                    options,
                    state,
                    result
                ) || !owner.ResolvesErlangBif(set)
                || !MatchesVariables(open.Arguments, options) || !TryResolveOrdinaryCallTarget(open, out _)
                || !MatchesVariables(fetch.Arguments, state) || !TryResolveOrdinaryCallTarget(fetch, out _)
                || target.Name != parent.Name || payload.Name != result.Name || expected.Name != state.Name
                || PlanDeclaredCallbackList(list) is not { } emitList)
            {
                return false;
            }

            int scan = Label();
            int skip = Label();
            int wait = Label();
            int bad = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(value.Value, 1);
            owner.EmitConstant(flag.Value, 0);
            var at = EmitBranchCall(set, location);
            emitList();
            at = EmitBranchCall(open, at);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                bad
            );
            owner.EmitTuplePart(
                0,
                1,
                0,
                outputTag: YRegisterTag
            );
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(fetch, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(ready.Value);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            EmitMessageSource(send, at);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                tag,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(0, reason.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn(2);
            EmitWaitEdges(scan, skip, wait);
            EmitBinaryDetailBadMatch(bad, match, open);

            return true;
        }

        // Adjacent closure bindings do not need individual GC boundaries.
        // Compute the final capture of every input before assigning the
        // result registers. Even a dead destination must not clobber an
        // argument still needed by a later environment.
        private bool TryEmitSiblingClosureList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, DynamicRemote: false,
                                Function: ListModuleNames.Any or ListModuleNames.All,
                                Arguments: [Expr.Fun { SelfName: null } predicate, Expr.List { Tail: null } arguments]
                            } invoke
                        } decision]
                    } sequence
                } clause]
                || !HasUnconditionalParameters(clause) || arguments.Items.Count < 2
                || arguments.Items.Count != sequence.Items.Count - 1
                || function.Arity + sequence.Items.Count >= FirstReservedXRegister
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                || !AttributeLiteral.TryNormalizeConstant(no, out var fallback))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs))
            {
                return false;
            }

            var registers = inputs.Select((variable, index) => (variable.Name, index)).ToDictionary(p => p.Name, p => p.index);
            var scope = inputs.ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            var closures = new List<Expr.Fun>();
            for (int i = 0; i < arguments.Items.Count; i++)
            {
                if (sequence.Items[i] is not Expr.Match { Pattern: Pattern.Variable name, Value: Expr.Fun { SelfName: null } closure }
                    || arguments.Items[i] is not Expr.Variable supplied || supplied.Name != name.Name || IsWildcard(name)
                    || !scope.TryAdd(name.Name, Nil.Value))
                {
                    return false;
                }

                closures.Add(closure);
            }

            closures.Add(predicate);
            int words = arguments.Items.Count * 2;
            var last = Enumerable.Repeat(-1, inputs.Length).ToArray();
            for (int i = 0; i < closures.Count; i++)
            {
                foreach (string name in ClosureCaptures.Capture(closures[i], scope).Keys)
                {
                    if (!registers.TryGetValue(name, out int register))
                    {
                        return false;
                    }

                    last[register] = i;
                    words++;
                }
            }

            int live = Array.FindLastIndex(last, position => position >= 0) + 1;
            var destinations = new List<int>();
            for (int i = 0; i < closures.Count; i++)
            {
                int free = 0;
                while (free < last.Length && last[free] > i || destinations.Contains(free))
                {
                    free++;
                }

                destinations.Add(free);
            }

            // Reserve X0 for the growing list and X1 for its final cell.
            // A read and a write of X0 may share the last list element.
            if (destinations.Take(arguments.Items.Count - 1).Contains(0) || destinations[^1] < 2)
            {
                return false;
            }

            int reject = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(words, live, closures.Count);
            for (int i = 0; i < closures.Count; i++)
            {
                EmitGeneralClosure(
                    closures[i],
                    heapChecked: true,
                    destination: destinations[i],
                    captureRegisters: registers
                );
            }

            int? tail = null;
            for (int i = arguments.Items.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, destinations[i]), tail, i == 0 ? 1 : 0);
                tail = 0;
            }

            owner.MoveRegister(
                XRegisterTag,
                destinations[^1],
                XRegisterTag,
                0
            );
            EmitBranchCall(invoke, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
            owner.EmitFrameReturn();
            Mark(reject);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitCapturedAndChain(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not
                {
                    CaptureCount: 3, SelfName: null, GuardFailure: null, LexicalOwner: { } parent, SourceLambda: { } lambda
                }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable record, Pattern.Variable a, Pattern.Variable b],
                        Body: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: Expr.Call first, Right: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso, Left: Expr.Call second,
                                Right: Expr.Call
                                {
                                    Arguments: [Expr.RecordAccess { Value: Expr.Variable source } field, Expr.Call prepare]
                                } tail
                            }
                        }
                    }]
                || !DistinctBindings(record, a, b) || source.Name != record.Name
                || !MatchesVariables(first.Arguments, a, b) || !TryResolveOrdinaryCallTarget(first, out _)
                || !MatchesVariables(second.Arguments, a) || !TryResolveOrdinaryCallTarget(second, out _)
                || !MatchesVariables(prepare.Arguments, b) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(tail, out var target)
                || !IsBooleanProducer(second)
                || parent.Clauses is not [{ Body: Expr.Sequence sequence } clause] || !HasUnconditionalParameters(clause)
                || !sequence.Items.OfType<Expr.Match>().Any(item => ReferenceEquals(item.Value, lambda)))
            {
                return false;
            }

            int index = Array.FindIndex(clause.Patterns.ToArray(), p => p is Pattern.Variable v && v.Name == source.Name);
            if (index < 0 || !HasProvenRecordInput(
                parent,
                index,
                field.Name,
                field.Arity
            ))
            {
                return false;
            }

            // The first result is unrestricted and must retain its badarg
            // edge. All normal returns of the second test are booleans.
            int pass = Label();
            int no = Label();
            int stop = Label();
            int bad = Label();
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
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
            var at = EmitBranchCall(first, location);
            EmitBooleanSelector(pass, stop, bad);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(second, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, no);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(prepare, at);
            owner.EmitTuplePart(
                0,
                field.Index,
                1,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, 1);
            Mark(no);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.EmitFrameReturn(3);
            Mark(stop);
            owner.EmitFrameReturn(3);
            Mark(bad);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitProtectedPair(AtomTag, owner.Intern(ErlangErrorReasons.BadArgument));
            owner.EmitLine(CallLocation(first, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 3);

            return true;
        }

        private bool IsBooleanProducer(Expr.Call call)
        {
            if (HasProvenBooleanResult(call))
            {
                return true;
            }

            var signature = (call.Function, call.Arguments.Count);

            return call is { Module: null, DynamicRemote: false }
                && !owner.IsDeclaredNative(signature) && localFunctions.TryGetValue(signature, out var producer)
                && producer.Clauses.All(row => BooleanExit(row.Body));

            bool BooleanExit(Expr expression) => expression switch
            {
                Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } } => true,
                Expr.Sequence { Items: [.., var last] } => BooleanExit(last),
                Expr.Case choice => choice.Clauses.All(row => BooleanExit(row.Body)),
                _ => HasProvenBooleanResult(expression)
            };
        }

        private void EmitSpawnPidTest(int register, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
            owner.EmitTypedRegister(0, PidTypeBits, registerTag: YRegisterTag);
            owner.instructions.WriteByte(RemoveMessage);
        }

        // For a linear effect sequence, plan the operands before writing
        // code. A nested call in the leading column can stay in X0 while
        // a following self/0 is evaluated. No other call can cross it.
        private Action? PlanSpawnEffect(Expr expression, string? pid = null)
        {
            if (expression is Expr.Receive { Clauses.Count: 0, Timeout: Expr.Literal { Value: Integer delay }, After: Expr.Literal }
                && delay.Value > 0 && delay.Value <= uint.MaxValue)
            {
                return () =>
                {
                    int loop = Label();
                    EmitLiteralWaitTimeout(loop, loop, delay);
                };
            }

            if (expression is not Expr.Call { DynamicRemote: false } call
                || !TryResolveOrdinaryCallTarget(call, out _)
                    && !(call is { Function: AutoImportNames.ProcessFlag or AutoImportNames.GroupLeader, Arguments.Count: 2 }
                        && owner.ResolvesErlangBif(call)))
            {
                return null;
            }

            if (call.Arguments is [Expr.Call { Arguments: [Expr.Literal arg] } nested, Expr.Call self]
                && IsReceiverSelf(self) && TryResolveOrdinaryCallTarget(nested, out _))
            {
                return () =>
                {
                    owner.EmitConstant(arg.Value, 0);
                    var at = EmitBranchCall(nested, owner.lastEmittedLine);
                    EmitReceiverSelf(1);
                    EmitBranchCall(call, at);
                };
            }

            var args = new List<Term?>();
            foreach (var item in call.Arguments)
            {
                if (item is Expr.Variable variable && variable.Name == pid)
                {
                    args.Add(null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var term))
                {
                    args.Add(term);
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                for (int i = args.Count - 1; i >= 0; i--)
                {
                    if (args[i] is { } constant)
                    {
                        owner.EmitConstant(constant, i);
                    }
                    else
                    {
                        ReloadOutgoingY(0, i);
                    }
                }
                if (args.Contains(null))
                {
                    owner.EmitSlotKills([0]);
                }
                EmitBranchCall(call, owner.lastEmittedLine);
            };
        }

        private bool TryEmitCapturedSpawnWait(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable destination, Pattern.Variable captured],
                    Body: Expr.Sequence
                    {
                        Items: [..,
                    Expr.Match { Pattern: Pattern.Variable pid, Value: Expr.Call { Arguments: [Expr.Fun closure] } launch },
                    Expr.Receive
                        {
                            Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple
                                    {
                                        Items: [
                            Pattern.Literal { Value: Atom tag }, Pattern.Variable expected, var discard]
                                    }], Body: Expr.Literal
                                }],
                            Timeout: Expr.Literal { Value: Integer timeout }, After: Expr.Sequence expired
                        },
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable peer,
                            Right: Expr.Tuple { Items: [.., Expr.Call self] } message
                        } send]
                    } sequence
                }] || !DistinctBindings(destination, captured, pid)
                || !IsWildcard(discard) || expected.Name != pid.Name || peer.Name != destination.Name
                || !IsReceiverSelf(self) || message.Items.Take(message.Items.Count - 1).Any(item => item is not Expr.Literal)
                || !IsSpawnClosure(
                    launch,
                    closure,
                    destination,
                    captured
                )
                || timeout.Value <= 0 || timeout.Value > uint.MaxValue
                || !expired.Items.Any() || expired.Items[0] is not Expr.Call first
                || !first.Arguments.OfType<Expr.Variable>().Any(item => item.Name == pid.Name))
            {
                return false;
            }

            var prefix = sequence.Items.SkipLast(3).Select(item => PlanSpawnEffect(item)).ToArray();
            var suffix = expired.Items.Select((item, index) => PlanSpawnEffect(item, index == 0 ? pid.Name : null)).ToArray();
            if (prefix.Any(item => item is null) || suffix.Any(item => item is null))
            {
                return false;
            }

            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            foreach (var emit in prefix)
            {
                emit!();
            }

            // Y0 dies when its value enters the closure environment. The
            // launch result takes that slot, and Y1 survives both exits.
            owner.EmitClosureAllocation(2, 0, 1);
            EmitOrderedCapture(
                closure,
                0,
                (destination.Name, 1),
                (captured.Name, 0)
            );
            owner.EmitSlotKills([0]);
            EmitBranchCall(launch, owner.lastEmittedLine);
            SaveOutgoingX(0, 0);

            int scan = Label();
            int next = Label();
            int wait = Label();
            int done = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                tag,
                next
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitSpawnPidTest(0, next);
            JumpTo(done);
            Mark(next);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            EmitLiteralWaitTimeout(scan, wait, timeout);
            foreach (var emit in suffix)
            {
                emit!();
            }

            Mark(done);
            EmitOwnedRecordHeap(message.Items.Count + 1, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, message.Items.Count, 1);
            foreach (var literal in message.Items.SkipLast(1).Cast<Expr.Literal>())
            {
                owner.LiteralOperand(literal.Value);
            }
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitMessageSource(send, owner.lastEmittedLine);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitRetryingSpawn(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Patterns: [Pattern.Variable input, Pattern.Variable count],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable tested,
                        Right: Expr.Literal { Value: Integer { Value.IsZero: true } }
                    },
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Pattern.Variable parent, Value: Expr.Call self },
                                Expr.Match { Pattern: Pattern.Variable pid, Value: Expr.Call { Arguments: [Expr.Fun closure] } spawn },
                                Expr.Receive
                                {
                                    Timeout: null, After: null, Clauses: [
                                    {
                                        Guard: null,
                                        Patterns: [Pattern.Tuple { Items: [Pattern.Variable bound, Pattern.Literal { Value: Atom accepted }] }],
                                        Body: Expr.Variable result
                                    },
                                    {
                                        Guard: null,
                                        Patterns: [Pattern.Tuple { Items: [Pattern.Variable again, Pattern.Literal { Value: Atom rejected }] }],
                                        Body: Expr.Receive
                                        {
                                            Clauses.Count: 0, Timeout: Expr.Literal { Value: Integer delay },
                                            After: Expr.Call
                                            {
                                                Module: null, DynamicRemote: false,
                                                Arguments: [Expr.Variable retained, Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Minus,
                                                    Left: Expr.Variable old, Right: Expr.Literal { Value: Integer { Value.IsOne: true } }
                                                }]
                                            } retry
                                        }
                                    }]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable found], Body: Expr.Variable same }]
                    }
                },
                { Guard: null, Patterns: [var ignored, var unused], Body: Expr.Call { Arguments: [Expr.Literal reason] } fail }]
                || !DistinctBindings(
                    input,
                    count,
                    parent,
                    pid
                ) || !DistinctBindings(input, count, found)
                || tested.Name != count.Name || !MatchesVariables(lookup.Arguments, input)
                || !IsReceiverSelf(self) || !IsSpawnClosure(
                    spawn,
                    closure,
                    input,
                    parent
                )
                || ClosureCaptures.Capture(closure, new Dictionary<string, Term> { [count.Name] = Nil.Value }).Count != 0
                || bound.Name != pid.Name || again.Name != pid.Name || result.Name != pid.Name
                || accepted.Equals(rejected) || same.Name != found.Name
                || retained.Name != input.Name || old.Name != count.Name || retry.Function != function.Name
                || delay.Value <= 0 || delay.Value > uint.MaxValue
                || !IsWildcard(ignored) || !IsWildcard(unused)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !owner.ResolvesErlangBif(fail)
                || fail.DynamicRemote || !BeamTrimBifs.IsExit(ErlangModuleNames.Module, fail.Function, 1))
            {
                return false;
            }

            // A closed set of integer seeds plus the decrement back edge
            // proves the entry type. The successful guard refines it to >= 1.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (_, call) =>
                {
                    if (ReferenceEquals(call, retry))
                    {
                        return true;
                    }

                    seeded = true;

                    return call.Arguments[1] is Expr.Literal { Value: Integer };
                }
            ) || !seeded)
            {
                return false;
            }

            int scan = Label();
            bool acceptFirst = AtomDispatchOrder.Compare(accepted, rejected) > 0;
            int accept = acceptFirst ? Label() : 0;
            int repeat = Label();
            int pause = Label();
            if (!acceptFirst)
            {
                accept = Label();
            }
            int skip = Label();
            int wait = Label();
            int exists = Label();
            int exhausted = Label();

            owner.Op(IsGreaterOrEqual, LabelTag, exhausted);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(Term.I(1));
            EmitFrameAllocation(2, 3);
            owner.EmitSlotKills([0]);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var inspected = EmitBranchCall(lookup, location);
            owner.EmitAtomTest(0, missing.Name, exists);

            owner.EmitClosureAllocation(2, 0, 1);
            EmitReceiverSelf(0);
            var previous = entryCaptureOrder;
            var saved = variables;
            variables = new(StringComparer.Ordinal) { [input.Name] = 2 };
            entryCaptureOrder = new Dictionary<string, int> { [input.Name] = 0, [parent.Name] = 1 };
            EmitGeneralClosure(closure, heapChecked: true, x0Capture: parent.Name);
            variables = saved;
            entryCaptureOrder = previous;
            var launched = EmitBranchCall(spawn, inspected);
            SaveOutgoingX(0, 0);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 2, skip);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitAtomMatrixSelection(0, skip, acceptFirst ? [(rejected, repeat), (accepted, accept)] : [(accepted, accept), (rejected, repeat)]);
            if (acceptFirst)
            {
                EmitAccept();
            }
            Mark(repeat);
            EmitSpawnPidTest(1, skip);
            EmitLiteralWaitTimeout(pause, pause, delay);
            owner.EmitCallLine(retry, launched);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Minus, 2));
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                lower: 1,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(Term.I(1));
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 0);
            EmitTerminalCallTail(
                retry,
                null,
                true,
                3
            );
            if (!acceptFirst)
            {
                EmitAccept();
            }
            EmitWaitEdges(scan, skip, wait);
            Mark(exists);
            owner.EmitFrameReturn(3);
            Mark(exhausted);
            owner.EmitConstant(reason.Value, 0);
            owner.EmitCallLine(fail, location);
            EmitTerminalCallTail(
                fail,
                ErlangModuleNames.Module,
                false,
                0
            );

            return true;

            void EmitAccept()
            {
                Mark(accept);
                EmitSpawnPidTest(1, skip);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(3);
            }
        }

        private sealed record TaggedExit(
            int Width,
            Atom Tag,
            string Subject,
            Expr.Call Terminate
        );

        private TaggedExit? ReadTaggedExit(Clause clause, HashSet<string> bound)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable subject, .., Erlang.Pattern.Variable reason
                    ]
                    } tuple],
                    Body: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Exit } terminate
                } || tuple.Items.Skip(2).SkipLast(1).Any(item => !IsEffectWildcard(item))
                || IsWildcard(reason) || bound.Contains(reason.Name) || !bound.Contains(subject.Name)
                || !MatchesVariables(terminate.Arguments, reason) || !owner.ResolvesErlangBif(terminate))
            {
                return null;
            }

            return new(
                tuple.Items.Count,
                tag,
                subject.Name,
                terminate with { Module = ErlangModuleNames.Module }
            );
        }

        private void EmitTaggedExit(
            TaggedExit exit,
            int fail,
            int slot,
            int type,
            int frame,
            bool knownWidth,
            bool clearMarker = false
        )
        {
            int compared = knownWidth ? 2 : 1;
            if (knownWidth)
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, compared);
                owner.EmitAtomTest(1, exit.Tag.Name, fail);
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    exit.Width,
                    exit.Tag,
                    fail
                );
                owner.EmitTuplePart(0, 1, compared);
            }

            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.Operand(XRegisterTag, compared);
            owner.EmitTypedRegister(slot, type, registerTag: YRegisterTag);
            if (clearMarker)
            {
                owner.Op(ReceiveMarkerClear, YRegisterTag, slot);
            }

            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, exit.Width - 1, 0);
            EmitBranchTail(exit.Terminate, frame, location);
        }

        private sealed record SpawnTicket(
            Atom Key,
            Erlang.Pattern.Variable Argument,
            Erlang.Pattern.Variable Constant,
            Erlang.Pattern.Variable Parent,
            Erlang.Pattern.Variable Reference,
            Expr.Fun Closure,
            Expr.Call Spawn,
            Expr.Call Target,
            Atom Tag,
            Atom Success,
            (Expr.Call Monitor, Term Category, TaggedExit Exit, Expr.Call Cancel, Term Options)? Watch
        );

        private SpawnTicket? ReadSpawnTicket(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable input, Erlang.Pattern.Variable constant
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call current },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable token,
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } fresh
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable child,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Spawn or AutoImportNames.SpawnLink, DynamicRemote: false,
                                Arguments: [Expr.Fun
                                {
                                    SelfName: null, Clauses: [
                                        { Guard: null, Patterns: [], Body: Expr.Call { Module: null, DynamicRemote: false } target }
                                ]
                                } closure]
                            } spawn
                        },
                        ..,
                        Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable received
                                ]
                                }], Body: var completion
                            }, ..
                        ]
                        } receive
                    ]
                    } sequence
                } || !DistinctBindings(
                    input,
                    constant,
                    parent,
                    token,
                    child
                )
                || !IsReceiverSelf(current) || !owner.ResolvesErlangBif(fresh) || !owner.ResolvesErlangBif(spawn)
                || !HasOrdinaryClosedTryTarget(target) || received.Name != token.Name
                || !MatchesVariables(
                    target.Arguments,
                    parent,
                    token,
                    input,
                    constant
                ))
            {
                return null;
            }

            (Expr.Call, Term, TaggedExit, Expr.Call, Term)? watch = null;
            if (sequence.Items.Count == 5 && receive.Clauses.Count == 2)
            {
                if (sequence.Items[3] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable handle,
                        Value: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Variable observed]
                        } monitor
                    } || !DistinctBindings(
                        input,
                        constant,
                        parent,
                        token,
                        child,
                        handle
                    )
                    || observed.Name != child.Name || !owner.ResolvesErlangBif(monitor)
                    || ReadTaggedExit(receive.Clauses[1], [input.Name, constant.Name, parent.Name, token.Name, child.Name, handle.Name])
                        is not { } exit || exit.Subject != handle.Name
                    || completion is not Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Demonitor, Arguments: [Expr.Variable linked, var options]
                        } cancel, var reply
                    ]
                    } || linked.Name != handle.Name || !owner.ResolvesErlangBif(cancel)
                    || !AttributeLiteral.TryNormalizeConstant(options, out var setting))
                {
                    return null;
                }

                completion = reply;
                watch = (monitor, kind.Value, exit, cancel, setting);
            }
            else if (sequence.Items.Count != 4 || receive.Clauses.Count != 1)
            {
                return null;
            }

            if (completion is not Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable pid] } || pid.Name != child.Name)
            {
                return null;
            }

            return new(
                key,
                input,
                constant,
                parent,
                token,
                closure,
                spawn,
                target,
                tag,
                success,
                watch
            );
        }

        private bool TryEmitSpawnTickets(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var first, var last]
                || ReadSpawnTicket(first) is not { } firstPlan || ReadSpawnTicket(last) is not { } lastPlan
                || firstPlan.Key.Equals(lastPlan.Key) || owner.ReadStructuralEntryAtoms((function.Name, function.Arity), 0) is not { } keys
                || !keys.SetEquals([firstPlan.Key, lastPlan.Key])
                || owner.ReadStructuralEntryAtoms((function.Name, function.Arity), 2) is not { Count: 1 } constants)
            {
                return false;
            }

            int second = Label();
            owner.EmitAtomTest(0, firstPlan.Key.Name, second);
            EmitSpawnTicket(firstPlan, constants.Single());
            Mark(second);
            EmitSpawnTicket(lastPlan, constants.Single());

            return true;
        }

        private void EmitSpawnTicket(SpawnTicket ticket, Atom constant)
        {
            bool monitored = ticket.Watch is not null;
            int size = monitored ? 4 : 3;
            int token = size - 1;
            int caller = size - 2;
            int marker = monitored ? caller : 0;
            EmitFrameAllocation(2, size);
            if (monitored)
            {
                EmitFrameInitialization(0, caller);
            }

            SaveOutgoingX(1, token);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(YRegisterTag, caller);
            if (!monitored)
            {
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            }

            Call(ErlangModuleNames.Module, AutoImportNames.MakeRef, 0);
            EmitSpawnEnvironment(
                ticket,
                constant,
                token,
                caller
            );
            if (!monitored)
            {
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
            }

            SaveOutgoingX(0, token);
            EmitFrameInitialization(monitored ? caller : 0, token);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(ticket.Spawn with { Module = ErlangModuleNames.Module }, location);
            if (monitored)
            {
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            }

            SaveOutgoingX(0, 1);
            if (ticket.Watch is { } observed)
            {
                owner.EmitOrderedTailMoves([(1, 0)], [(0, observed.Category)]);
                at = EmitBranchCall(observed.Monitor with { Module = ErlangModuleNames.Module }, at);
                SaveOutgoingX(0, 0);
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.Op(ReceiveMarkerUse, YRegisterTag, token);
            }

            int scan = Label();
            int retry = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            if (ticket.Watch is { } watch)
            {
                // The first arm uses the pre-spawn token and the second the
                // monitor. Messages sent before monitor creation must survive.
                int acknowledged = Label();
                int down = Label();
                owner.EmitTupleArityDispatch(retry, [(2, acknowledged), (watch.Exit.Width, down)]);
                Mark(down);
                EmitTaggedExit(
                    watch.Exit,
                    retry,
                    0,
                    ReferenceTypeBits,
                    size,
                    knownWidth: true,
                    clearMarker: true
                );
                Mark(acknowledged);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitAtomTest(1, ticket.Tag.Name, retry);
                EmitReceiveCompare(
                    0,
                    token,
                    retry,
                    reference: true
                );
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(watch.Options, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    token
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    caller
                );
                EmitRangeTrim(caller, 2);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(watch.Cancel with { Module = ErlangModuleNames.Module }, at);
                Return(1, 0, 2);
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    2,
                    ticket.Tag,
                    retry
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitReceiveCompare(
                    0,
                    token,
                    retry,
                    reference: true
                );
                Return(token, 1, size);
            }

            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            void Return(int handle, int process, int frame)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.Op(ReceiveMarkerClear, YRegisterTag, handle);
                if (!monitored)
                {
                    owner.instructions.WriteByte(RemoveMessage);
                }

                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(ticket.Success);
                owner.Operand(YRegisterTag, process);
                owner.EmitFrameReturn(frame);
            }
        }

        private void EmitSpawnEnvironment(
            SpawnTicket ticket,
            Atom constant,
            int argumentSlot,
            int parentSlot
        )
        {
            var previous = variables;
            var order = entryCaptureOrder;
            try
            {
                variables = new(StringComparer.Ordinal)
                {
                    [ticket.Argument.Name] = argumentSlot,
                    [ticket.Parent.Name] = parentSlot
                };
                entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [ticket.Argument.Name] = 0,
                    [ticket.Constant.Name] = 1,
                    [ticket.Parent.Name] = 2,
                    [ticket.Reference.Name] = 3
                };
                owner.EmitClosureAllocation(entryCaptureOrder.Count, 1, 1);
                EmitGeneralClosure(
                    ticket.Closure,
                    heapChecked: true,
                    destination: 1,
                    captureConstants: new Dictionary<string, Term> { [ticket.Constant.Name] = constant },
                    captureRegisters: new Dictionary<string, int> { [ticket.Reference.Name] = 0 }
                );
                // Keep every capture in the environment. Only the unshadowed
                // body of this immediate zero-argument spawn can use its literal.
                var lifted = owner.closures[^1];
                var definition = lifted.General!;
                var arguments = ticket.Target.Arguments.Select(argument =>
                    argument is Expr.Variable variable && variable.Name == ticket.Constant.Name
                        ? new Expr.Literal(constant)
                        : argument).ToArray();
                var body = ticket.Target with { Arguments = arguments };
                var clause = definition.Clauses.Single() with { Body = body };
                owner.closures[^1] = lifted with
                {
                    General = definition with { Clauses = [clause] },
                    ForwardDefinitionOrder = true
                };
            }
            finally
            {
                variables = previous;
                entryCaptureOrder = order;
            }
        }
    }
}
