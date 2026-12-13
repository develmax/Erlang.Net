using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record QueueState(
            string Name,
            Pattern.Variable Id,
            Pattern.Variable Pair,
            Pattern.Variable Count,
            Pattern.Variable Iterator,
            Pattern.Variable Active,
            Pattern.Variable Queue,
            Pattern.Variable Delay
        )
        {
            public bool Fresh(params Pattern.Variable[] values) =>
                DistinctBindings([Id, Pair, Count, Iterator, Active, Queue, Delay, .. values.Where(p => !IsWildcard(p))]);

            public bool Same(Expr expression) => expression is Expr.Call
            {
                Module: null, DynamicRemote: false,
                Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c, Expr.Variable d]
            } call
                && call.Function == Name && a.Name == Id.Name && b.Name == Pair.Name && c.Name == Active.Name && d.Name == Queue.Name;
        }

        private sealed record Completion(
            Expr.Call Check,
            Expr.Binary Decrement,
            Term End,
            Expr.Call Finish,
            Expr.Binary? Release,
            Expr.Call Again
        );

        private sealed record QueueLoop(
            QueueState State,
            Atom Idle,
            Term Timeout,
            Term Forever,
            Atom Notify,
            Integer Empty,
            Expr.Call Switch,
            Atom Item,
            Atom Kind,
            Atom Success,
            Completion Standard,
            Completion Limited,
            Expr.Call RunNext,
            Expr.Binary Reduce,
            long Maximum,
            Expr.Call Start,
            Expr.Binary Increase,
            Expr.Call Defer,
            Expr.Call Exit,
            Term Error,
            Atom Command,
            Expr.Call Apply,
            Atom Query,
            Expr.Binary Reply,
            Integer Zero,
            Term Yes,
            Term No,
            Expr.Call Sleep,
            Term[] Arguments
        );

        private bool IsCursorSeed(Expr.Call seed)
        {
            if (seed is not { DynamicRemote: false, Module: null, Arguments.Count: 3 }
                || owner.IsDeclaredNative((seed.Function, 3)) || !localFunctions.TryGetValue((seed.Function, 3), out var wrapper)
                || wrapper.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable i, Pattern.Variable s, Pattern.Variable n],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable a, Expr.Variable b, Expr.Variable c, Expr.Literal { Value: Integer }]
                        } advance
                    }]
                || !DistinctBindings(i, s, n) || i.Name != a.Name || s.Name != b.Name || n.Name != c.Name
                || !localFunctions.TryGetValue((advance.Function, 4), out var recur))
            {
                return false;
            }

            return ReadCursorAdvance(recur) is { Size: 4 };
        }

        private Completion? ReadQueueCompletion(
            QueueState s,
            Expr body,
            bool release,
            Expr.Call finish
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable id, Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Variable count,
                            Right: Expr.Literal { Value: Integer }
                        } decrement, Expr.Variable it]
                    } check,
                    Clauses: [
                    { Guard: null, Patterns: [var literal], Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } done },
                    {
                        Guard: null, Patterns: [Pattern.Variable pair], Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable same, Expr.Variable next, var change, var work]
                        } loop
                    }]
                }
                || id.Name != s.Id.Name || it.Name != s.Iterator.Name || count.Name != s.Count.Name
                || same.Name != s.Id.Name || !s.Fresh(pair) || IsWildcard(pair) || next.Name != pair.Name
                || loop.Function != s.Name || finish.Function != done.Function
                || ReadClosedTuplePatternLiteral(literal) is not TupleTerm end
                || !localFunctions.TryGetValue((check.Function, 3), out var producer)
                || ReadCursorAdvance(producer) is not { Size: 3 })
            {
                return null;
            }

            if (release)
            {
                return change is Expr.Binary
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Variable active,
                    Right: Expr.Literal { Value: Integer }
                } subtract && active.Name == s.Active.Name && IsNilExpression(work)
                    ? new(
                        check,
                        decrement,
                        end,
                        done,
                        subtract,
                        loop
                    ) : null;
            }

            return change is Expr.Variable n && n.Name == s.Active.Name && work is Expr.Variable items && items.Name == s.Queue.Name
                ? new(
                    check,
                    decrement,
                    end,
                    done,
                    null,
                    loop
                ) : null;
        }

        private QueueLoop? ReadQueueLoop(FunctionDefinition function)
        {
            if (function.Arity != 4 || owner.IsDeclaredNative((function.Name, 4)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable id, AliasPattern info, Pattern.Variable active, Pattern.Variable queue],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable delay, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test,
                                        Right: Expr.Literal { Value: Atom idle }
                                    }, Body: Expr.Literal timeout
                                },
                                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal infinity }]
                            }
                        },
                        Expr.Receive
                        {
                            Timeout: Expr.Variable wait, After: Expr.Call
                            {
                                Module: ErlangModuleNames.Module,
                                Function: HibernateFunction, DynamicRemote: false, Arguments.Count: 3
                            } sleep,
                            Clauses: [var initial, var one, var two, var three, var four, var five, var six, var command, var query,
                            { Guard: null, Patterns: [Pattern.Variable ignored], Body: var retry }]
                        }]
                    }
                }]
                || !TryReadPatternAlias(info, out var pair, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable count, Pattern.Variable iterator] }
                || !DistinctBindings(
                    id,
                    pair,
                    count,
                    iterator,
                    active,
                    queue,
                    delay
                ) || wait.Name != delay.Name || test.Name != id.Name)
            {
                return null;
            }

            var state = new QueueState(
                function.Name,
                id,
                pair,
                count,
                iterator,
                active,
                queue,
                delay
            );
            if (!state.Fresh(ignored) || !state.Same(retry)
                || initial is not
                {
                    Patterns: [Pattern.Literal { Value: Atom notify }], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: Expr.Variable n,
                        Right: Expr.Literal { Value: Integer zero }
                    }, Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } finish
                }
                || n.Name != count.Name || !entries.ContainsKey((finish.Function, 0))
                || one is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom item },
                    Pattern.Tuple { Items: [Pattern.Variable ownerId, Pattern.Literal { Value: Atom kind }, Pattern.Variable free] },
                    Pattern.Literal { Value: Atom success }]
                    }]
                }
                || ownerId.Name != id.Name || !state.Fresh(free) || ReadQueueCompletion(
                    state,
                    one.Body,
                    false,
                    finish
                ) is not { } first
                || !AcceptsCompletion(two, true) || ReadQueueCompletion(
                    state,
                    two.Body,
                    true,
                    finish
                ) is not { } second
                || !AcceptsCompletion(three, false)
                || three.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.List
                        {
                            Items: [Pattern.Tuple { Items: [Pattern.Variable destination, Pattern.Variable work] }],
                            Tail: Pattern.Variable tail
                        }, Value: Expr.Variable jobs
                    },
                    Expr.Call { Arguments: [Expr.Variable to, Expr.Variable context, Expr.Variable task] } run,
                    Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable same, Expr.Tuple
                        {
                            Items: [Expr.Binary
                            {
                                Operator: ErlangOperators.Minus,
                                Left: Expr.Variable current, Right: Expr.Literal { Value: Integer }
                            } reduce, Expr.Variable it]
                        },
                            Expr.Variable preserved, Expr.Variable more]
                    } pop]
                }
                || !state.Fresh(destination, work, tail) || !DistinctBindings(destination, work, tail)
                || three.Patterns.SelectMany(Semantics.Variables).Any(v => v == destination.Name || v == work.Name || v == tail.Name)
                || jobs.Name != queue.Name || to.Name != destination.Name || context.Name != id.Name || task.Name != work.Name
                || !TryResolveOrdinaryCallTarget(run, out _) || pop.Function != function.Name || same.Name != id.Name
                || current.Name != count.Name || it.Name != iterator.Name || preserved.Name != active.Name || more.Name != tail.Name)
            {
                return null;
            }

            if (four.Guard is not Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable size, Right: Expr.Literal { Value: Integer limit } }
                || size.Name != active.Name || limit.Value <= long.MinValue || limit.Value > long.MaxValue
                || !AcceptsJob(four, out var p, out var w)
                || four.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [Expr.Variable peer, Expr.Variable token, Expr.Variable action] } submit,
                    Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b,
                        Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable used, Right: Expr.Literal { Value: Integer } } increase,
                        Expr.Variable d]
                    } push]
                }
                || peer.Name != p || action.Name != w || token.Name != id.Name || !TryResolveOrdinaryCallTarget(submit, out _)
                || push.Function != function.Name || a.Name != id.Name || b.Name != pair.Name || used.Name != active.Name || d.Name != queue.Name
                || five.Guard is not null || !AcceptsJob(five, out var x, out var y)
                || five.Body is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable e, Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable f, Expr.Variable g, Expr.Variable h]
                    } defer, Expr.Variable i,
                    Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable j, Expr.Variable k] }], Tail: Expr.Variable l }]
                } enqueue
                || enqueue.Function != function.Name || e.Name != id.Name || f.Name != id.Name || g.Name != count.Name
                || h.Name != iterator.Name || i.Name != active.Name || j.Name != x || k.Name != y || l.Name != queue.Name
                || defer.Function != first.Check.Function || second.Check.Function != defer.Function
                || six is not
                {
                    Guard: null, Patterns: [AliasPattern alias], Body: Expr.Call
                    { Arguments: [Expr.Tuple { Items: [Expr.Literal error, Expr.Variable original] }] } exit
                }
                || !TryResolveOrdinaryCallTarget(exit, out _, true) || !TryReadPatternAlias(alias, out var msg, out var message)
                || !state.Fresh(msg) || IsWildcard(msg) || msg.Name != original.Name
                || message is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom marker }, Pattern.Tuple
                    {
                        Items: [
                    Pattern.Variable identity, var any, var ignoredJob]
                    }, var payload]
                }
                || marker.Name != item.Name || identity.Name != id.Name || !IsWildcard(any) || !IsWildcard(ignoredJob) || !IsWildcard(payload))
            {
                return null;
            }

            if (command is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom cmd },
                    Pattern.Variable u, Pattern.Variable v, Pattern.Variable r]
                    }],
                    Body: Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Variable u1, Expr.Variable v1, Expr.Variable r1] } apply, var go] }
                }
                || !state.Fresh(u, v, r) || !DistinctBindings(u, v, r) || u.Name != u1.Name || v.Name != v1.Name || r.Name != r1.Name
                || !TryResolveOrdinaryCallTarget(apply, out _) || !state.Same(go)
                || query is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ask }, Pattern.Variable key, Pattern.Variable address] }],
                    Guard: Expr.GuardAlternatives { Items: [Expr.Call pid, Expr.Call reference] },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable recipient, Right: Expr.Tuple
                            {
                                Items: [Expr.Variable replyKey, Expr.If
                                {
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                            Left: Expr.Variable pending, Right: Expr.Literal { Value: Integer cutoff }
                                        }, Body: Expr.Literal yes
                                    },
                                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal no }]
                                }]
                            }
                        } reply,
                        var resume]
                    }
                }
                || !state.Fresh(key, address) || !DistinctBindings(key, address) || item.Name == ask.Name || !state.Same(resume)
                || recipient.Name != address.Name || key.Name != replyKey.Name || pending.Name != count.Name
                || !IsTypeCheck(pid, AutoImportNames.IsPid, address.Name) || !IsTypeCheck(reference, AutoImportNames.IsReference, address.Name))
            {
                return null;
            }

            var arguments = new Term[3];
            for (int index = 0; index < arguments.Length; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(sleep.Arguments[index], out arguments[index]))
                {
                    return null;
                }
            }

            var edges = new[] { first.Again, second.Again, pop, push, enqueue, go, resume, retry };
            if (!HasOnlyLocalCalls(function, 4, ExternalSeed))
            {
                return null;
            }

            return new(
                state,
                idle,
                timeout.Value,
                infinity.Value,
                notify,
                zero,
                finish,
                item,
                kind,
                success,
                first,
                second,
                run,
                reduce,
                (long)limit.Value - 1,
                submit,
                increase,
                defer,
                exit,
                error.Value,
                cmd,
                apply,
                ask,
                reply,
                cutoff,
                yes.Value,
                no.Value,
                sleep,
                arguments
            );

            bool ExternalSeed(FunctionDefinition caller, Expr.Call call)
            {
                if (edges.Any(edge => ReferenceEquals(edge, call)))
                {
                    return true;
                }

                if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[2], out Term countValue) || countValue is not Integer
                    || !IsNilExpression(call.Arguments[3]))
                {
                    return false;
                }

                if (AttributeLiteral.TryNormalizeConstant(call.Arguments[0], out Term firstArg) && firstArg is Atom
                    && AttributeLiteral.TryNormalizeConstant(call.Arguments[1], out Term pairValue) && pairValue is TupleTerm { Items: [Integer, _] })
                {
                    return true;
                }

                return ReadCursorStart(caller) is { } seed && ReferenceEquals(seed.Begin, call) && IsCursorSeed(seed.Seed);
            }

            bool AcceptsJob(Clause row, out string peerName, out string taskName)
            {
                peerName = taskName = string.Empty;
                if (row.Patterns is not [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom label },
                    Pattern.Tuple { Items: [Pattern.Variable matched, Pattern.Literal { Value: Atom which }, Pattern.Variable who] },
                    Pattern.Variable request]
                    }] || label.Name != item.Name || matched.Name != id.Name || kind.Name != which.Name
                    || !state.Fresh(who, request) || !DistinctBindings(who, request))
                {
                    return false;
                }

                peerName = who.Name;
                taskName = request.Name;

                return true;
            }

            bool AcceptsCompletion(Clause row, bool empty)
            {
                if (row.Patterns is not [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom label },
                        Pattern.Tuple { Items: [Pattern.Variable matched, Pattern.Variable which, Pattern.Variable ignoredValue] },
                        Pattern.Literal { Value: Atom status }]
                    }]
                    || label.Name != item.Name || matched.Name != id.Name || status.Name != success.Name
                    || !state.Fresh(which, ignoredValue) || IsWildcard(which))
                {
                    return false;
                }

                var guard = row.Guard;
                if (empty)
                {
                    if (guard is not Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Variable pendingQueue, Right: var nil
                            }
                        } andAlso
                        || pendingQueue.Name != queue.Name || !IsNilExpression(nil))
                    {
                        return false;
                    }

                    guard = andAlso.Right;
                }

                return guard is Expr.Binary
                {
                    Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                    Left: Expr.Variable arg, Right: Expr.Literal { Value: Atom excluded }
                }
                    && arg.Name == which.Name && excluded.Name == kind.Name;
            }
        }

        private bool HasLoopCounterSeeds(FunctionDefinition function)
        {
            return HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
                ReadQueueLoop(caller) is { } loop && (ReferenceEquals(call, loop.Standard.Check)
                    || ReferenceEquals(call, loop.Limited.Check) || ReferenceEquals(call, loop.Defer))
            );
        }

        private bool TryEmitQueueLoop(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || ReadQueueLoop(function) is not { } plan)
            {
                return false;
            }

            int target = owner.LocalCallTarget(function.Name, 4, entries[(function.Name, 4)]);
            int waitLong = Label();
            int timeoutReady = Label();
            int loop = Label();
            int command = Label();
            int tagged = Label();
            int query = Label();
            int reference = Label();
            int respond = Label();
            int busy = Label();
            int post = Label();
            int work = Label();
            int alternate = Label();
            int complete = Label();
            int decrement = Label();
            int dequeue = Label();
            int unrecognized = Label();
            int attempt = Label();
            int delay = Label();
            int invalid = Label();
            int notification = Label();
            int skip = Label();
            int wait = Label();

            // The external edges supply a fresh reference or an atom, a pair
            // headed by an integer, an integer activity count and an empty
            // queue. Every validated back edge preserves all four invariants.
            EmitBranchFrame(4, 3);
            owner.EmitAtomTest(
                0,
                plan.Idle.Name,
                waitLong,
                AtomTypeBits | ReferenceTypeBits
            );
            owner.EmitConstant(plan.Timeout, 2, YRegisterTag);
            JumpTo(timeoutReady);
            Mark(waitLong);
            owner.EmitConstant(plan.Forever, 2, YRegisterTag);
            Mark(timeoutReady);
            SaveRequestField(1, 0, 1);
            SaveRequestField(1, 1, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(3, tagged), (4, command)], typeFailure: notification);

            Mark(command);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Command.Name, skip);
            Remove();
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(0, 3, 0);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitRangeTrim(3, 4);
            EmitBranchCall(plan.Apply, location);
            Resume(4);

            Mark(tagged);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            if (CompareAtoms(plan.Item, plan.Query) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    skip,
                    plan.Item.Name,
                    work,
                    plan.Query.Name,
                    query
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    skip,
                    plan.Query.Name,
                    query,
                    plan.Item.Name,
                    work
                );
            }

            Mark(query);
            owner.Op(IsPid, LabelTag, reference);
            owner.Operand(XRegisterTag, 3);
            JumpTo(respond);
            Mark(reference);
            owner.Op(IsReference, LabelTag, skip);
            owner.Operand(XRegisterTag, 3);
            Mark(respond);
            MovePair();
            Remove();
            CountEquals(plan.Zero, busy);
            owner.EmitConstant(plan.Yes, 2);
            JumpTo(post);
            Mark(busy);
            owner.EmitConstant(plan.No, 2);
            Mark(post);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitRangeTrim(3, 4);
            var at = location;
            owner.EmitArithmeticLine(plan.Reply.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            Resume(4);

            Mark(work);
            EmitTupleArityGuard(2, 3, skip);
            owner.EmitTuplePart(2, 0, 1);
            owner.EmitTuplePart(2, 1, 4);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitAtomTest(4, plan.Kind.Name, alternate);
            owner.EmitAtomTest(3, plan.Success.Name, unrecognized);
            MatchIdentity();
            HandleCompletion(plan.Standard, false);

            Mark(alternate);
            owner.EmitAtomTest(3, plan.Success.Name, unrecognized);
            MatchIdentity();
            owner.Op(IsNil, LabelTag, dequeue);
            owner.EmitTypedRegister(3, ProperListTypeBits, registerTag: YRegisterTag);
            ExcludeInitial();
            HandleCompletion(plan.Limited, true);
            Mark(complete);
            EmitTailLocal(owner.LocalCallTarget(plan.Switch.Function, 0, entries[(plan.Switch.Function, 0)]), 0, 7);
            Mark(decrement);
            Arithmetic(
                plan.Limited.Release!,
                4,
                1,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 3);
            ReloadOutgoingY(6, 0);
            EmitTailLocal(target, 4, 7);

            // Only the nonempty complement of the nil row reaches the pop.
            Mark(dequeue);
            ExcludeInitial();
            Remove();
            owner.Op(GetList, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 5);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(6, 1);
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
            EmitRangeTrim(2, 5);
            EmitBranchCall(plan.RunNext, location);
            Arithmetic(
                plan.Reduce,
                0,
                0,
                0
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(4, 0);
            EmitTailLocal(target, 4, 5);

            Mark(unrecognized);
            owner.EmitAtomTest(4, plan.Kind.Name, invalid);
            Mark(attempt);
            MatchIdentity();
            owner.Op(IsGreaterOrEqual, LabelTag, delay);
            owner.LiteralOperand(Term.I(plan.Maximum));
            owner.EmitTypedRegister(4, IntegerTypeBits, registerTag: YRegisterTag);
            MovePair();
            Remove();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(6, 1);
            EmitRangeTrim(3, 4);
            EmitBranchCall(plan.Start, location);
            Arithmetic(
                plan.Increase,
                1,
                0,
                2,
                plan.Maximum
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitTailLocal(target, 4, 4);

            Mark(delay);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(3, 5);
            Remove();
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 5);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(plan.Defer, location);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(4, 0);
            EmitTailLocal(target, 4, 5);

            Mark(invalid);
            MatchIdentity();
            EmitOwnedRecordHeap(3, 1);
            Remove();
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Error);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(plan.Exit, 7, location);
            Mark(notification);
            owner.EmitAtomTest(0, plan.Notify.Name, skip);
            CountEquals(plan.Empty, skip);
            Remove();
            EmitTailLocal(owner.LocalCallTarget(plan.Switch.Function, 0, entries[(plan.Switch.Function, 0)]), 0, 7);
            Mark(skip);
            Remove();
            Resume(7);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, loop);
            owner.Operand(YRegisterTag, 2);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(plan.Arguments[1], 1);
            owner.EmitConstant(plan.Arguments[2], 2);
            owner.EmitConstant(plan.Arguments[0], 0);
            EmitBranchTail(plan.Sleep, 7, location);

            return true;

            void MovePair()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 3);
            }

            void Remove() => owner.instructions.WriteByte(RemoveMessage);

            void Resume(int frame)
            {
                for (int i = 3; i >= 0; i--)
                {
                    ReloadOutgoingY(frame - i - 1, i);
                }

                EmitTailLocal(target, 4, frame);
            }

            void MatchIdentity()
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(6, AtomTypeBits | ReferenceTypeBits, registerTag: YRegisterTag);
            }

            void ExcludeInitial()
            {
                owner.Op(ExactNotEqualTest, LabelTag, attempt);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(plan.Kind);
            }

            void CountEquals(Integer count, int failure)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
                owner.LiteralOperand(count);
            }

            void Arithmetic(
                Expr.Binary op,
                int slot,
                int live,
                int destination,
                long? upper = null
            )
            {
                var previous = location;
                owner.EmitArithmeticLine(op.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, op.Operator, 2));
                owner.EmitTypedRegister(
                    slot,
                    IntegerTypeBits,
                    upper: upper,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(((Expr.Literal)op.Right).Value);
                owner.Operand(XRegisterTag, destination);
            }

            void HandleCompletion(Completion completion, bool release)
            {
                Remove();
                Arithmetic(
                    completion.Decrement,
                    1,
                    0,
                    1
                );
                ReloadOutgoingY(0, 2);
                owner.EmitSlotKills(release ? [0, 1, 2, 3, 5] : [0, 1, 2, 5]);
                ReloadOutgoingY(6, 0);
                EmitBranchCall(completion.Check, new BeamSourceLocation(location.File, completion.Decrement.SourceLine));
                owner.Op(release ? ExactEqualTest : ExactNotEqualTest, LabelTag, release ? decrement : complete);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.LiteralOperand(completion.End);
                if (!release)
                {
                    ReloadOutgoingY(4, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(3, 3);
                    ReloadOutgoingY(6, 0);
                    EmitTailLocal(target, 4, 7);
                }
            }
        }

        private sealed record CursorAdvance(
            int Size,
            Atom? Empty,
            Term? Immediate,
            Expr.Case Choice,
            Expr.Call Read,
            Atom End,
            Term Done,
            Expr.Call Effect,
            Term Extra,
            Expr.Binary Increment,
            Integer Stride,
            Expr.Call? Recur
        );

        private CursorAdvance? ReadCursorAdvance(FunctionDefinition function)
        {
            if (function.Arity is not (3 or 4) || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [var initial,
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom end }],
                            Body: Expr.Tuple { Items: [Expr.Variable result, var done] }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable item, Pattern.Variable next] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Call { Arguments: [Expr.Variable element, Expr.Variable value, var extra] } effect,
                                var continuation]
                            }
                        }]
                    } choice
                } step]
                || !HasUnconditionalParameters(step) || !DistinctBindings([.. step.Patterns.Cast<Pattern.Variable>(), item, next])
                || item.Name != element.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) && read is not
                { Module: ErlangModuleNames.Module, DynamicRemote: false, Function: "processes_next" }
                || !AttributeLiteral.TryNormalizeConstant(extra, out Term constant) || !AttributeLiteral.TryNormalizeConstant(done, out Term terminal))
            {
                return null;
            }

            var args = step.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            Atom? empty = null;
            Term? immediate = null;
            Expr.Call? recur = null;
            Expr delta;
            if (args.Length == 3)
            {
                if (initial is not
                    {
                        Guard: null, Patterns: [Pattern.Variable unused, Pattern.Variable a, Pattern.Literal { Value: Atom tag }],
                        Body: Expr.Tuple { Items: [Expr.Variable b, var marker] }
                    }
                    || !DistinctBindings(a) || unused.Name == a.Name || a.Name != b.Name
                    || !AttributeLiteral.TryNormalizeConstant(marker, out Term fixedMarker)
                    || args[2] != input.Name || args[0] != value.Name || args[1] != result.Name
                    || continuation is not Expr.Tuple { Items: [var increment, Expr.Variable advanced] } || advanced.Name != next.Name)
                {
                    return null;
                }

                empty = tag;
                immediate = fixedMarker;
                delta = increment;
            }
            else
            {
                if (initial is not
                    {
                        Patterns: [Pattern.Variable it, Erlang.Pattern.Variable, Pattern.Variable bound, Pattern.Variable count],
                        Guard: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable n, Right: Expr.Variable limit },
                        Body: Expr.Tuple { Items: [Expr.Variable number, Expr.Variable iter] }
                    }
                    || !HasUnconditionalParameters(initial) || !DistinctBindings(it, bound, count)
                    || count.Name != n.Name || bound.Name != limit.Name || count.Name != number.Name || it.Name != iter.Name
                    || args[0] != input.Name || args[1] != value.Name || args[3] != result.Name
                    || continuation is not Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable advanced, Expr.Variable state, Expr.Variable stop, var increment]
                    } repeat
                    || repeat.Function != function.Name || advanced.Name != next.Name || state.Name != args[1] || stop.Name != args[2])
                {
                    return null;
                }

                recur = repeat;
                delta = increment;
            }

            if (delta is not Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer stride } } add
                || previous.Name != result.Name)
            {
                return null;
            }

            return new(
                args.Length,
                empty,
                immediate,
                choice,
                read,
                end,
                terminal,
                effect,
                constant,
                add,
                stride,
                recur
            );
        }

        private bool TryEmitCursorCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 0)
            {
                return TryEmitPairedCursorStart(function);
            }

            if (function.Arity == 3 && TryEmitProtectedSendResult(function))
            {
                return true;
            }

            if (ReadCursorAdvance(function) is not { } plan)
            {
                return false;
            }

            bool looping = plan.Recur is not null;
            bool positive = looping && owner.ReadClosedIntegerRecurrence(
                function,
                3,
                localFunctions,
                zeroSeededNonnegative: true
            );
            bool integer = positive || owner.HasIntegerEntryFact((function.Name, function.Arity), looping ? 3 : 1) || !looping && HasLoopCounterSeeds(function);
            int enter = Label();
            int terminal = Label();
            int bad = Label();
            if (looping)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, enter);
                Counter(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                EmitOwnedRecordHeap(3, 4);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitAtomTest(2, plan.Empty!.Name, enter);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(plan.Immediate!);
            }

            owner.instructions.WriteByte(Return);
            Mark(enter);
            EmitFrameAllocation(plan.Size, plan.Size);
            EmitFrameInitialization(0, 1);
            for (int i = 1; i < plan.Size; i++)
            {
                SaveOutgoingX(plan.Size - i - (looping ? 0 : 1), i);
            }

            if (!looping)
            {
                owner.MoveToX0(XRegisterTag, 2);
            }

            var at = EmitBranchCall(plan.Read, location);
            owner.Op(IsTuple, LabelTag, terminal);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.EmitConstant(plan.Extra, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(plan.Size - 1, 1);
            if (!looping)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 2);
            }

            at = EmitBranchCall(plan.Effect, at);
            owner.EmitArithmeticLine(plan.Increment.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Increment.Operator, 2));
            Counter(YRegisterTag, looping ? 1 : 0);
            owner.LiteralOperand(plan.Stride);
            owner.Operand(XRegisterTag, looping ? 3 : 0);
            if (looping)
            {
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 4, entries[(function.Name, 4)]), 4, 4);
            }
            else
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.EmitFrameReturn(2);
            }

            Mark(terminal);
            owner.EmitAtomTest(0, plan.End.Name, bad);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(plan.Done);
            owner.EmitFrameReturn(plan.Size);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;

            void Counter(int tag, int index)
            {
                if (integer)
                {
                    owner.EmitTypedRegister(
                        index,
                        IntegerTypeBits,
                        positive ? 0 : null,
                        registerTag: tag
                    );
                }
                else
                {
                    owner.Operand(tag, index);
                }
            }
        }

        private bool TryEmitProtectedSendResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable to, Pattern.Variable key, Pattern.Variable value],
                    Body: Expr.Try
                    {
                        Clauses: [], After: null,
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call { Arguments: [var marker, Expr.Variable arg] } invoke },
                            var success, Expr.Literal accepted]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items.Count: 3 } tuple],
                                Body: Expr.Sequence { Items: [var fallback, Expr.Literal failed] }
                            }]
                    }
                }]
                || !DistinctBindings(
                    to,
                    key,
                    value,
                    result
                ) || arg.Name != value.Name
                || !tuple.Items.All(p => IsWildcard(p) || p is Erlang.Pattern.Any)
                || !AttributeLiteral.TryNormalizeConstant(marker, out Term mode)
                || !TryResolveOrdinaryCallTarget(invoke, out _) && !(invoke.Function == AutoImportNames.ProcessFlag && owner.ResolvesErlangBif(invoke))
                || SendValue(success, to.Name, key.Name) is not { Right: Expr.Tuple { Items: [_, Expr.Variable use] } } sent
                || result.Name != use.Name || SendValue(fallback, to.Name, key.Name) is not
                { Right: Expr.Tuple { Items: [_, Expr.Literal error] } } alternative)
            {
                return false;
            }

            int caught = Label();
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, caught);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(mode, 0);
            var at = EmitBranchCall(invoke, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            owner.EmitArithmeticLine(sent.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.Op(TryEnd, YRegisterTag, 2);
            owner.EmitConstant(accepted.Value, 0);
            owner.EmitFrameReturn(3);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 2);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(error.Value);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(3, 0);
            at = location;
            owner.EmitArithmeticLine(alternative.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(failed.Value, 0);
            owner.EmitFrameReturn(0);

            return true;

            static Expr.Binary? SendValue(Expr expression, string destination, string name)
            {
                if (expression is Expr.Match { Pattern: var ignored } match && IsWildcard(ignored))
                {
                    expression = match.Value;
                }

                return expression is Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                    Right: Expr.Tuple { Items: [Expr.Variable field, _] }
                } send
                    && recipient.Name == destination && field.Name == name ? send : null;
            }
        }

        private sealed record CursorStart(
            Expr.Call Trigger,
            Expr.Case Decision,
            Expr.Call Fresh,
            Expr.Call Open,
            Expr.Call Limit,
            Term Key,
            Expr.Call Seed,
            Expr.Call Begin,
            Term Initial,
            Term Pending,
            Expr.Call Idle,
            Term[] Defaults
        );

        private CursorStart? ReadCursorStart(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable variable, Value: Expr.Call { Arguments: [] } trigger },
                    Expr.Case
                        {
                            Value: Expr.Variable test, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                Body: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 4 } idle
                            },
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: Pattern.Variable token, Value: Expr.Call { Function: AutoImportNames.MakeRef, Arguments: [] } fresh },
                                Expr.Match { Pattern: Pattern.Variable cursor, Value: Expr.Call { Arguments: [] } open },
                                Expr.Match { Pattern: Pattern.Variable limit, Value: Expr.Call { Arguments: [var key] } read },
                                Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable identity,
                                    Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, Expr.Variable third] } seed,
                                    var initial, var pending]
                                    } begin]
                                }
                            }]
                        } decision]
                    }
                }]
                || !DistinctBindings(
                    variable,
                    token,
                    cursor,
                    limit
                ) || variable.Name != test.Name || token.Name != identity.Name
                || cursor.Name != first.Name || token.Name != second.Name || limit.Name != third.Name
                || !owner.ResolvesErlangBif(fresh) || !TryResolveOrdinaryCallTarget(trigger, out _)
                || !TryResolveOrdinaryCallTarget(open, out _) && open is not
                { Module: ErlangModuleNames.Module, DynamicRemote: false, Function: "processes_iterator" }
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(seed, out _)
                || !entries.ContainsKey((begin.Function, 4)) || !entries.ContainsKey((idle.Function, 4))
                || !AttributeLiteral.TryNormalizeConstant(key, out var term) || !AttributeLiteral.TryNormalizeConstant(initial, out var count)
                || !AttributeLiteral.TryNormalizeConstant(pending, out var queue))
            {
                return null;
            }

            var values = new Term[4];
            for (int i = 0; i < values.Length; i++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(idle.Arguments[i], out values[i]))
                {
                    return null;
                }
            }

            return new(
                trigger,
                decision,
                fresh,
                open,
                read,
                term,
                seed,
                begin,
                count,
                queue,
                idle,
                values
            );
        }

        private bool TryEmitPairedCursorStart(FunctionDefinition function)
        {
            if (ReadCursorStart(function) is not { } start)
            {
                return false;
            }

            int enabled = Label();
            int disabled = Label();
            int failure = Label();
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(start.Trigger, location);
            owner.EmitAtomSelection(
                0,
                failure,
                ErlangBooleanAtoms.False,
                disabled,
                ErlangBooleanAtoms.True,
                enabled
            );
            Mark(enabled);
            Call(start.Fresh.Module, start.Fresh.Function, 0);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(start.Open, at);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(start.Key, 0);
            at = EmitBranchCall(start.Limit, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(start.Seed, at);
            owner.EmitConstant(start.Initial, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(start.Pending, 3);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(start.Begin.Function, 4, entries[(start.Begin.Function, 4)]), 4, 1);
            Mark(disabled);
            owner.EmitConstant(start.Defaults[2], 2);
            owner.EmitConstant(start.Defaults[1], 1);
            owner.EmitConstant(start.Defaults[3], 3);
            owner.EmitConstant(start.Defaults[0], 0);
            EmitTailLocal(owner.LocalCallTarget(start.Idle.Function, 4, entries[(start.Idle.Function, 4)]), 4, 2);
            Mark(failure);
            EmitCaseEnd(CaseSourceLocation(start.Decision));

            return true;
        }

        private sealed record TaggedProjection(Atom Tag, int Index, Dictionary<string, int> Fields);

        private static TaggedProjection? ReadTaggedProjection(Pattern.Tuple tuple, params Pattern.Variable[] inputs)
        {
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            int tag = -1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Pattern.Variable binding)
                {
                    if (!IsWildcard(binding) && (inputs.Any(p => p.Name == binding.Name) || !names.TryAdd(binding.Name, i)))
                    {
                        return null;
                    }
                }
                else if (tag < 0 && tuple.Items[i] is Pattern.Literal { Value: Atom })
                {
                    tag = i;
                }
                else
                {
                    return null;
                }
            }

            return tag < 0 ? null : new((Atom)((Pattern.Literal)tuple.Items[tag]).Value, tag, names);
        }

        private bool TryEmitTaggedHistory(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable list, Pattern.Tuple added, Pattern.Variable ignored],
                    Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Variable info] }], Tail: Expr.Variable tail }
                },
                { Guard: null, Patterns: [var empty, Pattern.Tuple skipped, Erlang.Pattern.Variable], Body: var none },
                {
                    Guard: null, Patterns: [Pattern.Variable previous, AliasPattern alias, Pattern.Variable target],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable lookup, Expr.Literal position, Expr.Variable history] } find,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [var any, Pattern.Tuple
                                { Items: [var unused, Pattern.Variable old] }, Pattern.Variable remaining]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match
                                {
                                    Pattern: Pattern.Variable change, Value: Expr.Call
                                    { Arguments: [Expr.Variable original, Expr.Variable next] } compute
                                },
                                        Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable table, Expr.Variable id] } probe } choose,
                                        Expr.Variable result]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }],
                            Body: Expr.Sequence { Items: [var warning, Expr.Variable kept] }
                        }]
                    } decision
                },
                {
                    Guard: null, Patterns: [Pattern.Variable discarded, Pattern.Tuple shortShape, Pattern.Variable extra],
                    Body: Expr.Sequence { Items: [var notify, var replacement] }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable input, Pattern.Variable nop],
                    Body: Expr.Sequence { Items: [var fallback, Expr.Variable returned] }
                }]
                || !DistinctBindings(list) || list.Name == ignored.Name || list.Name != tail.Name
                || ReadTaggedProjection(added, list, ignored) is not { } insertion
                || !insertion.Fields.TryGetValue(key.Name, out int keyIndex) || !insertion.Fields.TryGetValue(info.Name, out int infoIndex)
                || !IsEmptyListPattern(empty) || !AttributeLiteral.TryNormalizeConstant(none, out Term noResult)
                || ReadTaggedProjection(skipped) is not { Fields.Count: 0 } skip
                || !TryReadPatternAlias(alias, out var message, out var shape) || shape is not Pattern.Tuple selected
                || !DistinctBindings(previous, message, target) || history.Name != previous.Name || kept.Name != previous.Name
                || ReadTaggedProjection(
                    selected,
                    previous,
                    message,
                    target,
                    old,
                    remaining,
                    change
                ) is not { } pattern
                || !DistinctBindings(
                    previous,
                    message,
                    target,
                    old,
                    remaining,
                    change
                )
                || !pattern.Fields.TryGetValue(lookup.Name, out int field) || !pattern.Fields.TryGetValue(next.Name, out int value)
                || selected.Items.Count != skipped.Items.Count || added.Items.Count != skipped.Items.Count
                || skip.Tag.Name != pattern.Tag.Name || skip.Index != pattern.Index || insertion.Index != pattern.Index
                || !IsWildcard(any) || !IsWildcard(unused) || old.Name != original.Name || remaining.Name != result.Name
                || target.Name != table.Name || id.Name != lookup.Name
                || !ReadBooleanBranches(choose, out var yes, out var no)
                || yes is not Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c] } modify
                || no is not Expr.Call { Arguments: [Expr.Variable d, Expr.Tuple { Items: [Expr.Variable e, Expr.Variable f] }] } insert
                || a.Name != target.Name || d.Name != target.Name || b.Name != lookup.Name || e.Name != lookup.Name
                || c.Name != change.Name || f.Name != change.Name
                || new[] { find, compute, probe, modify, insert }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadListConsumer(warning) is not { Values: [Expr.Variable observed] } warn || message.Name != observed.Name
                || discarded.Name == extra.Name && !IsWildcard(discarded) || shortShape.Items.Count >= added.Items.Count
                || ReadTaggedProjection(shortShape, discarded, extra) is not { } small
                || ReadListConsumer(notify) is not { Values: [Expr.Variable detail] } notice || !small.Fields.TryGetValue(detail.Name, out int index)
                || !AttributeLiteral.TryNormalizeConstant(replacement, out Term alternative)
                || !DistinctBindings(state, input) || state.Name == nop.Name || input.Name == nop.Name || state.Name != returned.Name
                || ReadListConsumer(fallback) is not { Values: [Expr.Variable bad] } other || bad.Name != input.Name)
            {
                return false;
            }

            // Keep all three arguments intact until the overlapping [] clause
            // has been ruled out. A nested tuple mismatch is a case failure,
            // not a jump to the next top-level row.
            int width = added.Items.Count;
            int checkEmpty = Label();
            int alternatives = Label();
            int search = Label();
            int positive = Label();
            int negative = Label();
            int done = Label();
            int absent = Label();
            int shortArm = Label();
            int defaultArm = Label();
            int badPredicate = Label();
            int badResult = Label();

            owner.Op(IsTuple, LabelTag, defaultArm);
            owner.Operand(XRegisterTag, 1);
            TestTag(insertion, checkEmpty);
            EmitOwnedRecordHeap(5, 2);
            owner.EmitTuplePart(1, keyIndex, 2);
            owner.EmitTuplePart(1, infoIndex, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.instructions.WriteByte(Return);

            Mark(checkEmpty);
            owner.EmitNilTest(XRegisterTag, 0, alternatives);
            TestTag(skip, alternatives);
            owner.EmitConstant(noResult, 0);
            owner.instructions.WriteByte(Return);

            Mark(alternatives);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(LabelTag, defaultArm);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, shortShape.Items.Count);
            owner.Operand(LabelTag, shortArm);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.Operand(LabelTag, search);

            Mark(search);
            owner.EmitTuplePart(1, pattern.Index, 3);
            owner.EmitAtomTest(3, pattern.Tag.Name, defaultArm);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            SaveRequestField(1, field, 0);
            owner.EmitConstant(position.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(find, location);
            owner.Op(IsTuple, LabelTag, absent);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, badResult);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 1, 1);
            SaveRequestField(0, 2, 3);
            EmitTupleArityGuard(1, 2, badResult);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitTuplePart(
                2,
                value,
                1,
                YRegisterTag
            );
            EmitFrameInitialization(2, 3);
            var previousLocation = EmitBranchCall(compute, at);
            ReloadOutgoingY(1, 2);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            previousLocation = EmitBranchCall(probe, previousLocation);
            owner.EmitAtomSelection(
                0,
                badPredicate,
                ErlangBooleanAtoms.False,
                negative,
                ErlangBooleanAtoms.True,
                positive
            );

            Mark(positive);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(0, 3);
            EmitBranchCall(modify, previousLocation);
            JumpTo(done);
            Mark(negative);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(0, 3);
            EmitBranchCall(insert, previousLocation);
            Mark(done);
            ReloadOutgoingY(3, 0);
            owner.EmitFrameReturn(4);

            Mark(absent);
            owner.EmitAtomTest(0, missing.Name, badResult);
            EmitOwnedRecordHeap(2, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
            EmitRangeTrim(3, 1);
            EmitListConsumer(warn, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            Mark(shortArm);
            owner.EmitTuplePart(1, small.Index, 2);
            owner.EmitAtomTest(2, small.Tag.Name, defaultArm);
            EmitFrameAllocation(2, 0, 2);
            owner.EmitTuplePart(1, index, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EmitListConsumer(notice, location);
            owner.EmitConstant(alternative, 0);
            owner.EmitFrameReturn(0);

            Mark(defaultArm);
            EmitFrameAllocation(2, 1, 2);
            SaveOutgoingX(0, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitListConsumer(other, location);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(badPredicate);
            EmitCaseEnd(CaseSourceLocation(choose));
            Mark(badResult);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void TestTag(TaggedProjection plan, int label)
            {
                owner.Op(TestArity, LabelTag, label);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.EmitTuplePart(1, plan.Index, 3);
                owner.EmitAtomTest(3, plan.Tag.Name, label);
            }
        }

        private bool TryEmitMeasuredArithmetic(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } row])
            {
                return false;
            }

            return TryEmitTupleDifference(row, failure) || TryEmitWeightedList(function, row, failure)
                || TryEmitMeasuredLength(function) || TryEmitHeadSelection(row);
        }

        private void EmitNumberStep(
            Expr.Binary operation,
            int live,
            int left,
            int right,
            int destination,
            bool numericLeft,
            bool numericRight,
            ref BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
            if (numericLeft)
            {
                owner.EmitTypedRegister(left, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, left);
            }

            if (operation.Right is Expr.Literal literal)
            {
                owner.LiteralOperand(literal.Value);
            }
            else if (numericRight)
            {
                owner.EmitTypedRegister(right, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, right);
            }

            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitTupleDifference(Clause row, int failure)
        {
            if (row is not { Patterns: [Pattern.Tuple a, Pattern.Tuple b], Body: Expr.Sequence sequence }
                || sequence.Items.Count != a.Items.Count || a.Items.Count < 2 || a.Items.Count != b.Items.Count
                || a.Items.Concat(b.Items).Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var names = a.Items.Concat(b.Items).Cast<Pattern.Variable>().ToList();
            var rows = new List<(Expr.Binary Difference, Expr.Binary? Add, Expr.Binary? Scale)>();
            string? carry = null;
            for (int i = 0; i < a.Items.Count; i++)
            {
                Expr expression = sequence.Items[i];
                Expr.Binary? add = null;
                Expr.Binary? scale = null;
                string? next = null;
                if (i + 1 < a.Items.Count)
                {
                    if (expression is not Expr.Match
                        {
                            Pattern: Pattern.Variable bound, Value: Expr.Binary
                            { Operator: ErlangOperators.Multiply, Right: Expr.Literal { Value: Integer } } product
                        })
                    {
                        return false;
                    }

                    scale = product;
                    expression = product.Left;
                    next = bound.Name;
                    names.Add(bound);
                }

                if (carry is not null)
                {
                    if (expression is not Expr.Binary { Operator: ErlangOperators.Plus, Right: Expr.Variable previous } sum
                        || previous.Name != carry)
                    {
                        return false;
                    }

                    add = sum;
                    expression = sum.Left;
                }

                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.Minus,
                        Left: Expr.Variable lhs, Right: Expr.Variable rhs
                    } difference
                    || ((Pattern.Variable)b.Items[i]).Name != lhs.Name || ((Pattern.Variable)a.Items[i]).Name != rhs.Name)
                {
                    return false;
                }

                rows.Add((difference, add, scale));
                carry = next;
            }

            if (!DistinctBindings(names.ToArray()))
            {
                return false;
            }

            // Sink extraction to the first use. The two input tuples die at
            // their last field, while the partial sum occupies x2.
            EmitTupleArityGuard(0, rows.Count, failure);
            EmitTupleArityGuard(1, rows.Count, failure);
            var at = location;
            for (int i = 0; i < rows.Count; i++)
            {
                var rowPlan = rows[i];
                bool last = i + 1 == rows.Count;
                if (i == 0)
                {
                    owner.EmitTuplePart(0, i, 2);
                    owner.EmitTuplePart(1, i, 3);
                    EmitNumberStep(
                        rowPlan.Difference,
                        4,
                        3,
                        2,
                        2,
                        false,
                        false,
                        ref at
                    );
                }
                else
                {
                    int x = last ? 1 : 3;
                    int y = last ? 0 : 4;
                    int output = last ? 0 : 3;
                    owner.EmitTuplePart(1, i, x);
                    owner.EmitTuplePart(0, i, y);
                    EmitNumberStep(
                        rowPlan.Difference,
                        last ? 3 : 5,
                        x,
                        y,
                        output,
                        false,
                        false,
                        ref at
                    );
                    EmitNumberStep(
                        rowPlan.Add!,
                        last ? 3 : 4,
                        output,
                        2,
                        last ? 0 : 2,
                        true,
                        true,
                        ref at
                    );
                }

                if (rowPlan.Scale is { } product)
                {
                    EmitNumberStep(
                        product,
                        3,
                        2,
                        0,
                        2,
                        true,
                        false,
                        ref at
                    );
                }
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitWeightedList(FunctionDefinition function, Clause row, int failure)
        {
            if (row.Patterns is not [Pattern.List { Items.Count: >= 2, Tail: null } list]
                || list.Items.Count + 2 >= FirstReservedXRegister || list.Items.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(list.Items.Cast<Pattern.Variable>().ToArray()))
            {
                return false;
            }

            var terms = new List<(Expr Value, Expr.Binary? Add)>();
            Expr current = row.Body;
            while (current is Expr.Binary { Operator: ErlangOperators.Plus } sum)
            {
                terms.Add((sum.Right, sum));
                current = sum.Left;
            }

            terms.Add((current, null));
            terms.Reverse();
            if (terms.Count != list.Items.Count || terms[0].Value is not Expr.Binary)
            {
                return false;
            }

            for (int i = 0; i < terms.Count; i++)
            {
                Expr value = terms[i].Value;
                if (value is Expr.Binary { Operator: ErlangOperators.Multiply, Right: Expr.Literal { Value: Integer } } product)
                {
                    value = product.Left;
                }

                if (value is not Expr.Variable item || item.Name != ((Pattern.Variable)list.Items[i]).Name)
                {
                    return false;
                }
            }

            bool proper = owner.HasLocalListEntryFact((function.Name, 1), 0, false) || HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
                site.Arguments is [Expr.Variable input] && caller.Clauses.Any(clause =>
                    clause.Body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.List { Items: [_], Tail: Pattern.Variable tail }, Value: Expr.Call source },
                        Expr.Match { Value: Expr.Call read }, ..]
                    }
                    && !IsWildcard(tail) && input.Name == tail.Name && ReferenceEquals(site, read) && IsMeasuredList(source))
            );
            if (!proper)
            {
                return false;
            }

            for (int i = 0; i < terms.Count; i++)
            {
                int source = i == 0 ? 0 : 2;
                owner.EmitNonemptyList(source, failure);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    i == 0 ? 1 : i + 2,
                    XRegisterTag,
                    2
                );
            }

            owner.Op(IsNil, LabelTag, failure);
            owner.EmitTypedRegister(2, ProperListTypeBits);
            var at = location;
            int live = terms.Count + 2;
            for (int i = 0; i < terms.Count; i++)
            {
                int register = i == 0 ? 1 : i + 2;
                bool scaled = terms[i].Value is Expr.Binary;
                if (terms[i].Value is Expr.Binary product)
                {
                    int output = i == 0 ? 0 : 1;
                    EmitNumberStep(
                        product,
                        live,
                        register,
                        0,
                        output,
                        false,
                        false,
                        ref at
                    );
                    register = output;
                }

                if (terms[i].Add is { } add)
                {
                    EmitNumberStep(
                        add,
                        live,
                        0,
                        register,
                        0,
                        true,
                        scaled,
                        ref at
                    );
                }
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record LengthStep(
            Expr.Call Read,
            Atom Tag,
            Expr.Call Length,
            Expr.Binary Difference,
            Expr.Call Recur,
            Expr.Call Exit,
            Term Reason
        );

        private LengthStep? ReadMeasuredLength(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable expected],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable data] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable arg] } length,
                                Clauses: [
                                { Guard: null, Patterns: [Pattern.Variable count], Body: Expr.Variable answer },
                                {
                                    Guard: null, Patterns: [Pattern.Variable used], Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable prefix, Right: Expr.Call
                                        {
                                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable same, Expr.Binary
                                            { Operator: ErlangOperators.Minus, Left: Expr.Variable total, Right: Expr.Variable measured } subtract]
                                        } recur
                                    }
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Call { Arguments: [var reason] } exit }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    expected,
                    data,
                    used
                ) || other.Name == input.Name || other.Name == expected.Name
                || input.Name != a.Name || expected.Name != b.Name || arg.Name != data.Name || answer.Name != data.Name
                || prefix.Name != data.Name || count.Name != expected.Name || total.Name != expected.Name || same.Name != input.Name
                || measured.Name != used.Name || recur.Function != function.Name || !owner.ResolvesErlangBif(length)
                || !TryResolveOrdinaryCallTarget(read, out _) || !AttributeLiteral.TryNormalizeConstant(reason, out Term failure)
                || !IsControlTransfer(exit.Function, 1) || !TryResolveOrdinaryCallTarget(exit, out var mod, true)
                || mod != ErlangModuleNames.Module || exit.Function == AutoImportNames.Halt)
            {
                return null;
            }

            return new(
                read,
                tag,
                length,
                subtract,
                recur,
                exit,
                failure
            );
        }

        // length/1 must have succeeded before every normal return. Recursion
        // appends only to the checked list; the remaining path never returns.
        private bool IsMeasuredList(Expr.Call call) =>
            call is { Module: null, DynamicRemote: false, Arguments.Count: 2 }
            && !owner.IsDeclaredNative((call.Function, 2)) && localFunctions.TryGetValue((call.Function, 2), out var definition)
            && ReadMeasuredLength(definition) is not null;

        private bool TryEmitMeasuredLength(FunctionDefinition function)
        {
            if (ReadMeasuredLength(function) is not { } plan)
            {
                return false;
            }

            bool numeric = (owner.layoutProbeSource ?? owner).HasNumericEntryFact((function.Name, 2), 1);
            int append = Label();
            int failure = Label();
            EmitBranchFrame(2, 1);
            var at = EmitBranchCall(plan.Read, location);
            owner.EmitCatchTagTest(0, plan.Tag.Name, failure);
            SaveRequestField(0, 1, 0);
            owner.EmitCallLine(plan.Length, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, append);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            Expected();
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);
            Mark(append);
            var previous = CallLocation(plan.Length, at);
            owner.EmitArithmeticLine(plan.Difference.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Difference.Operator, 2));
            Expected();
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(plan.Recur, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitAppendTail(1);
            Mark(failure);
            owner.EmitConstant(plan.Reason, 0);
            EmitBranchTail(plan.Exit, 3, at);

            return true;

            void Expected()
            {
                if (numeric)
                {
                    owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, 1);
                }
            }
        }

        private bool TryEmitHeadSelection(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable parameter], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match
                        {
                            Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                            Value: Expr.Call { Arguments: [Expr.Variable arg, Expr.Literal count] } read
                        } match,
                Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call { Arguments: [Expr.Variable rest] } compute },
                Expr.Case
                        {
                            Value: Expr.Variable key, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Integer first }], Body: Expr.Sequence
                                {
                                    Items: [
                        Expr.Match
                                    {
                                        Pattern: Pattern.Variable temporary, Value: Expr.Call
                                        { Arguments: [Expr.Call { Arguments: [Expr.Variable input, Expr.Variable amount] } fetch] } convert
                                    },
                        Expr.Call { Arguments: [Expr.Variable transformed] } finish]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Integer second }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable element] }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Variable unknown], Body: Expr.Call
                                { Arguments: [Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable invalid] }] } failure
                            }]
                        } choice]
                    }
                }
                || !DistinctBindings(
                    parameter,
                    head,
                    tail,
                    value,
                    temporary
                ) || !DistinctBindings(
                    parameter,
                    head,
                    tail,
                    value,
                    unknown
                )
                || first.Value >= second.Value || arg.Name != parameter.Name || rest.Name != tail.Name || key.Name != head.Name
                || input.Name != parameter.Name || amount.Name != value.Name || transformed.Name != temporary.Name
                || element.Name != value.Name || invalid.Name != unknown.Name || !IsMeasuredList(read)
                || !TryResolveOrdinaryCallTarget(compute, out _) || !TryResolveOrdinaryCallTarget(fetch, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) && !(finish.Function == AutoImportNames.BinaryToTerm && owner.ResolvesErlangBif(finish))
                || !TryResolveOrdinaryCallTarget(failure, out _, true))
            {
                return false;
            }

            int literal = Label();
            int transform = Label();
            int invalidTag = Label();
            int empty = Label();
            EmitBranchFrame(1, 1);
            owner.EmitConstant(count.Value, 1);
            var at = EmitBranchCall(read, location);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(compute, at);
            owner.Op(SelectValue, YRegisterTag, 0);
            owner.Operand(LabelTag, invalidTag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(first);
            owner.Operand(LabelTag, transform);
            owner.LiteralOperand(second);
            owner.Operand(LabelTag, literal);
            Mark(literal);
            EmitTaggedRegisterResult(tag);
            owner.EmitFrameReturn(2);
            Mark(transform);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            var previous = EmitBranchCall(fetch, at);
            previous = EmitBranchCall(convert, previous);
            EmitBranchTail(finish, 0, previous);
            Mark(invalidTag);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reason.Value);
            owner.Operand(YRegisterTag, 0);
            EmitBranchTail(failure, 2, at);
            Mark(empty);
            owner.EmitLine(match.SourceLine > 0 ? new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine)
                : CallLocation(read, location));
            owner.Op(BadMatch, AtomTag, NilAtomIndex);

            return true;
        }

        private sealed record ListConsumer(Expr.Call Call, Term Constant, IReadOnlyList<Expr> Values);

        private ListConsumer? ReadListConsumer(Expr expression)
        {
            return expression is Expr.Call { Arguments: [var format, Expr.List { Items.Count: > 0, Tail: null } list] } call
                && TryResolveOrdinaryCallTarget(call, out _) && AttributeLiteral.TryNormalizeConstant(format, out Term prefix)
                ? new(call, prefix, list.Items) : null;
        }

        private BeamSourceLocation EmitListConsumer(ListConsumer plan, BeamSourceLocation previous)
        {
            owner.EmitConstant(plan.Constant, 0);

            return EmitBranchCall(plan.Call, previous);
        }

        private sealed record MessageArm(
            Atom Tag,
            int Position,
            Pattern.Tuple Tuple,
            Expr Body
        );

        private static MessageArm[]? ReadMessageArms(IEnumerable<Clause> clauses, Pattern.Variable[] bindings)
        {
            var arms = new List<MessageArm>();
            foreach (var row in clauses)
            {
                if (row is not { Guard: null, Patterns: [Pattern.Tuple { Items.Count: >= 2 } tuple] }
                    || tuple.Items.Count(p => p is not Erlang.Pattern.Variable) != 1
                    || !DistinctBindings([.. bindings, .. tuple.Items.OfType<Pattern.Variable>().Where(p => !IsWildcard(p))]))
                {
                    return null;
                }

                int position = tuple.Items[0] is Pattern.Variable ? 1 : 0;
                if (tuple.Items[position] is not Pattern.Literal { Value: Atom tag }
                    || arms.Any(arm => arm.Tuple.Items.Count == tuple.Items.Count
                        && (arm.Position > position || arm.Position == position && arm.Tag.Name == tag.Name)))
                {
                    return null;
                }

                arms.Add(new(
                    tag,
                    position,
                    tuple,
                    row.Body
                ));
            }

            return arms.OrderByDescending(arm => arm.Tuple.Items.Count).ThenBy(arm => arm.Position)
                .ThenByDescending(arm => arm.Tag, MapKeyOrder).ToArray();
        }

        private sealed record MeasuredPrefix(
            Expr.Match Match,
            (Expr.Call Call, Term Argument)[] Reads,
            int Width,
            int Field,
            ListConsumer Consumer,
            Pattern.Variable Value,
            Pattern.Variable[] Bindings
        );

        private MeasuredPrefix? ReadMeasuredPrefix(Expr.Sequence body, int continuation, Pattern.Variable[] scope)
        {
            int size = body.Items.Count - continuation - 1;
            if (size < 2 || body.Items[0] is not Expr.Match { Pattern: Pattern.Tuple tuple } match
                || body.Items[size] is not Expr.Match { Pattern: Pattern.Variable status } binding
                || ReadListConsumer(binding.Value) is not { } format || format.Values.Count != size
                || format.Values[0] is not Expr.Variable first || tuple.Items.Any(p => p is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var names = scope.Append(status).Concat(tuple.Items.Cast<Pattern.Variable>().Where(p => !IsWildcard(p))).ToList();
            int field = Array.FindIndex(tuple.Items.Cast<Pattern.Variable>().ToArray(), p => p.Name == first.Name && !IsWildcard(p));
            if (field < 0)
            {
                return null;
            }

            var reads = new (Expr.Call, Term)[size];
            for (int i = 0; i < size; i++)
            {
                if (body.Items[i] is not Expr.Match { Value: Expr.Call { DynamicRemote: false, Arguments: [var arg] } call } item
                    || !AttributeLiteral.TryNormalizeConstant(arg, out var constant)
                    || !TryResolveOrdinaryCallTarget(call, out _) && call is not { Module: ErlangModuleNames.Module, Function: "memory" })
                {
                    return null;
                }

                if (i > 0)
                {
                    if (item.Pattern is not Pattern.Variable variable || format.Values[i] is not Expr.Variable use || use.Name != variable.Name)
                    {
                        return null;
                    }

                    names.Add(variable);
                }

                reads[i] = (call, constant);
            }

            return DistinctBindings(names.ToArray()) ? new(
                match,
                reads,
                tuple.Items.Count,
                field,
                format,
                status,
                names.ToArray()
            ) : null;
        }

        private BeamSourceLocation EmitMeasuredPrefix(MeasuredPrefix plan, bool timeout, int badmatch)
        {
            // Keep the original tuple until the last measurement returns. It
            // remains available to badmatch without a separate projection slot.
            int count = plan.Reads.Length;
            int first = count - (timeout ? 1 : 2);
            var at = location;
            for (int i = 0; i < count; i++)
            {
                var (call, argument) = plan.Reads[i];
                owner.EmitConstant(argument, 0);
                at = EmitBranchCall(call, at);
                if (i < count - 1)
                {
                    SaveOutgoingX(0, first - i);
                }

                if (i == 0)
                {
                    EmitTupleArityGuard(0, plan.Width, badmatch);
                }
            }

            EmitOwnedRecordHeap(count * 2, 1);
            owner.EmitTuplePart(
                first,
                plan.Field,
                1,
                YRegisterTag
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = count - 2; i > 0; i--)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, first - i), 0, 0);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            if (timeout)
            {
                EmitRangeTrim(count, 1);
            }
            else
            {
                EmitFrameInitialization(0, count - 1);
            }

            return EmitListConsumer(plan.Consumer, at);
        }

        private bool TryEmitMeasuredReceive(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || function.Clauses is not [{ Guard: null, Body: Expr.Receive receive } row])
            {
                return false;
            }

            int target = owner.LocalCallTarget(function.Name, function.Arity, entry);
            if (row.Patterns is [Pattern.Variable a, Pattern.Variable b, Pattern.Variable c] && DistinctBindings(a, b, c)
                && receive is { Timeout: null, After: null })
            {
                return TryEmitProjectedMessageLoop(
                    function.Name,
                    target,
                    receive,
                    a,
                    b,
                    c
                );
            }

            if (row.Patterns is not [Pattern.Variable state] || receive is not
                {
                    Timeout: Expr.Literal { Value: Integer delay }, After: Expr.Sequence elapsed,
                    Clauses: [{ Guard: null, Patterns: [Pattern.Variable message], Body: Expr.Sequence received }]
                }
                || !DistinctBindings(state, message) || delay.Value < 0 || delay.Value > uint.MaxValue
                || ReadMeasuredPrefix(received, 1, [state, message]) is not { } incoming
                || ReadMeasuredPrefix(elapsed, 2, [state]) is not { } idle || idle.Reads.Length != incoming.Reads.Length
                || ReadListConsumer(elapsed.Items[^2]) is not { Values: [Expr.Variable measured] } emit || measured.Name != idle.Value.Name
                || !Continues(elapsed.Items[^1], state.Name)
                || received.Items[^1] is not Expr.Case
                {
                    Value: Expr.Variable subject,
                    Clauses: [_, _, _, _, { Guard: null, Patterns: [var any], Body: var fallback }]
                } choice
                || subject.Name != message.Name || !IsWildcard(any) || !Continues(fallback, state.Name)
                || ReadMessageArms(choice.Clauses.SkipLast(1), incoming.Bindings) is not
                    [{ Position: 0 } start, { Position: 1 } firstReply, { Position: 0 } stop, { Position: 1 } secondReply]
                || start.Tuple.Items.Count != firstReply.Tuple.Items.Count || stop.Tuple.Items.Count != secondReply.Tuple.Items.Count
                || start.Tuple.Items.Count <= stop.Tuple.Items.Count
                || start.Tuple.Items[1] is not Pattern.Variable updated || !DistinctBindings(updated)
                || start.Body is not Expr.Sequence { Items: [var log, var next] } || !Continues(next, updated.Name)
                || ReadListConsumer(log) is not { Values: [Expr.Variable report, Expr.Variable newValue] } begin
                || report.Name != incoming.Value.Name || newValue.Name != updated.Name
                || stop.Body is not Expr.Sequence { Items: [var record, Expr.Call { Module: null, DynamicRemote: false, Arguments: [var reset] } repeat] }
                || repeat.Function != function.Name || !AttributeLiteral.TryNormalizeConstant(reset, out var initial)
                || ReadListConsumer(record) is not { Values: [Expr.Variable current, Expr.Variable oldValue] } finish
                || current.Name != incoming.Value.Name || oldValue.Name != state.Name
                || ReadMessageReply(firstReply) is not { } first || ReadMessageReply(secondReply) is not { } second)
            {
                return false;
            }

            int size = incoming.Reads.Length;
            int frame = size + 1;
            int loop = Label();
            int longer = Label();
            int reply1 = Label();
            int shorter = Label();
            int reply2 = Label();
            int retry = Label();
            int timeout = Label();
            int badIncoming = Label();
            int badIdle = Label();

            EmitBranchFrame(1, size);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, timeout);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, size - 1);
            owner.instructions.WriteByte(RemoveMessage);
            var at = EmitMeasuredPrefix(incoming, false, badIncoming);
            owner.Op(IsTuple, LabelTag, retry);
            owner.Operand(YRegisterTag, size - 1);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(size - 1, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(LabelTag, retry);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, stop.Tuple.Items.Count);
            owner.Operand(LabelTag, shorter);
            owner.Operand(BeamWire.UnsignedTag, start.Tuple.Items.Count);
            owner.Operand(LabelTag, longer);

            Mark(longer);
            EmitSavedTuplePart(
                size - 1,
                0,
                XRegisterTag,
                1
            );
            EmitSavedTuplePart(
                size - 1,
                1,
                YRegisterTag,
                size - 1
            );
            owner.EmitAtomTest(1, start.Tag.Name, reply1);
            EmitStatus(size - 1);
            owner.MoveRegister(
                YRegisterTag,
                size - 1,
                YRegisterTag,
                size
            );
            EmitRangeTrim(size, 1);
            EmitListConsumer(begin, at);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(target, 1, 1);
            Mark(reply1);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(YRegisterTag, size - 1);
            owner.LiteralOperand(firstReply.Tag);
            Reply(first);

            Mark(shorter);
            EmitSavedTuplePart(
                size - 1,
                0,
                XRegisterTag,
                1
            );
            owner.EmitAtomTest(1, stop.Tag.Name, reply2);
            EmitStatus(size);
            EmitRangeTrim(frame, 0);
            EmitListConsumer(finish, at);
            owner.EmitConstant(initial, 0);
            EmitTailLocal(target, 1, 0);
            Mark(reply2);
            EmitSavedTuplePart(
                size - 1,
                1,
                XRegisterTag,
                0
            );
            owner.EmitAtomTest(0, secondReply.Tag.Name, retry);
            Reply(second);
            Mark(retry);
            ReloadOutgoingY(size, 0);
            EmitTailLocal(target, 1, frame);
            Mark(timeout);
            owner.Op(WaitTimeout, LabelTag, loop);
            owner.LiteralOperand(delay);
            owner.instructions.WriteByte(ReceiveTimeout);
            var timed = EmitMeasuredPrefix(idle, true, badIdle);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EmitListConsumer(emit, timed);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(target, 1, 1);
            Mark(badIncoming);
            EmitAccumulatorMatchFailure(
                incoming.Match,
                incoming.Reads[0].Call,
                XRegisterTag,
                0
            );
            Mark(badIdle);
            EmitAccumulatorMatchFailure(
                idle.Match,
                idle.Reads[0].Call,
                XRegisterTag,
                0
            );

            return true;

            bool Continues(Expr body, string name) => body is Expr.Call
            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg] } call
                && call.Function == function.Name && arg.Name == name;

            void EmitStatus(int slot)
            {
                EmitOwnedRecordHeap(4, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), null, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            }

            void Reply((Expr.Binary Send, Term Message) plan)
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(plan.Message, 1);
                var previous = at;
                owner.EmitArithmeticLine(plan.Send.SourceLine, ref previous);
                owner.instructions.WriteByte(Send);
                owner.EmitFrameReturn(frame);
            }
        }

        private static (Expr.Binary Send, Term Message)? ReadMessageReply(MessageArm arm)
        {
            return arm.Position == 1 && arm.Tuple.Items[0] is Pattern.Variable peer && DistinctBindings(peer)
                && arm.Body is Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable use } send
                && use.Name == peer.Name && AttributeLiteral.TryNormalizeConstant(send.Right, out Term message)
                ? (send, message) : null;
        }

        private bool TryEmitProjectedMessageLoop(
            string function,
            int target,
            Expr.Receive receive,
            Pattern.Variable state,
            Pattern.Variable value,
            Pattern.Variable unit
        )
        {
            if (ReadMessageArms(receive.Clauses, [state, value, unit]) is not
                [{ Position: 0 } high, { Position: 0 } low, { Position: 1 } reply,
                { Position: 0 } shortArm, { Position: 1 } direct]
                || high.Tuple.Items.Count != 3 || low.Tuple.Items.Count != 3 || reply.Tuple.Items.Count != 3
                || shortArm.Tuple.Items.Count != 2 || direct.Tuple.Items.Count != 2
                || ReadMessageReply(direct) is not { } directSend)
            {
                return false;
            }

            var (mapped, update) = high.Body is Expr.Sequence ? (high, low) : (low, high);
            if (update.Tuple.Items is not [_, Pattern.Variable next, Pattern.Variable suffix]
                || update.Body is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable original, Expr.Variable changed, Expr.Variable stored]
                } transition
                || transition.Function != function || original.Name != state.Name || next.Name != changed.Name || suffix.Name != stored.Name
                || !DistinctBindings(next, suffix)
                || mapped.Tuple.Items is not [_, Pattern.Variable text, Pattern.Variable current] || !DistinctBindings(text, current)
                || mapped.Body is not Expr.Sequence { Items: [var report, var reset] }
                || ReadListConsumer(report) is not { Values: [Expr.Variable payload, Expr.Call difference] } first
                || payload.Name != text.Name || !Computes(difference, current) || Reset(reset, current) is not { } restart
                || reply.Tuple.Items[2] is not Pattern.Variable final || !DistinctBindings(final)
                || reply.Body is not Expr.Sequence { Items: [var summary, var send] }
                || ReadListConsumer(summary) is not { Values: [var extra, Expr.Call total] } last
                || !AttributeLiteral.TryNormalizeConstant(extra, out var constant) || !Computes(total, final)
                || ReadMessageReply(reply with { Body = send }) is not { } sendAfter
                || shortArm.Tuple.Items[1] is not Pattern.Variable saved || !DistinctBindings(saved)
                || shortArm.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable description, Value: Expr.Case
                        {
                            Value: Expr.Variable selected,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal test], Body: var empty },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: Pattern.Variable interim, Value: var combine }, var transform]
                                }
                            }]
                        }
                    },
                    var output, var again]
                }
                || !IsWildcard(any) || selected.Name != value.Name || !AttributeLiteral.TryNormalizeConstant(empty, out Term blank)
                || !DistinctBindings(
                    state,
                    value,
                    unit,
                    saved,
                    description,
                    interim
                )
                || ReadListConsumer(combine) is not { Values: [Expr.Variable number, Expr.Variable scale] } pair
                || number.Name != value.Name || scale.Name != unit.Name
                || ReadListConsumer(transform) is not { Values: [Expr.Variable intermediate] } wrap || intermediate.Name != interim.Name
                || ReadListConsumer(output) is not { Values: [Expr.Call calculate, Expr.Variable label] } combined
                || label.Name != description.Name || !Computes(calculate, saved) || Reset(again, saved) is not { } renew)
            {
                return false;
            }

            int scan = Label();
            int longTuple = Label();
            int greater = Label();
            int lesser = Label();
            int terminal = Label();
            int shortTuple = Label();
            int nonempty = Label();
            int joined = Label();
            int replyOnly = Label();
            int retry = Label();
            int wait = Label();
            EmitBranchFrame(3, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                shortTuple,
                3,
                longTuple,
                retry
            );
            Mark(longTuple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomSelection(
                1,
                terminal,
                low.Tag.Name,
                lesser,
                high.Tag.Name,
                greater
            );
            Mark(greater);
            LongBranch(high);
            Mark(lesser);
            LongBranch(low);
            Mark(terminal);
            owner.EmitAtomTest(2, reply.Tag.Name, retry);
            SaveOutgoingX(1, 2);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            var at = EmitBranchCall(total, location);
            EmitOwnedRecordHeap(4, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.LiteralOperand(constant), 0, 1);
            at = EmitListConsumer(last, at);
            owner.EmitConstant(sendAfter.Message, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(sendAfter.Send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(1);

            Mark(shortTuple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, shortArm.Tag.Name, replyOnly);
            SaveOutgoingX(0, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(ExactEqualTest, LabelTag, nonempty);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(test.Value);
            owner.EmitConstant(blank, 2, YRegisterTag);
            JumpTo(joined);
            Mark(nonempty);
            EmitOwnedRecordHeap(4, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 1);
            EmitFrameInitialization(1, 3);
            at = EmitListConsumer(pair, location);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EmitListConsumer(wrap, at);
            SaveOutgoingX(0, 2);
            Mark(joined);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(2, 2);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(calculate, location);
            EmitOwnedRecordHeap(4, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            EmitRangeTrim(1, 1);
            EmitListConsumer(combined, at);
            Continue(renew);
            Mark(replyOnly);
            owner.EmitAtomTest(0, direct.Tag.Name, retry);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(directSend.Message, 1);
            at = location;
            owner.EmitArithmeticLine(directSend.Send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(4);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool Computes(Expr.Call call, Pattern.Variable arg) =>
                call.Arguments is [Expr.Variable a, Expr.Variable b] && a.Name == arg.Name && b.Name == state.Name
                && TryResolveOrdinaryCallTarget(call, out _);

            (Term Second, Term Third)? Reset(Expr expression, Pattern.Variable arg) =>
                expression is Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, var a, var b] } call
                && call.Function == function && input.Name == arg.Name && AttributeLiteral.TryNormalizeConstant(a, out Term q)
                && AttributeLiteral.TryNormalizeConstant(b, out Term r) ? (q, r) : null;

            void Continue((Term Second, Term Third) args)
            {
                owner.EmitConstant(args.Second, 1);
                owner.EmitConstant(args.Third, 2);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(target, 3, 1);
            }

            void LongBranch(MessageArm branch)
            {
                if (ReferenceEquals(branch, update))
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    owner.instructions.WriteByte(RemoveMessage);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    ReloadOutgoingY(3, 0);
                    EmitTailLocal(target, 3, 4);

                    return;
                }

                SaveOutgoingX(2, 1);
                SaveOutgoingX(0, 2);
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(3, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(2, 2);
                var previous = EmitBranchCall(difference, location);
                EmitOwnedRecordHeap(4, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitListConsumer(first, previous);
                Continue(restart);
            }
        }

        private bool TryEmitComputedCallPaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 0 && recursiveClosure is null or { GuardFailure: null, SelfName: null }
                && function.Clauses is [
                    {
                        Guard: null, Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Call { Arguments: [] } get, _, ..]
                        } tail
                    }]
                && IsOrdinaryProducer(get) && entries.TryGetValue((tail.Function, tail.Arguments.Count), out int local)
                && tail.Arguments.Skip(1).All(arg => AttributeLiteral.TryNormalizeConstant(arg, out _)))
            {
                EmitFrameAllocation(0, 0);
                EmitBranchCall(get, location);
                for (int i = tail.Arguments.Count - 1; i > 0; i--)
                {
                    AttributeLiteral.TryNormalizeConstant(tail.Arguments[i], out var value);
                    owner.EmitConstant(value, i);
                }

                EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, local), tail.Arguments.Count, 0);

                return true;
            }

            return recursiveClosure is null && (TryEmitComputedSend(function) || TryEmitClosedLaunch(function)
                || TryEmitNumericCallRatio(function));
        }

        private bool IsOrdinaryProducer(Expr.Call call) => TryResolveOrdinaryCallTarget(call, out _)
            || call is
            {
                Module: ErlangModuleNames.Module, DynamicRemote: false,
                Function: ErlangClockNames.MonotonicTime or ErlangClockNames.SystemTime or ErlangClockNames.TimeOffset,
                Arguments.Count: 0 or 1
            };

        private bool TryEmitComputedSend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom skipped }, ..], Body: Expr.Literal noAction } skip,
                {
                    Guard: null, Patterns: [Pattern.Variable recipient, ..], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable target,
                            Right: Expr.Tuple { Items: [.., Expr.Call { Arguments: [] } get] } tuple
                        } send, var continuation]
                    }
                } row]
                || !HasUnconditionalParameters(row) || recipient.Name != target.Name || !DistinctBindings(recipient)
                || skip.Patterns.Skip(1).Any(p => !IsWildcard(p)) || !IsOrdinaryProducer(get))
            {
                return false;
            }

            Atom? ack = null;
            if (continuation is Expr.Receive
                {
                    Timeout: null, After: null,
                    Clauses: [{ Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }], Body: Expr.Literal received }]
                })
            {
                ack = tag;
                continuation = received;
            }

            if (continuation is not Expr.Literal result)
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Pattern.Variable>().ToArray();
            var operands = new List<(Term? Literal, int Slot)>();
            bool self = false;
            foreach (var item in tuple.Items.SkipLast(1))
            {
                if (item is Expr.Call { Function: AutoImportNames.Self, Arguments: [] } identity && owner.ResolvesErlangBif(identity))
                {
                    self = true;
                    operands.Add((null, -1));
                }
                else if (item is Expr.Variable arg && Array.FindIndex(parameters, p => p.Name == arg.Name && !IsWildcard(p)) is >= 0 and var index)
                {
                    operands.Add((null, index));
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term literal))
                {
                    operands.Add((literal, -1));
                }
                else
                {
                    return false;
                }
            }

            int branch = Label();
            owner.EmitAtomTest(0, skipped.Name, branch);
            owner.EmitConstant(noAction.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(branch);
            int frame = parameters.Length + (self ? 1 : 0);
            EmitFrameAllocation(parameters.Length, frame);
            for (int i = parameters.Length - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, frame - i - 1);
            }

            if (self)
            {
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
                owner.Operand(YRegisterTag, 0);
            }

            var at = EmitBranchCall(get, location);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 1);
            foreach (var (literal, slot) in operands)
            {
                if (literal is not null)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot < 0 ? 0 : frame - slot - 1);
                }
            }

            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(frame - 1, 0);
            if (ack is null)
            {
                EmitRangeTrim(frame, 0);
            }
            else
            {
                EmitFrameInitialization(0, frame);
            }

            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            if (ack is null)
            {
                owner.EmitConstant(result.Value, 0);
                owner.EmitFrameReturn(0);

                return true;
            }

            int loop = Label();
            int retry = Label();
            int wait = Label();
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitAtomTest(0, ack.Name, retry);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(frame);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);

            return true;
        }

        private bool TryEmitClosedLaunch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Case { Value: Expr.Variable subject, Clauses.Count: >= 3 } choice
                }]
                || !DistinctBindings(input) || input.Name != subject.Name)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, (Term Value, Expr.Call? Effect, Expr.Fun? Callback, Expr.Call? Launch)>(MapKeyOrder);
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] } || arms.ContainsKey(key))
                {
                    return false;
                }

                if (row.Body is Expr.Literal value)
                {
                    arms.Add(key, (value.Value, null, null, null));
                }
                else if (row.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Call { Arguments: [var arg] } effect,
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses.Count: > 0 } closure] } launch]
                }
                    && AttributeLiteral.TryNormalizeConstant(arg, out var argument) && TryResolveOrdinaryCallTarget(effect, out _)
                    && TryResolveOrdinaryCallTarget(launch, out var module) && module is not null
                    && ClosureCaptures.Capture(closure, new Dictionary<string, Term> { [input.Name] = Nil.Value }).Count == 0)
                {
                    arms.Add(key, (argument, effect, closure, launch));
                }
                else
                {
                    return false;
                }
            }

            if (arms.Values.All(arm => arm.Launch is null))
            {
                return false;
            }

            var targets = arms.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int failure = Label();
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, targets.Count * 2);
            foreach (var key in arms.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, targets[key]);
            }

            foreach (var (key, plan) in arms.Reverse())
            {
                Mark(targets[key]);
                if (plan.Launch is null)
                {
                    owner.EmitConstant(plan.Value, 0);
                    owner.instructions.WriteByte(Return);
                    continue;
                }

                EmitFrameAllocation(0, 0);
                owner.EmitConstant(plan.Value, 0);
                var at = EmitBranchCall(plan.Effect!, location);
                // Core visits atom alternatives in ascending order. The emitted
                // select blocks are already in reverse order.
                int before = owner.closures.Count;
                EmitGeneralClosure(plan.Callback!);
                if (owner.closures.Count == before + 1)
                {
                    owner.closures[before] = owner.closures[before] with { ForwardDefinitionOrder = true };
                }
                EmitBranchTail(plan.Launch, 0, at);
            }

            Mark(failure);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitNumericCallRatio(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Divide,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus or ErlangOperators.Multiply,
                            Left: Expr.Variable left, Right: Expr.Variable right
                        } arithmetic,
                        Right: Expr.Call
                        {
                            DynamicRemote: false, Module: ErlangModuleNames.Module,
                            Function: ErlangClockNames.Convert, Arguments.Count: 3
                        } convert
                    }
                }]
                || !DistinctBindings(a, b) || left.Name != a.Name || right.Name != b.Name
                || convert.Arguments.Any(arg => !AttributeLiteral.TryNormalizeConstant(arg, out _)))
            {
                return false;
            }

            var at = location;
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, arithmetic.Operator, 2));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            for (int i = 1; i <= convert.Arguments.Count; i++)
            {
                int register = i % convert.Arguments.Count;
                AttributeLiteral.TryNormalizeConstant(convert.Arguments[register], out var value);
                owner.EmitConstant(value, register);
            }

            EmitBranchCall(convert, at);
            owner.instructions.WriteByte(FloatConvert);
            owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
            EmitFloatRegister(0);
            owner.instructions.WriteByte(FloatConvert);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            EmitFloatRegister(1);
            EmitFloatDivisionResult(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        // A select_tuple_arity may replace the shape tests only when all
        // successful constructor exits agree on their first field per arity.
        // Traverse tail calls, including mutual receive loops, once per MFA.
        private bool ProvesAlternativeTags(Expr.Call selector, params (int Width, Atom Name)[] required)
        {
            var actual = new Dictionary<int, Atom>();
            var seen = new HashSet<(string Name, int Arity)>();

            return Visit(selector) && required.All(item =>
                actual.TryGetValue(item.Width, out var tag) && tag.Equals(item.Name));

            bool Visit(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, ..] } tuple:
                        return actual.TryAdd(tuple.Items.Count, name) || actual[tuple.Items.Count].Equals(name);
                    case Expr.Sequence { Items: [.., var last] }:
                        return Visit(last);
                    case Expr.Case branch:
                        return branch.Clauses.All(arm => Visit(arm.Body));
                    case Expr.Receive receive:
                        return receive.Clauses.All(arm => Visit(arm.Body)) && (receive.After is null || Visit(receive.After));
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var signature = (call.Function, call.Arguments.Count);

                        return !owner.IsDeclaredNative(signature) && localFunctions.TryGetValue(signature, out var target)
                            && !target.IsInlineFailure && (!seen.Add(signature) || target.Clauses.All(arm => Visit(arm.Body)));
                    default:
                        return false;
                }
            }
        }

        private sealed record PhaseCall(Expr.Call Call, Term Mode);
        private sealed record ConditionalObservation(
            Atom Outer,
            Atom Inner,
            Atom Test,
            Expr.Call Notify
        );
        private sealed record ConditionalExpansion(
            Atom Outer,
            Atom Inner,
            Atom Test,
            Atom Tag,
            Term Initial,
            Expr.Call Expand
        );

        private bool TryEmitPairedStateChoices(FunctionDefinition function, Clause clause)
        {
            if (!owner.ReceiveOptimizationEnabled || clause is not
                {
                    Patterns: [Pattern.Variable key, Pattern.Variable parent, Pattern.Variable size, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call start, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom shortTag }, Pattern.Variable doneState] }],
                            Body: var done
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom longTag }, Pattern.Literal { Value: Atom direct },
                                        Pattern.Variable ignored, Pattern.Variable directState]
                            }], Body: var immediate
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom sameLong }, Pattern.Literal { Value: Atom guarded },
                                        Pattern.Variable data, Pattern.Variable kept]
                            }], Body: Expr.Sequence { Items: [Expr.Receive pending, Expr.Call report, var completed] }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom mediumTag }, Pattern.Variable payload, Pattern.Variable current]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call announce, Expr.Match { Pattern: Pattern.Variable next, Value: Expr.Case expand },
                                        Expr.Case
                                {
                                    Value: Expr.Call finish, Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tagA }, Pattern.Variable why,
                                                            Pattern.Variable itemA, Pattern.Variable stateA]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [Expr.Call handleA, Expr.Tuple
                                            {
                                                Items: [Expr.Binary
                                                {
                                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable source,
                                                    Right: Expr.Literal compare
                                                }, Expr.Variable retained]
                                            }]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tagB }, Pattern.Variable itemB, Pattern.Variable stateB]
                                        }],
                                        Body: Expr.Sequence { Items: [Expr.Call handleB, var last] }
                                    }]
                                }]
                            }
                        }]
                    }
                } || !longTag.Equals(sameLong) || direct.Equals(guarded)
                || ReadPhase(start, state) is not { } opening || ReadPhase(finish, next) is not { } closing
                || !ProvesAlternativeTags(
                    start,
                    (2, shortTag),
                    (3, mediumTag),
                    (4, longTag)
                ) || !ProvesAlternativeTags(finish, (3, tagB), (4, tagA)))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, doneState]) || !DistinctBindings([.. inputs, directState])
                || !IsWildcard(ignored) && !DistinctBindings([.. inputs, ignored, directState])
                || !DistinctBindings([.. inputs, data, kept]) || !DistinctBindings([.. inputs, payload, current, next])
                || !DistinctBindings([.. inputs, payload, current, next, why, itemA, stateA])
                || !DistinctBindings([.. inputs, payload, current, next, itemB, stateB])
                || source.Name != why.Name || retained.Name != stateA.Name
                || ReadPair(done, doneState) is not { } shortResult
                || ReadPair(immediate, directState) is not { } directResult
                || ReadPair(completed, kept) is not { } guardedResult || ReadPair(last, stateB) is not { } normalResult
                || !Accepts(
                    report,
                    key,
                    data,
                    kept
                ) || !Accepts(announce, payload, current)
                || !Accepts(
                    handleA,
                    key,
                    itemA,
                    stateA
                ) || !Accepts(handleB, itemB, stateB)
                || ReadObservation() is not { } observation || ReadExpansion() is not { } expansion)
            {
                return false;
            }

            int domain = ReadForwardedInputKinds(function, 0);
            if (domain != ProperListTypeBits)
            {
                return false;
            }

            // Three parameters survive the first call. Reserve only two more
            // slots for the message and state on the nonterminal branch.
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 2);
            for (int index = 2; index >= 0; index--)
            {
                SaveOutgoingX(index, 4 - index);
            }
            for (int index = 3; index > 0; index--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    index,
                    XRegisterTag,
                    index + 1
                );
            }
            owner.EmitConstant(opening.Mode, 1);
            var beginAt = EmitBranchCall(opening.Call, location);

            int longArm = Label();
            int mediumArm = Label();
            int shortArm = Label();
            int invalidBegin = Label();
            int invalidEnd = Label();
            EmitKnownTupleWidths(invalidBegin, [(2, shortArm), (3, mediumArm), (4, longArm)]);
            Mark(longArm);
            owner.EmitTuplePart(0, 1, 1);
            SaveField(2, 3);
            SaveField(3, 2);
            int early = Label();
            int scan = Label();
            var selections = new[] { (Tag: direct, Label: early), (Tag: guarded, Label: scan) };
            owner.EmitMembershipSelect(
                1,
                invalidBegin,
                selections.OrderBy(choice => choice.Tag, AtomDispatchOrder).Select(choice => ((Term)choice.Tag, choice.Label))
            );
            Mark(early);
            ReturnPair(directResult, 2, 5);
            EmitObservation(observation, scan, beginAt);
            for (int index = 2; index >= 0; index--)
            {
                ReloadOutgoingY(4 - index, index);
            }
            RetainState(4);
            EmitBranchCall(report, beginAt);
            ReturnPair(guardedResult, 0, 1);

            Mark(mediumArm);
            SaveField(1, 1);
            SaveField(2, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            var announced = EmitBranchCall(announce, beginAt);
            EmitExpansion(expansion, announced);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(closing.Mode, 1);
            ReloadOutgoingY(2, 3);
            EmitFrameInitialization(2, 4);
            ReloadOutgoingY(4, 0);
            var endAt = EmitBranchCall(closing.Call, announced);

            int compareResult = Label();
            int simple = Label();
            EmitTwoArities(
                3,
                simple,
                4,
                compareResult,
                invalidEnd
            );
            Mark(compareResult);
            SaveField(1, 3);
            owner.EmitTuplePart(0, 2, 1);
            SaveField(3, 2);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(4, 0);
            RetainState(3);
            EmitBranchCall(handleA, endAt);
            EmitOwnedRecordHeap(3, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(compare.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(simple);
            owner.EmitTuplePart(0, 1, 1);
            SaveField(2, 4);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(4, 1);
            EmitBranchCall(handleB, endAt);
            ReturnPair(normalResult, 4, 5);

            Mark(shortArm);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(shortResult);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);
            EndCase(invalidEnd, endAt);
            EndCase(invalidBegin, beginAt);

            return true;

            PhaseCall? ReadPhase(Expr.Call call, Pattern.Variable input) =>
                call is
                {
                    DynamicRemote: false, Module: null,
                    Arguments: [Expr.Variable id, var phase, Expr.Variable ancestor, Expr.Variable minimum, Expr.Variable from]
                } && id.Name == key.Name && ancestor.Name == parent.Name && minimum.Name == size.Name
                && input.Name == from.Name && entries.ContainsKey((call.Function, 5))
                && TryFoldSourceConstant(phase, out var mode) ? new(call, mode) : null;

            static Term? ReadPair(Expr expression, Pattern.Variable input) =>
                expression is Expr.Tuple { Items: [var first, Expr.Variable second] }
                && second.Name == input.Name && TryFoldSourceConstant(first, out var result) ? result : null;

            bool Accepts(Expr.Call call, params Pattern.Variable[] parameters) =>
                TryResolveOrdinaryCallTarget(call, out _) && MatchesVariables(call.Arguments, parameters);

            ConditionalObservation? ReadObservation()
            {
                if (pending is not
                    {
                        Timeout: Expr.Literal { Value: Integer timeout }, After: { } empty,
                        Clauses: [{ Guard: null, Patterns: [AliasPattern alias], Body: Expr.Call notify }]
                    } || !timeout.Value.IsZero || !TryFoldSourceConstant(empty, out _)
                    || !TryReadPatternAlias(alias, out var message, out var shape)
                    || shape is not Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom outer }, Pattern.Variable id,
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom inner }, Pattern.Literal { Value: Atom phase }, var any] }]
                    }
                    || id.Name != key.Name || !IsWildcard(any) || !DistinctBindings([.. inputs, data, kept, message])
                    || !Accepts(notify, message, kept))
                {
                    return null;
                }

                return new(
                    outer,
                    inner,
                    phase,
                    notify
                );
            }

            ConditionalExpansion? ReadExpansion()
            {
                if (expand is not
                    {
                        Value: Expr.Variable input, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom outer }, var any,
                                        Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom inner }, Pattern.Literal { Value: Atom phase },
                                                Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable unused] }]
                                }]
                            }],
                            Body: Expr.Call { Arguments: [Expr.Variable id, var initial, Expr.Variable prior] } nested
                        },
                        { Guard: null, Patterns: [var fallback], Body: Expr.Variable unchanged }]
                    }
                    || input.Name != payload.Name || !IsWildcard(any) || !IsWildcard(fallback)
                    || !IsWildcard(unused) && !DistinctBindings([.. inputs, payload, current, next, unused])
                    || unchanged.Name != current.Name || id.Name != key.Name || prior.Name != current.Name
                    || !TryResolveOrdinaryCallTarget(nested, out _) || !TryFoldSourceConstant(initial, out var value))
                {
                    return null;
                }

                return new(
                    outer,
                    inner,
                    phase,
                    tag,
                    value,
                    nested
                );
            }

            void SaveField(int field, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, slot);
            }

            void RetainState(int removed)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(removed, 5 - removed);
            }

            void ReturnPair(Term tag, int slot, int frame)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, slot);
                owner.EmitFrameReturn(frame);
            }

            void EndCase(int failed, BeamSourceLocation at)
            {
                Mark(failed);
                owner.EmitLine(at);
                owner.Op(CaseEnd, XRegisterTag, 0);
            }
        }

        private void EmitKnownTupleWidths(int failure, IReadOnlyList<(int Width, int Destination)> widths)
        {
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2 * widths.Count);
            foreach (var (width, destination) in widths)
            {
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.Operand(LabelTag, destination);
            }
        }

        private void EmitObservation(ConditionalObservation plan, int scan, BeamSourceLocation previous)
        {
            int skip = Label();
            int empty = Label();
            int resume = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                plan.Outer,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            EmitDetailRecordTest(
                2,
                3,
                plan.Inner,
                skip
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitAtomTest(2, plan.Test.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(4, ProperListTypeBits, registerTag: YRegisterTag);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(2, 1);
            EmitBranchCall(plan.Notify, previous);
            JumpTo(resume);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(empty);
            owner.instructions.WriteByte(ReceiveTimeout);
            Mark(resume);
        }

        private void EmitExpansion(ConditionalExpansion plan, BeamSourceLocation previous)
        {
            int unchanged = Label();
            int resume = Label();
            owner.EmitRecordTest(
                unchanged,
                YRegisterTag,
                1,
                plan.Outer,
                3
            );
            owner.EmitTuplePart(
                1,
                2,
                0,
                YRegisterTag
            );
            EmitDetailRecordTest(
                0,
                3,
                plan.Inner,
                unchanged
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(1, plan.Test.Name, unchanged);
            owner.EmitTuplePart(0, 2, 0);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                unchanged
            );
            owner.EmitConstant(plan.Initial, 1);
            ReloadOutgoingY(0, 2);
            EmitFrameInitialization(0, 2);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(plan.Expand, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            JumpTo(resume);
            Mark(unchanged);
            ReloadOutgoingY(0, 4);
            Mark(resume);
        }

        // Follow only unchanged arguments, non-negative additions and
        // constructions whose normal result has a proper list spine.
        private int ReadForwardedInputKinds(FunctionDefinition function, int argument)
        {
            int kinds = 0;
            var seen = new HashSet<(string Name, int Arity, int Argument)>();

            return Prove(function, argument) ? kinds : 0;

            bool Prove(FunctionDefinition target, int index)
            {
                if (target.IsInlineFailure || owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }

                if (!seen.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    Expr value = call.Arguments[index];
                    switch (value)
                    {
                        case Expr.Literal { Value: Atom }:
                            kinds |= AtomTypeBits;

                            return true;
                        case Expr.Literal { Value: Integer number } when number.Value.Sign >= 0:
                            kinds |= IntegerTypeBits;

                            return true;
                        case Expr.Literal { Value: Nil }:
                        case Expr.List { Tail: null }:
                        case Expr.Binary { Operator: ErlangOperators.Append, Right: Expr.List { Tail: null } }:
                            kinds |= ProperListTypeBits;

                            return true;
                    }

                    if (caller.Clauses is not [var clause] || !HasUnconditionalParameters(clause)
                        || !HasUnshadowedInvocation(clause, call) || value is not Expr.Variable variable)
                    {
                        return false;
                    }

                    if (clause.Body is Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable next, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus,
                                    Left: Expr.Variable operand, Right: Expr.Literal { Value: Integer delta }
                                }
                            },
                                var continuation]
                        }
                        && next.Name == variable.Name && delta.Value.Sign >= 0
                        && LocalFunctionEntries.Walk(continuation).Any(node => ReferenceEquals(node, call)))
                    {
                        variable = operand;
                    }

                    int source = clause.Patterns.ToList().FindIndex(item =>
                        item is Pattern.Variable binding && binding.Name == variable.Name);

                    return source >= 0 && !IsWildcard((Pattern.Variable)clause.Patterns[source]) && Prove(caller, source);
                }
                );
            }
        }

        private bool TryEmitNumberedListLoop(FunctionDefinition function, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable prefix, Pattern.Variable index, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable next,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                Right: Expr.Literal { Value: Integer delta }
                            } step
                        },
                            Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable parent,
                                    Right: Expr.List { Items: [Expr.Variable ordinal], Tail: null }
                                } append,
                                        Expr.Variable baseId, Expr.Variable count, Expr.Variable initial]
                            } work,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }, Pattern.Variable again]
                                }], Body: Expr.Call { Module: null, DynamicRemote: false } recur
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Pattern.Variable done]
                                }], Body: Expr.Variable result
                            }]
                        }]
                    }
                } || current.Name != index.Name || ordinal.Name != next.Name || delta.Value.Sign < 0
                || parent.Name != prefix.Name || baseId.Name != prefix.Name || count.Name != index.Name || initial.Name != state.Name
                || !DistinctBindings(
                    prefix,
                    index,
                    state,
                    next,
                    again
                ) || !DistinctBindings(
                    prefix,
                    index,
                    state,
                    next,
                    done
                ) || done.Name != result.Name || recur.Function != function.Name
                || !MatchesVariables(
                    recur.Arguments,
                    prefix,
                    next,
                    again
                ) || !localFunctions.TryGetValue((work.Function, 4), out var producer)
                || producer.IsInlineFailure || owner.IsDeclaredNative((work.Function, 4))
                || !producer.Clauses.All(arm => BooleanPairs(arm.Body))
                || ReadForwardedInputKinds(function, 1) != IntegerTypeBits)
            {
                return false;
            }

            var at = location;
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            EmitCheckedArithmetic(step.Operator, 3);
            owner.EmitTypedRegister(1, IntegerTypeBits, 0);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 4, ConsHeapWords);
            for (int i = 0; i < 4; i++)
            {
                SaveOutgoingX(3 - i, i);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            for (int i = 1; i < 4; i++)
            {
                ReloadOutgoingY(i, 4 - i);
            }

            EmitFrameInitialization(1, 3);
            EmitBranchCall(work, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            int retry = Label();
            owner.EmitAtomTest(1, ErlangBooleanAtoms.True, retry);
            owner.EmitFrameReturn(4);
            Mark(retry);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entries[(function.Name, 3)]), 3, 4);

            return true;

            static bool BooleanPairs(Expr body) => body switch
            {
                Expr.Sequence { Items: [.., var last] } => BooleanPairs(last),
                Expr.Case choice => choice.Clauses.All(branch => BooleanPairs(branch.Body)),
                Expr.Tuple { Items: [var value, _] } => IsBooleanResult(value) || HasBooleanOperatorResult(value),
                _ => false
            };
        }

        private bool TryEmitSharedEnvelopeAliases(FunctionDefinition function, Clause clause)
        {
            if (!owner.ReceiveOptimizationEnabled || clause is not
                {
                    Patterns: [Pattern.Variable id, Pattern.Variable kind, Pattern.Variable parent, Pattern.Variable count, Pattern.Variable state],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [AliasPattern direct],
                            Body: Expr.Tuple { Items: [var firstTag, Expr.Variable message, Expr.Variable original] }
                        },
                        {
                            Guard: null, Patterns: [AliasPattern complete],
                            Body: Expr.Tuple { Items: [var doneTag, Expr.Call save] }
                        },
                        {
                            Guard: null, Patterns: [AliasPattern other],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match { Pattern: Pattern.Variable updated, Value: Expr.Call change },
                                        Expr.Call { Module: null, DynamicRemote: false } tail]
                            }
                        }]
                    }
                }
                || !TryReadPatternAlias(direct, out var first, out var firstShape)
                || firstShape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom envelope }, Pattern.Variable expected,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable member, var ignored] }]
                }
                || !TryReadPatternAlias(complete, out var second, out var secondShape)
                || secondShape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom sameEnvelope }, Pattern.Variable ancestor,
                        Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom sameTag }, Pattern.Literal { Value: Atom stop },
                                Pattern.Tuple { Items: [Pattern.Variable size, var remainder] }]
                    }]
                }
                || !TryReadPatternAlias(other, out var third, out var thirdShape)
                || thirdShape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom lastEnvelope }, Pattern.Variable identifier,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom alternative }, Pattern.Variable reason] }]
                }
                || !envelope.Equals(sameEnvelope) || !envelope.Equals(lastEnvelope) || !tag.Equals(sameTag)
                || !IsWildcard(ignored) || !IsWildcard(remainder) || expected.Name != id.Name || member.Name != kind.Name
                || ancestor.Name != parent.Name || size.Name != count.Name || message.Name != first.Name || original.Name != state.Name
                || !TryFoldSourceConstant(firstTag, out var accepted) || !TryFoldSourceConstant(doneTag, out var done)
                || !MatchesVariables(
                    save.Arguments,
                    parent,
                    second,
                    state
                ) || !MatchesVariables(
                    change.Arguments,
                    identifier,
                    third,
                    state
                ) || !MatchesVariables(
                    tail.Arguments,
                    id,
                    kind,
                    parent,
                    count,
                    updated
                ) || !TryResolveOrdinaryCallTarget(save, out _) || !TryResolveOrdinaryCallTarget(change, out _)
                || !entries.TryGetValue((tail.Function, 5), out int entry))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, first]) || !DistinctBindings([.. parameters, second])
                || !DistinctBindings([.. parameters, third, identifier, updated])
                || !IsWildcard(reason) && !DistinctBindings([.. parameters, third, identifier, updated, reason]))
            {
                return false;
            }

            int[] domains = Enumerable.Range(0, parameters.Length - 1)
                .Select(index => ReadForwardedInputKinds(function, index)).ToArray();
            int scan = Label();
            int wide = Label();
            int alternate = Label();
            int narrow = Label();
            int skip = Label();
            int wait = Label();
            EmitBranchFrame(parameters.Length, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                envelope,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTupleArityDispatch(skip, [(2, narrow), (3, wide)], 2);
            Mark(wide);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 4);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitAtomTest(3, tag.Name, skip);
            Compare(1, 0, alternate);
            Compare(4, 1, alternate);
            EmitOwnedRecordHeap(4, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(accepted);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(5);

            Mark(alternate);
            owner.EmitAtomTest(4, stop.Name, skip);
            owner.EmitTupleCheck(2, 2, skip);
            owner.EmitTuplePart(2, 0, 2);
            Compare(1, 2, skip);
            Compare(2, 3, skip);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(5, 0);
            EmitBranchCall(save, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(done);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            Mark(narrow);
            owner.EmitTuplePart(2, 0, 2);
            owner.EmitAtomTest(2, alternative.Name, skip);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 4);
            EmitBranchCall(change, location);
            for (int index = 0; index < 3; index++)
            {
                ReloadOutgoingY(index, 3 - index);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 5, entry), 5, 4);
            EmitWaitEdges(scan, skip, wait);

            return true;

            void Compare(int input, int index, int failed)
            {
                owner.Op(ExactEqualTest, LabelTag, failed);
                owner.Operand(XRegisterTag, input);
                int slot = parameters.Length - 1 - index;
                int domain = domains[index];
                if (domain == IntegerTypeBits)
                {
                    owner.EmitTypedRegister(
                        slot,
                        IntegerTypeBits,
                        0,
                        registerTag: YRegisterTag
                    );
                }
                else if (domain != 0)
                {
                    owner.EmitTypedRegister(slot, domain, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }
            }
        }

        private bool TryEmitThreadedRecordPaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            if (recursiveClosure is not null)
            {
                return recursiveClosure.SelfName is null && TryEmitConstructedFinalArgument(clause);
            }

            return TryEmitThreadedRecordAccess(function, clause) || TryEmitRetainedChoiceCalls(function, clause)
                || TryEmitNumberedListLoop(function, clause) || TryEmitSharedEnvelopeAliases(function, clause)
                || TryEmitPairedStateChoices(function, clause);
        }

        // A private state argument can be forwarded through a cycle and
        // selected from the final position of differently sized result tuples.
        // Each node contributes a conjunction of obligations. A back-edge
        // discharges only that node, never a sibling argument or return.
        private bool HasThreadedRecord(FunctionDefinition root, Expr.RecordAccess access)
        {
            var checkedNodes = new HashSet<(string Name, int Arity, bool Result, bool LastField)>();
            bool constructed = false;

            return Check(root, false, false) && constructed;

            bool Check(FunctionDefinition target, bool result, bool lastField)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || target.IsInlineFailure)
                {
                    return false;
                }

                if (!checkedNodes.Add((target.Name, target.Arity, result, lastField)))
                {
                    return true;
                }

                if (result)
                {
                    return target.Clauses.All(arm => Prove(arm.Body, lastField, AtEntry(target, arm)));
                }

                return target.Arity != 0 && HasOnlyLocalCalls(target, target.Arity, AtInvocation);
            }

            Dictionary<string, Func<bool, bool>> AtEntry(FunctionDefinition caller, Clause clause)
            {
                var bindings = new Dictionary<string, Func<bool, bool>>(StringComparer.Ordinal);
                if (clause.Patterns is [.., Pattern.Variable input] && !IsWildcard(input))
                {
                    bindings[input.Name] = last => !last && Check(caller, false, false);
                }

                return bindings;
            }

            Dictionary<string, Func<bool, bool>> Bind(
                Dictionary<string, Func<bool, bool>> scope, Pattern pattern, Expr value
            )
            {
                if (pattern is Pattern.Variable variable && !IsWildcard(variable))
                {
                    return new(scope, StringComparer.Ordinal) { [variable.Name] = last => Prove(value, last, scope) };
                }

                if (pattern is Pattern.Tuple { Items: [.., Pattern.Variable field] } && !IsWildcard(field))
                {
                    return new(scope, StringComparer.Ordinal) { [field.Name] = last => !last && Prove(value, true, scope) };
                }

                return scope;
            }

            bool Prove(Expr expression, bool last, Dictionary<string, Func<bool, bool>> scope)
            {
                switch (expression)
                {
                    case Expr.Variable variable:
                        return scope.TryGetValue(variable.Name, out var proof) && proof(last);
                    case Expr.RecordConstruction record when !last:
                        constructed = true;

                        return record.Definition.Name == access.Name && record.Definition.Fields.Count + 1 == access.Arity;
                    case Expr.RecordUpdate update when !last:
                        // An update returning normally has checked its source.
                        constructed = true;

                        return update.Name == access.Name && update.Arity == access.Arity;
                    case Expr.Tuple { Items.Count: > 0 } tuple when last:
                        return Prove(tuple.Items[^1], false, scope);
                    case Expr.Block block:
                        return Prove(block.Body, last, scope);
                    case Expr.Match assignment:
                        return Prove(assignment.Value, last, scope);
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        foreach (var statement in sequence.Items.SkipLast(1))
                        {
                            if (statement is Expr.Match bind)
                            {
                                scope = Bind(scope, bind.Pattern, bind.Value);
                            }
                        }

                        return Prove(sequence.Items[^1], last, scope);
                    case Expr.Case choice:
                        return choice.Clauses.All(arm => arm.Patterns is [var pattern]
                            && Prove(arm.Body, last, Bind(scope, pattern, choice.Value)));
                    case Expr.Receive receive:
                        return receive.Clauses.All(arm => Prove(arm.Body, last, scope))
                            && (receive.After is null || Prove(receive.After, last, scope));
                    case Expr.Call { DynamicRemote: false, Module: null } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var callee):
                        return Check(callee, true, last);
                    default:
                        return false;
                }
            }

            bool AtInvocation(FunctionDefinition caller, Expr.Call use)
            {
                int seen = 0;
                foreach (var clause in caller.Clauses)
                {
                    if (!Visit(clause.Body, AtEntry(caller, clause)))
                    {
                        return false;
                    }
                }

                // An unhandled binding scope, guard, or pattern expression
                // must not be taken as evidence about the call outside it.
                return seen > 0 && seen == LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk).Count(node => ReferenceEquals(node, use));

                bool Visit(Expr node, Dictionary<string, Func<bool, bool>> scope)
                {
                    if (ReferenceEquals(node, use))
                    {
                        seen++;

                        return Prove(use.Arguments[^1], false, scope);
                    }

                    switch (node)
                    {
                        case Expr.Fun fun:
                            // No references across a shadowing lambda boundary.
                            return fun.Clauses.All(arm => Visit(arm.Body, new(StringComparer.Ordinal)));
                        case Expr.Sequence sequence:
                            foreach (var part in sequence.Items)
                            {
                                if (!Visit(part, scope))
                                {
                                    return false;
                                }

                                if (part is Expr.Match bind)
                                {
                                    scope = Bind(scope, bind.Pattern, bind.Value);
                                }
                            }

                            return true;
                        case Expr.Case choice:
                            return Visit(choice.Value, scope)
                                && choice.Clauses.All(arm => arm.Patterns is [var pattern]
                                    && Visit(arm.Body, Bind(scope, pattern, choice.Value)));
                        case Expr.Receive receive:
                            return receive.Clauses.All(arm => Visit(arm.Body, scope))
                                && (receive.After is null || Visit(receive.After, scope));
                        case Expr.Try or Expr.Maybe or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension:
                            return true;
                        default:
                            return LocalFunctionEntries.Children(node).All(child => Visit(child, scope));
                    }
                }
            }
        }

        private bool TryEmitThreadedRecordAccess(FunctionDefinition function, Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable key, .., Pattern.Variable state]
                || !DistinctBindings(key, state))
            {
                return false;
            }

            int source = function.Arity - 1;
            if (clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Call
                    {
                        Arguments: [
                                Expr.Fun { SelfName: null } callback, Expr.Variable id,
                                Expr.RecordAccess { Value: Expr.Variable carrier } member]
                    } fold,
                        var output]
                }
                && source == 1 && key.Name == id.Name && state.Name == carrier.Name
                && TryResolveOrdinaryCallTarget(fold, out _) && TryFoldSourceConstant(output, out var result)
                && ClosureCaptures.Capture(callback, new Dictionary<string, Term>
                {
                    [key.Name] = Nil.Value,
                    [state.Name] = Nil.Value
                }).Count == 0 && HasThreadedRecord(function, member))
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                owner.EmitClosureHeap(0, 2, 1);
                EmitGeneralClosure(callback, heapChecked: true, destination: 2);
                owner.EmitTuplePart(1, member.Index, 1);
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCall(fold, location);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable updated, Value: Expr.Call { Module: null, DynamicRemote: false } first
                    },
                        Expr.RecordUpdate
                    {
                        Value: Expr.Variable target,
                        Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable item, Expr.RecordAccess { Value: Expr.Variable original } prior]
                                } change
                            }]
                    } replacement]
                }
                && !IsWildcard(updated) && clause.Patterns.Cast<Pattern.Variable>().All(p => p.Name != updated.Name)
                && source == 2 && MatchesVariables(first.Arguments, clause.Patterns.Cast<Pattern.Variable>().ToArray())
                && clause.Patterns.Cast<Pattern.Variable>().All(p => !IsWildcard(p))
                && target.Name == updated.Name && item.Name == key.Name && original.Name == state.Name
                && TryResolveOrdinaryCallTarget(change, out _) && HasThreadedRecord(function, prior)
                && !owner.IsDeclaredNative((first.Function, 3))
                && localFunctions.TryGetValue((first.Function, 3), out var callee) && !callee.IsInlineFailure
                && callee.Clauses.All(branch => branch.Body is Expr.RecordUpdate next
                    && next.Name == replacement.Name && next.Arity == replacement.Arity))
            {
                // The field comes from the old state, while update_record must
                // use the result of the first call. Swap only after projecting.
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                var at = EmitBranchCall(first, location);
                owner.EmitTuplePart(
                    0,
                    prior.Index,
                    1,
                    YRegisterTag
                );
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(change, at);
                CompleteUpdate(replacement);

                return true;
            }

            Expr expression = clause.Body;
            Expr.RecordUpdate? update = null;
            Expr.Case? choice = null;
            if (expression is Expr.RecordUpdate { Value: Expr.Variable basis, Fields: [var assignment] } record)
            {
                if (basis.Name != state.Name)
                {
                    return false;
                }

                update = record;
                expression = assignment.Value;
            }
            else if (expression is Expr.Case decision)
            {
                expression = decision.Value;
                choice = decision;
            }

            if (expression is not Expr.Call
                {
                    Arguments: [.., Expr.RecordAccess { Value: Expr.Variable read } field]
                } call || read.Name != state.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || call.Arguments.Count < function.Arity || call.Arguments.Count > FirstReservedXRegister
                || update is not null && (update.Name != field.Name || update.Arity != field.Arity))
            {
                return false;
            }

            for (int index = 0; index < source; index++)
            {
                if (call.Arguments[index] is not Expr.Variable value
                    || clause.Patterns[index] is not Pattern.Variable parameter
                    || value.Name != parameter.Name || IsWildcard(parameter))
                {
                    return false;
                }
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int index = source; index < call.Arguments.Count - 1; index++)
            {
                if (!TryFoldSourceConstant(call.Arguments[index], out var constant))
                {
                    return false;
                }

                constants.Add((index, constant));
            }

            if (!HasThreadedRecord(function, field))
            {
                return false;
            }

            if (choice is not null)
            {
                if (choice.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable matched] }],
                        Body: Expr.Variable returned
                    },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom alternate }], Body: var fallback }]
                    || returned.Name != matched.Name || IsWildcard(matched)
                    || clause.Patterns.Cast<Pattern.Variable>().Any(variable => variable.Name == matched.Name)
                    || !TryFoldSourceConstant(fallback, out var other))
                {
                    return false;
                }

                int notTuple = Label();
                int failed = Label();
                EmitFrameAllocation(function.Arity, 0);
                Prepare();
                EmitBranchCall(call, location);
                EmitCheckedPairSelector(tag, notTuple, failed);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitFrameReturn();
                Mark(notTuple);
                owner.EmitAtomTest(0, alternate.Name, failed);
                owner.EmitConstant(other, 0);
                owner.EmitFrameReturn();
                Mark(failed);
                owner.Op(CaseEnd, XRegisterTag, 0);

                return true;
            }

            if (update is null)
            {
                Prepare();
                EmitPreparedTail(call, location);
            }
            else
            {
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(source, 0);
                Prepare();
                EmitBranchCall(call, location);
                CompleteUpdate(update);
            }

            return true;

            void Prepare()
            {
                owner.EmitTuplePart(source, field.Index, call.Arguments.Count - 1);
                owner.EmitIndependentCallMoves(constants);
            }

            void CompleteUpdate(Expr.RecordUpdate change)
            {
                EmitOwnedRecordHeap(change.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    change.Arity,
                    YRegisterTag,
                    0,
                    0,
                    [(change.Fields[0].Index, XRegisterTag, 0, null)]
                );
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitConstructedFinalArgument(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable local, Value: var value },
                            Expr.Call { Arguments: [.., Expr.Variable bound] } consume,
                            Expr.Call { Arguments: [var last] } finish]
                    }
                } || bound.Name != local.Name || !DistinctBindings(input, local)
                || !TryResolveOrdinaryCallTarget(consume, out _) || consume.Arguments.Count > FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(finish, out _, allowControlTransfer: true)
                || !TryFoldSourceConstant(last, out var result))
            {
                return false;
            }

            var tuple = value is Expr.RecordConstruction record ? RecordExpressions.Create(record) : value as Expr.Tuple;
            if (tuple is not { Items: [var marker, Expr.Call first, _, ..] }
                || !TryFoldSourceConstant(marker, out var tag) || !MatchesVariables(first.Arguments, input)
                || !TryResolveOrdinaryCallTarget(first, out _)
                || tuple.Items.Skip(2).Any(item => item is not Expr.Call { Arguments: [] } call
                    || !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var constants = new List<Term>();
            foreach (var argument in consume.Arguments.SkipLast(1))
            {
                if (!TryFoldSourceConstant(argument, out var constant))
                {
                    return false;
                }

                constants.Add(constant);
            }

            int slots = tuple.Items.Count - 2;
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, slots);
            var current = location;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                current = EmitBranchCall((Expr.Call)tuple.Items[index], current);
                if (index <= slots)
                {
                    SaveOutgoingX(0, slots - index);
                }
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, constants.Count);
            owner.LiteralOperand(tag);
            for (int index = slots - 1; index >= 0; index--)
            {
                owner.Operand(YRegisterTag, index);
            }
            owner.Operand(XRegisterTag, 0);
            foreach (int index in IndependentCallMoveOrder(constants.Count))
            {
                if (index == 0)
                {
                    EmitRangeTrim(slots, 0);
                }

                owner.EmitConstant(constants[index], index);
            }
            if (constants.Count == 0)
            {
                EmitRangeTrim(slots, 0);
            }

            current = EmitBranchCall(consume, current);
            owner.EmitConstant(result, 0);
            EmitBranchTail(finish, 0, current);

            return true;
        }

        private bool TryEmitRetainedChoiceCalls(FunctionDefinition function, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable key, _, _, .., Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call probe, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: var clear }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call query, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Literal { Value: var empty }],
                                    Body: Expr.Call { Module: null, DynamicRemote: false } wait
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable found],
                                    Body: Expr.Tuple { Items: [var present, Expr.Variable item, Expr.Call consume] }
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable stopped],
                            Body: Expr.Tuple { Items: [var rejected, Expr.Variable cause, Expr.Call read, Expr.Call remove] }
                        }]
                    }
                } || found.Name != item.Name || stopped.Name != cause.Name || IsWildcard(found) || IsWildcard(stopped)
                || clause.Patterns.Cast<Pattern.Variable>().Any(parameter => IsWildcard(parameter)
                    || parameter.Name == found.Name || parameter.Name == stopped.Name)
                || !MatchesVariables(wait.Arguments, clause.Patterns.Cast<Pattern.Variable>().ToArray())
                || !entries.TryGetValue((wait.Function, function.Arity), out int entry)
                || !TryFoldSourceConstant(present, out var firstTag) || !TryFoldSourceConstant(rejected, out var secondTag)
                || new[] { probe, query, consume, read, remove }.Any(call => !MatchesVariables(call.Arguments, key, state)
                    || !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int arity = function.Arity;
            int foundCase = Label();
            int otherCase = Label();
            EmitBranchFrame(arity, 1);
            owner.MoveRegister(
                XRegisterTag,
                arity - 1,
                XRegisterTag,
                1
            );
            var current = EmitBranchCall(probe, location);
            Test(clear, otherCase);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(0, 1);
            ReloadOutgoingY(arity, 0);
            var previous = EmitBranchCall(query, current);
            Test(empty, foundCase);
            for (int index = arity - 1; index >= 0; index--)
            {
                ReloadOutgoingY(arity - index, index);
            }
            EmitTailLocal(owner.LocalCallTarget(wait.Function, arity, entry), arity, arity + 1);

            Mark(foundCase);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(arity, 0);
            Keep(0, arity);
            EmitRangeTrim(arity, 1);
            EmitBranchCall(consume, previous);
            Finish(firstTag, 1);

            // Both calls consume key and state. Preserve the first result
            // across the second, moving it into the expired key slot.
            Mark(otherCase);
            ReloadOutgoingY(1, 1);
            Keep(0, arity - 1);
            Keep(1, arity - 2);
            EmitRangeTrim(arity - 2, 3);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(read, current);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 2);
            EmitBranchCall(remove, previous);
            Finish(secondTag, 2);

            return true;

            void Test(Term expected, int other)
            {
                SaveOutgoingX(0, 0);
                owner.Op(ExactEqualTest, LabelTag, other);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected);
            }

            void Keep(int from, int to) => owner.MoveRegister(
                YRegisterTag,
                from,
                YRegisterTag,
                to
            );

            void Finish(Term tag, int slots)
            {
                EmitOwnedRecordHeap(slots + 3, 1);
                owner.EmitTupleHeader(XRegisterTag, slots + 2);
                owner.LiteralOperand(tag);
                for (int index = 0; index < slots; index++)
                {
                    owner.Operand(YRegisterTag, index);
                }
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }

        private bool TryEmitMessageRecordPaths(FunctionDefinition function, int functionInfo)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                0 => TryEmitBoundEnvelope(function),
                1 => TryEmitSavedRecipient(function) || TryEmitCheckedSetup(function, functionInfo),
                2 => TryEmitBoundEnvelope(function) || TryEmitSavedRecipient(function)
                    || TryEmitCompleteRecordReplacement(function) || TryEmitDiscardedFieldEffect(function),
                3 => TryEmitRecordReplySelection(function, functionInfo),
                _ => false
            };
        }

        // Evaluate the nullary BIF before any non-constant part of the payload.
        // A nested append extends its lifetime across a call, but only the
        // recipient survives send itself.
        private bool TryEmitSavedRecipient(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable recipient, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                            Right: Expr.Tuple
                            {
                                Items: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, var payload]
                            }
                        } send,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable retained, var seed]
                        } next]
                    }
                }] || recipient.Name != destination.Name || recipient.Name != retained.Name || IsWildcard(recipient)
                || !owner.ResolvesErlangBif(self) || !entries.TryGetValue((next.Function, 2), out int entry)
                || !TryFoldSourceConstant(seed, out var initial))
            {
                return false;
            }

            var current = location;
            if (function.Arity == 1 && TryFoldSourceConstant(payload, out var literal))
            {
                EmitFrameAllocation(1, 1, 3);
                SaveOutgoingX(0, 0);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(literal);
            }
            else if (function.Clauses[0].Patterns is [_, Pattern.Variable input]
                && DistinctBindings(recipient, input)
                && payload is Expr.Tuple
                {
                    Items: [var tag, Expr.List
                    {
                        Items: [var head],
                        Tail: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable list } append
                    }]
                }
                && input.Name == list.Name && TryFoldSourceConstant(append.Right, out var suffix)
                && TryFoldSourceConstant(tag, out var marker) && TryFoldSourceConstant(head, out var prefix))
            {
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(0, 1);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, self.Function, 0));
                owner.Operand(YRegisterTag, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(suffix, 1);
                owner.EmitArithmeticLine(append.SourceLine, ref current);
                EmitAppend();
                EmitOwnedRecordHeap(ConsHeapWords + 2 * 3, 1);
                EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 0);
                EmitPayloadPair(marker);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitRangeTrim(1, 1);
            }
            else
            {
                return false;
            }

            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(send.SourceLine, ref current);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(initial, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(next.Function, 2, entry), 2, 1);

            return true;
        }

        private void EmitPayloadPair(Term tag)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitBoundEnvelope(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
            Expr.Receive receive;
            Expr.Call? producer = null;
            Term[] constants = [];
            if (clause is { Patterns: [Pattern.Variable peer, Pattern.Variable acc], Body: Expr.Receive loop }
                && DistinctBindings(peer, acc))
            {
                bindings.Add(peer.Name, 1);
                bindings.Add(acc.Name, 0);
                receive = loop;
            }
            else if (clause is
            {
                Patterns: [], Body: Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call setup }, Expr.Receive once]
                }
            }
                && !IsWildcard(result) && TryResolveOrdinaryCallTarget(setup, out _)
                && setup.Arguments.Count <= FirstReservedXRegister)
            {
                constants = new Term[setup.Arguments.Count];
                for (int index = 0; index < constants.Length; index++)
                {
                    if (!TryFoldSourceConstant(setup.Arguments[index], out constants[index]))
                    {
                        return false;
                    }
                }

                producer = setup;
                bindings.Add(result.Name, 0);
                receive = once;
            }
            else
            {
                return false;
            }

            if (receive is not
                {
                    Timeout: Expr.Literal { Value: Integer timeout }, After: { } expired,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Variable sender, Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom tag }, var marker]
                            }]
                        }],
                        Body: var complete
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Variable from, Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom alternate }, Pattern.Variable value]
                            }]
                        }],
                        Body: var process
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom eventTag }, Pattern.Variable source, Pattern.Variable reason]
                        }],
                        Body: var notify
                    }]
                }
                || timeout.Value <= 0 || timeout.Value > uint.MaxValue
                || !bindings.TryGetValue(sender.Name, out int peerSlot) || from.Name != sender.Name || source.Name != sender.Name
                || !tag.Equals(alternate) || IsWildcard(value) || IsWildcard(reason)
                || bindings.ContainsKey(value.Name) || bindings.ContainsKey(reason.Name)
                || ClosedMessageMarker(marker) is not { } expected
                || PlanMessageReturn(complete, null, bindings) is not { } done
                || PlanMessageReturn(process, value.Name, bindings) is not { } item
                || PlanMessageReturn(notify, reason.Name, bindings) is not { } signal
                || PlanMessageReturn(expired, null, bindings) is not { } after)
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, bindings.Count);
            if (producer is null)
            {
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
            }
            else
            {
                EmitFrameInitialization(0, 1);
                owner.EmitIndependentCallMoves(constants.Select((value, index) => (index, value)).ToList());

                EmitBranchCall(producer, location);
                SaveOutgoingX(0, 0);
            }

            int scan = Label();
            int eventCase = Label();
            int dataCase = Label();
            int other = Label();
            int skip = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, dataCase), (3, eventCase)]);
            Mark(eventCase);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, eventTag.Name, skip);
            EmitReceiveCompare(
                2,
                peerSlot,
                skip,
                false
            );
            CommitMessage(signal, 2);

            Mark(dataCase);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                skip
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            EmitReceiveCompare(
                1,
                peerSlot,
                skip,
                false
            );
            CommitMessage(done, null);
            Mark(other);
            EmitReceiveCompare(
                1,
                peerSlot,
                skip,
                false
            );
            CommitMessage(item, null);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.LiteralOperand(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
            after.Emit();

            return true;

            // Only a matched message may be removed. Before this point the
            // mailbox term stays live in X0 across the heap reservation.
            void CommitMessage(MessageReturnPlan plan, int? field)
            {
                if (plan.HeapWords != 0)
                {
                    EmitOwnedRecordHeap(plan.HeapWords, 1);
                }
                if (field is int index)
                {
                    owner.EmitTuplePart(0, index, 0);
                }

                owner.instructions.WriteByte(RemoveMessage);
                plan.Emit();
            }
        }

        private static Term? ClosedMessageMarker(Pattern pattern)
        {
            if (pattern is not Pattern.List { Tail: null } list)
            {
                return ReadClosedTuplePatternLiteral(pattern);
            }

            Term result = Nil.Value;
            for (int index = list.Items.Count - 1; index >= 0; index--)
            {
                if (ReadClosedTuplePatternLiteral(list.Items[index]) is not { } item)
                {
                    return null;
                }

                result = new Cons(item, result);
            }

            return result;
        }

        private sealed record MessageReturnPlan(int HeapWords, Action Emit);

        private MessageReturnPlan? PlanMessageReturn(
            Expr expression, string? incoming, IReadOnlyDictionary<string, int> bindings
        )
        {
            int frame = bindings.Count;
            if (expression is Expr.Variable result && bindings.TryGetValue(result.Name, out int saved))
            {
                return new(0, () =>
                {
                    ReloadOutgoingY(saved, 0);
                    owner.EmitFrameReturn(frame);
                });
            }

            if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _, allowControlTransfer: true))
            {
                return null;
            }

            if (call.Arguments is [Expr.Variable variable] && bindings.TryGetValue(variable.Name, out int input))
            {
                return new(0, () =>
                {
                    ReloadOutgoingY(input, 0);
                    EmitBranchTail(call, frame, location);
                });
            }

            if (call.Arguments is [var constant] && TryFoldSourceConstant(constant, out var literal))
            {
                return new(0, () =>
                {
                    owner.EmitConstant(literal, 0);
                    EmitBranchTail(call, frame, location);
                });
            }

            if (incoming is null)
            {
                return null;
            }

            if (call.Arguments is [Expr.Tuple { Items: [var key, Expr.Variable value] }]
                && value.Name == incoming && TryFoldSourceConstant(key, out var tag))
            {
                return new(3, () =>
                {
                    EmitPayloadPair(tag);
                    EmitBranchTail(call, frame, location);
                });
            }

            if (call.Module is null && call.Arguments is [
                    Expr.Variable first, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }]
                && item.Name == incoming && bindings.TryGetValue(first.Name, out int peer)
                && bindings.TryGetValue(tail.Name, out int previous)
                && entries.TryGetValue((call.Function, 2), out int entry))
            {
                return new(
                    ConsHeapWords,
                    () =>
                {
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(YRegisterTag, previous);
                    owner.Operand(XRegisterTag, 1);
                    ReloadOutgoingY(peer, 0);
                    EmitTailLocal(owner.LocalCallTarget(call.Function, 2, entry), 2, frame);
                }
                );
            }

            return null;
        }

        private bool TryEmitCheckedSetup(FunctionDefinition function, int functionInfo)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Sequence
                    {
                        Items: [_, ..,
                        Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call probe, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable unused]
                                    }],
                                    Body: Expr.Call { Arguments: [] } success
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable original],
                                    Body: Expr.Call
                                    {
                                        Function: AutoImportNames.Exit,
                                        Arguments: [Expr.Tuple { Items: [var reason, Expr.Variable failed] }]
                                    } reject
                                }]
                            }
                        },
                        Expr.Tuple { Items: [var wrapper, var construction] }]
                    } sequence
                } clause]
                || !IsEmptyListPattern(nil) || !DistinctBindings(original, result)
                || !IsWildcard(unused) && (unused.Name == result.Name || unused.Name == original.Name)
                || original.Name != failed.Name || !owner.ResolvesErlangBif(reject)
                || !TryResolveOrdinaryCallTarget(success, out _) || !TryFoldSourceConstant(reason, out var error)
                || !TryFoldSourceConstant(wrapper, out var outer))
            {
                return false;
            }

            var tuple = construction is Expr.RecordConstruction record ? RecordExpressions.Create(record) : construction as Expr.Tuple;
            if (tuple is not { Items: [var key, Expr.Variable returned] } || returned.Name != result.Name
                || !TryFoldSourceConstant(key, out var inner))
            {
                return false;
            }

            // Reuse the constant-call planner, but do not erase an earlier
            // binding of a variable that is tested by the case expression.
            var leading = sequence.Items.SkipLast(2).ToArray();
            if (leading.Any(item => item is not Expr.Call)
                || ReadConstantCallSequence(clause with { Body = new Expr.Sequence([.. leading, probe]) }) is not { } prefix
                || prefix.Calls.Any(step => !TryResolveOrdinaryCallTarget(step.Source, out _)
                    && !(IsConstantSequenceBif(step.Source) && owner.ResolvesErlangBif(step.Source))))
            {
                return false;
            }

            int unsupported = Label();
            owner.EmitNilTest(XRegisterTag, 0, functionInfo);
            EmitFrameAllocation(0, 0);
            var current = location;
            foreach (var step in prefix.Calls)
            {
                owner.EmitIndependentCallMoves(step.Arguments);
                current = EmitBranchCall(step.Source, current);
            }

            EmitDetailRecordTest(
                0,
                2,
                tag,
                unsupported
            );
            EmitBranchCall(success, current);
            EmitOwnedRecordHeap(2 * 3, 1);
            EmitPayloadPair(inner);
            EmitPayloadPair(outer);
            owner.EmitFrameReturn();
            // exit/1 has no normal return. Its path never reaches the result
            // constructor, and keeps the original selector in X0.
            Mark(unsupported);
            EmitOwnedRecordHeap(3, 1);
            EmitPayloadPair(error);
            EmitBranchTail(reject, 0, current);

            return true;
        }

        private bool TryEmitDiscardedFieldEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.RecordAccess { Value: Expr.Variable source, SourceLine: > 0 } access,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: var sentinel }], Body: var discarded },
                            {
                                Guard: null, Patterns: [Pattern.Variable input],
                                Body: Expr.Call { Arguments: [Expr.Variable argument] } effect
                            }]
                        }, var result]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(input, state)
                || ignored.Name == input.Name || source.Name != state.Name || argument.Name != input.Name
                || !TryFoldSourceConstant(discarded, out _) || !TryFoldSourceConstant(result, out var done)
                || !TryResolveOrdinaryCallTarget(effect, out _)
                    && !(effect.Function == AutoImportNames.PortClose && owner.ResolvesErlangBif(effect)))
            {
                return false;
            }

            int finish = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                1,
                access.Arity,
                Term.A(access.Name),
                invalid
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, access.Index, 0);
            owner.Op(ExactNotEqualTest, LabelTag, finish);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            EmitBranchCall(effect, location);
            Mark(finish);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn();
            Mark(invalid);
            owner.EmitLine(new(access.PreprocessorFile, access.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private bool TryEmitCompleteRecordReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } input,
                        Pattern.Variable state],
                    Body: Expr.Tuple
                    {
                        Items: [
                            var header, Expr.Tuple { Items: [var key, Expr.Variable payload] },
                            Expr.RecordUpdate { Value: Expr.Variable source, FailureSourceLine: > 0 } update]
                    }
                } clause,
                {
                    Guard: null, Patterns: [_, Pattern.Variable other],
                    Body: Expr.Tuple { Items: [var fallback, Expr.Variable retained] }
                } otherwise]
                || state.Name != source.Name || other.Name != retained.Name
                || !HasUnconditionalParameters(otherwise) || IsWildcard(other)
                || !HasUnconditionalParameters(clause with { Patterns = [.. input.Items.Skip(1), state] })
                || IsWildcard(state) || payload.Name == state.Name || payload.Name == VariableScopeNames.Wildcard
                || !TryFoldSourceConstant(header, out var outer) || !TryFoldSourceConstant(key, out var inner)
                || !TryFoldSourceConstant(fallback, out var defaultTag)
                || update.Fields.Count != update.Arity - 1)
            {
                return false;
            }

            int field = input.Items.ToList().FindIndex(item => item is Pattern.Variable v && v.Name == payload.Name);
            if (field < 1)
            {
                return false;
            }

            // A complete overwrite still has to check the old record. Only
            // after all fields are proved constant may the new value be folded.
            var fields = new Term[update.Arity];
            fields[0] = Term.A(update.Name);
            foreach (var assignment in update.Fields)
            {
                if (assignment.Index < 1 || assignment.Index >= fields.Length || fields[assignment.Index] is not null
                    || !TryFoldSourceConstant(assignment.Value, out fields[assignment.Index]))
                {
                    return false;
                }
            }

            int different = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                0,
                input.Items.Count,
                tag,
                different
            );
            EmitDetailRecordTest(
                1,
                update.Arity,
                Term.A(update.Name),
                invalid
            );
            EmitOwnedRecordHeap(3 + 4, 1);
            owner.EmitTuplePart(0, field, 0);
            EmitPayloadPair(inner);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(outer);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.Tuple(fields));
            owner.instructions.WriteByte(Return);

            Mark(different);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(defaultTag);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitLine(new(update.FailureSourceFile, update.FailureSourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private sealed record RecordReplyArm(
            Atom Selector,
            Expr.RecordAccess Access,
            Expr.Call Call,
            Term Tag
        );

        private bool TryEmitRecordReplySelection(FunctionDefinition function, int functionInfo)
        {
            // Tuple and atom constructors are disjoint. The tuple shape is
            // checked before any record access, preserving function_clause
            // with all original arguments if this is an unknown request.
            RecordReplyArm? tagged = null;
            var atoms = new SortedDictionary<Atom, RecordReplyArm>(AtomDispatchOrder);
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [var request, Pattern.Variable ignored, Pattern.Variable state],
                        Body: Expr.Tuple
                        {
                            Items: [
                                var header, Expr.Call
                            {
                                Arguments: [Expr.RecordAccess { Value: Expr.Variable source, SourceLine: > 0 } field, ..]
                            } call,
                                Expr.Variable retained]
                        }
                    }
                    || state.Name == ignored.Name || IsWildcard(state)
                    || state.Name != source.Name || state.Name != retained.Name
                    || !TryFoldSourceConstant(header, out var reply) || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                if (request is Pattern.Literal { Value: Atom selector } && call.Arguments.Count == 1
                    && atoms.TryAdd(selector, new(
                        selector,
                        field,
                        call,
                        reply
                    )))
                {
                    continue;
                }

                if (tagged is not null || request is not Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable argument]
                    }
                    || !DistinctBindings(state, argument) || ignored.Name == argument.Name
                    || call.Arguments is not [_, Expr.Variable supplied] || supplied.Name != argument.Name)
                {
                    return false;
                }

                tagged = new(
                    key,
                    field,
                    call,
                    reply
                );
            }

            if (tagged is null || atoms.Count < 2)
            {
                return false;
            }

            int atomCase = Label();
            var arms = atoms.Reverse().Select(item => (Arm: item.Value, Label: Label())).ToArray();
            var errors = arms.Select(pair => pair.Arm).Prepend(tagged)
                .Select(arm => At(arm.Access)).Distinct().ToDictionary(at => at, _ => Label());
            owner.Op(IsTuple, LabelTag, atomCase);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tagged.Selector,
                functionInfo,
                TupleTypeBits
            );
            EmitArm(tagged);
            Mark(atomCase);
            owner.EmitMembershipSelect(
                0,
                functionInfo,
                arms.Reverse().Select(pair => ((Term)pair.Arm.Selector, pair.Label))
            );
            foreach (var arm in arms)
            {
                Mark(arm.Label);
                EmitArm(arm.Arm);
            }

            foreach (var (at, label) in errors)
            {
                Mark(label);
                owner.EmitLine(at);
                owner.Op(BadRecord, XRegisterTag, 2);
            }

            return true;

            static BeamSourceLocation At(Expr.RecordAccess access) => new(access.PreprocessorFile, access.SourceLine);

            void EmitArm(RecordReplyArm arm)
            {
                EmitDetailRecordTest(
                    2,
                    arm.Access.Arity,
                    Term.A(arm.Access.Name),
                    errors[At(arm.Access)]
                );
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                if (arm.Call.Arguments.Count == 2)
                {
                    owner.EmitTuplePart(2, arm.Access.Index, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.EmitTuplePart(2, arm.Access.Index, 0);
                }

                EmitBranchCall(arm.Call, location);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(arm.Tag);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitEnvelopePaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            // Anonymous functions are passed as recursiveClosure even if no self binding exists.
            if (recursiveClosure is not null)
            {
                return recursiveClosure is { SelfName: null, CaptureCount: 0, GuardFailure: null }
                    && TryEmitEmptyOrMemberFold(function);
            }

            return TryEmitProtectedTupleSend(function) || TryEmitEnvelopeLoop(function);
        }

        private bool TryEmitProtectedTupleSend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var ignoredNode, var empty, var ignoredValue], Body: Expr.Literal emptyResult },
                {
                    Guard: null, Patterns: [Pattern.Variable node, Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable message,
                            Value: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable a, Expr.Variable b] }
                        },
                            Expr.Try
                        {
                            Clauses: [], After: null,
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Send,
                                Left: Expr.Tuple { Items: [Expr.Literal { Value: Atom registered }, Expr.Variable target] },
                                Right: Expr.Tuple
                                {
                                    Items: [
                                            Expr.Call
                                    {
                                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Self,
                                        DynamicRemote: false, Arguments: []
                                    } self,
                                            Expr.Variable payload]
                                }
                            } send,
                            Catches: [
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom { Name: ErlangExceptionClasses.Error } }, var reason, var stack]
                                    }],
                                    Body: Expr.Literal recovery
                                }]
                        }]
                    }
                }]
                || !IsWildcard(ignoredNode) || !IsEmptyListPattern(empty) || !IsWildcard(ignoredValue)
                || !DistinctBindings(
                    node,
                    first,
                    second,
                    message
                ) || !IsWildcard(reason) || !IsWildcard(stack)
                || a.Name != first.Name || b.Name != second.Name || target.Name != node.Name || payload.Name != message.Name
                || !owner.ResolvesErlangBif(self))
            {
                return false;
            }

            int nonempty = Label();
            int handler = Label();
            int rethrow = Label();
            owner.Op(IsNil, LabelTag, nonempty);
            owner.Operand(XRegisterTag, 1);
            owner.EmitLiteralReturn(emptyResult.Value);
            Mark(nonempty);

            // Build the payload outside the protected region. No argument survives the exceptional edge.
            EmitFrameAllocation(function.Arity, 1, 4);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitOwnedRecordHeap(6, 2);
            EmitNullaryValue(self, 2);
            EmitMessagePair(
                registered,
                XRegisterTag,
                0,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitMessageSource(send, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                ErlangExceptionClasses.Error,
                rethrow,
                AtomTypeBits
            );
            owner.EmitConstant(recovery.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private bool TryEmitEmptyOrMemberFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable item, Pattern.Variable accumulator],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable key] } lookup,
                        Clauses: [
                        { Guard: null, Patterns: [var empty], Body: var initial },
                        {
                            Guard: null, Patterns: [Pattern.Variable candidates],
                            Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                                    Arguments: [
                                            Expr.Call
                                    {
                                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Node,
                                        Arguments: [], DynamicRemote: false
                                    } local,
                                            Expr.Variable list]
                                } membership
                            } decision
                        }]
                    }
                }]
                || !DistinctBindings(item, accumulator, candidates) || key.Name != item.Name || !IsEmptyListPattern(empty)
                || list.Name != candidates.Name || !TryResolveOrdinaryCallTarget(lookup, out _) || !owner.ResolvesErlangBif(local)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || !IsCons(initial, item, accumulator) || !IsCons(yes, item, accumulator)
                || no is not Expr.Variable same || same.Name != accumulator.Name)
            {
                return false;
            }

            // Only lists:member/2 proves boolean on every normal return. Share the two identical cons exits.
            int include = Label();
            int skip = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(lookup, location);
            owner.Op(ExactNotEqualTest, LabelTag, include);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitNullaryValue(local, 0);
            EmitBranchCall(membership, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skip);
            Mark(include);
            EmitOwnedRecordHeap(2, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);

            return true;

            static bool IsCons(Expr expression, Pattern.Variable head, Pattern.Variable tail) =>
                expression is Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable t }
                && h.Name == head.Name && t.Name == tail.Name;
        }

        private bool TryEmitEnvelopeLoop(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable state],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null,
                        Clauses: [
                            ..,
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom control }, Pattern.Variable sender, Pattern.Variable request]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call
                                {
                                    Arguments: [
                                                Expr.Literal format, Expr.List
                                    {
                                        Tail: null, Items: [Expr.Literal prefix, Expr.Variable from, Expr.Variable msg]
                                    }]
                                } trace,
                                        Expr.Match
                                {
                                    Pattern: Pattern.Variable value,
                                    Value: Expr.RecordAccess { Value: Expr.Variable subject } access
                                },
                                        Expr.Call
                                {
                                    Arguments: [
                                                Expr.Variable original, Expr.Variable peer, Expr.Variable projected,
                                                Expr.Literal identity, var initial, Expr.Variable retained]
                                } dispatch]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable unmatched],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call
                                {
                                    Arguments: [
                                                Expr.Literal otherFormat,
                                                Expr.List { Tail: null, Items: [Expr.Literal otherPrefix, Expr.Variable other] }]
                                } report,
                                        Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable same] } recur]
                            }
                        }]
                    } receive
                }]
                || !DistinctBindings(
                    state,
                    sender,
                    request,
                    value
                ) || !DistinctBindings(state, unmatched)
                || from.Name != sender.Name || msg.Name != request.Name || subject.Name != state.Name
                || original.Name != request.Name || peer.Name != sender.Name || projected.Name != value.Name
                || retained.Name != state.Name || other.Name != unmatched.Name || same.Name != state.Name
                || access.Index <= 0 || access.Index >= access.Arity
                || recur.Function != function.Name || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term seed)
                || !TryResolveOrdinaryCallTarget(trace, out _) || !TryResolveOrdinaryCallTarget(dispatch, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || receive.Clauses.Count < 4)
            {
                return false;
            }

            var actions = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            bool closure = false;
            int target = owner.LocalCallTarget(function.Name, function.Arity, entry);
            foreach (Clause arm in receive.Clauses.SkipLast(2))
            {
                if (ReadEnvelopeAction(
                    arm,
                    state,
                    recur.Function,
                    target
                ) is not { } plan
                    || !actions.TryAdd(plan.Tag, plan.Emit) || plan.Closure && closure)
                {
                    return false;
                }

                closure |= plan.Closure;
            }

            if (!closure)
            {
                return false;
            }

            const int frame = 3;
            const int stateSlot = frame - 1;
            int loop = Label();
            int longTuple = Label();
            int shortTuple = Label();
            var blocks = actions.Reverse().Select(pair => (Key: pair.Key, Target: Label(), Emit: pair.Value)).ToArray();
            int fallback = Label();
            int wait = Label();
            int badRecord = Label();
            EmitBranchFrame(1, frame - 1);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                shortTuple,
                3,
                longTuple,
                fallback
            );

            // The catch-all consumes the original message, so every failed discriminator must preserve X0.
            Mark(longTuple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, control.Name, fallback);
            EmitOwnedRecordHeap(6, 1);
            for (int field = 1; field <= 2; field++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, stateSlot - field);
            }

            owner.instructions.WriteByte(RemoveMessage);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.LiteralOperand(prefix.Value), 0, 1);
            owner.EmitConstant(format.Value, 0);
            var at = EmitBranchCall(trace, location);

            // Neither a public continuation nor a remote sender establishes the record type.
            owner.EmitRecordTest(
                badRecord,
                YRegisterTag,
                stateSlot,
                Term.A(access.Name),
                access.Arity
            );
            EmitSavedTuplePart(
                stateSlot,
                access.Index,
                XRegisterTag,
                2
            );
            owner.EmitConstant(identity.Value, 3);
            owner.EmitConstant(seed, 4);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(stateSlot, 5);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(dispatch, frame, at);

            Mark(shortTuple);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                3,
                fallback
            );
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 3);
            owner.EmitTuplePart(1, 2, 1);
            EmitAtomMatrixSelection(2, fallback, blocks.Reverse().Select(block => (block.Key, block.Target)));
            foreach (var block in blocks)
            {
                Mark(block.Target);
                block.Emit();
            }

            Mark(fallback);
            EmitOwnedRecordHeap(4, 1);
            owner.instructions.WriteByte(RemoveMessage);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.LiteralOperand(otherPrefix.Value), 0, 1);
            owner.EmitConstant(otherFormat.Value, 0);
            EmitBranchCall(report, location);
            ReloadOutgoingY(stateSlot, 0);
            EmitTailLocal(target, function.Arity, frame);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);
            Mark(badRecord);
            owner.EmitArithmeticLine(access.SourceLine, ref at);
            owner.Op(BadRecord, YRegisterTag, stateSlot);

            return true;
        }

        private (Atom Tag, bool Closure, Action Emit)? ReadEnvelopeAction(
            Clause clause,
            Pattern.Variable state,
            string function,
            int entry
        )
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                            Pattern.Variable ignored,
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable first, Pattern.Variable second] }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            ..,
                            Expr.Call { Arguments: [Expr.Variable data, Expr.Variable context] } apply,
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable saved] } recur]
                    } sequence
                }
                || !DistinctBindings(state, first, second) || !IsWildcard(ignored) && !DistinctBindings(
                    state,
                    first,
                    second,
                    ignored
                )
                || context.Name != second.Name || saved.Name != state.Name || recur.Function != function
                || !TryResolveOrdinaryCallTarget(apply, out _))
            {
                return null;
            }

            const int frame = 3;
            if (sequence.Items.Count == 2 && data.Name == first.Name)
            {
                return (tag, false, () =>
                {
                    owner.MoveToX0(XRegisterTag, 3);
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitBranchCall(apply, location);
                    ReloadOutgoingY(frame - 1, 0);
                    EmitTailLocal(entry, 1, frame);
                }
                );
            }

            if (sequence.Items is not [
                Expr.Match { Pattern: Pattern.Variable callback, Value: Expr.Fun { SelfName: null } transform },
                Expr.Match
                {
                    Pattern: Pattern.Variable result,
                    Value: Expr.Call { Arguments: [Expr.Variable invoked, var initial, Expr.Variable source] } fold
                },
                _, _]
                || !DistinctBindings(
                    state,
                    first,
                    second,
                    callback,
                    result
                )
                || ignored.Name == callback.Name || ignored.Name == result.Name
                || invoked.Name != callback.Name || source.Name != first.Name || data.Name != result.Name
                || !TryResolveOrdinaryCallTarget(fold, out _) || !AttributeLiteral.TryNormalizeConstant(initial, out Term seed))
            {
                return null;
            }

            var bindings = new[] { state, first, second, ignored }.Where(variable => !IsWildcard(variable))
                .ToDictionary(variable => variable.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (ClosureCaptures.Capture(transform, bindings).Count != 0)
            {
                return null;
            }

            return (tag, true, () =>
            {
                owner.EmitClosureAllocation(0, 4, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
                SaveOutgoingX(1, 1);
                owner.instructions.WriteByte(RemoveMessage);
                EmitGeneralClosure(transform, heapChecked: true);
                owner.EmitConstant(seed, 1);
                var at = EmitBranchCall(fold, location);
                ReloadOutgoingY(1, 1);
                EmitRangeTrim(frame - 1, 1);
                EmitBranchCall(apply, at);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(entry, 1, 1);
            }
            );
        }

        private const int DispatchScratch = 0;
        private const int DispatchMonitor = 1;
        private const int DispatchPeer = 2;
        private const int DispatchFrame = 3;

        private sealed record MonitorForward(
            EntryCall Producer,
            EntryCall Monitor,
            Expr.Call Tail
        );

        private sealed record CorrelatedBranch(
            Atom Key,
            int PayloadWidth,
            int ExtraLabels,
            bool ConsumesMonitor,
            Action<int[]> Emit
        );

        private sealed record CorrelatedDispatch(
            int ExitWidth,
            Atom ExitTag,
            Atom ResultTag,
            Atom Envelope,
            CorrelatedBranch[] Branches
        );

        private bool TryEmitCorrelatedDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !owner.ReceiveOptimizationEnabled || !CanUseEntryTypeFacts()
                || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (ReadMonitorForward(function) is { } forward
                && localFunctions.TryGetValue((forward.Tail.Function, 2), out var target)
                && ReadCorrelatedDispatch(target) is not null)
            {
                // beam_ssa_recv:pu_is_ref_used counts demonitor/2 as a use.
                // It consumes the marker internally, so the mixed receive must
                // continue scanning from the original mailbox position.
                const int value = 0;
                const int marker = 1;
                const int frame = 2;
                EmitGeneralFrame(EntryCallLiveCount(forward.Producer, ReadNames(function.Clauses[0])), slots: frame);
                EmitEntryCall(forward.Producer);
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    value
                );
                EmitEntryCall(forward.Monitor, CallLocation(forward.Producer.Call, location));
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
                owner.EmitOrderedTailMoves([(1, 0)], [], [(0, value)]);
                EmitPreparedFrameTail(
                    new EntryCall(
                        forward.Tail,
                        null,
                        [],
                        []
                    ),
                    location,
                    frame
                );

                return true;
            }

            if (function.Clauses is not [{ Body: Expr.Receive }] || ReadCorrelatedDispatch(function) is not { } dispatch)
            {
                return false;
            }

            EmitCorrelatedDispatch(dispatch);

            return true;
        }

        private static string[] ReadNames(Clause clause) =>
            clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();

        private MonitorForward? ReadMonitorForward(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call producer },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal { Value: Atom }, Expr.Variable monitored]
                            } monitor
                        },
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable peer, Expr.Variable token]
                        } tail
                        ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(result, reference)
                || monitored.Name != result.Name || peer.Name != result.Name || token.Name != reference.Name
                || !owner.ResolvesErlangBif(monitor) || !entries.ContainsKey((tail.Function, 2)))
            {
                return null;
            }

            string[] names = ReadNames(clause);
            if (names.Contains(result.Name) || names.Contains(reference.Name)
                || ReadEntryCall(producer, names) is not { } first
                || ReadEntryCall(monitor, [monitored.Name]) is not { Module: ErlangModuleNames.Module } reserve)
            {
                return null;
            }

            return new MonitorForward(first, reserve, tail);
        }

        private CorrelatedDispatch? ReadCorrelatedDispatch(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (function.Arity != 2 || owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || function.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable peer, Pattern.Variable reference],
                        Body: Expr.Receive { Timeout: null, After: null, Clauses: var arms }
                    }
                ]
                || !DistinctBindings(peer, reference))
            {
                return null;
            }

            int width = 0;
            Atom? exit = null;
            Atom? result = null;
            Atom? envelope = null;
            var branches = new Dictionary<Atom, CorrelatedBranch>();
            var callers = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (Clause arm in arms)
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Tuple tuple] } || !HasTupleTag(tuple, out Atom tag))
                {
                    return null;
                }

                if (tuple.Items.Count > 3 && exit is null
                    && tuple.Items[1] is Pattern.Variable bound && bound.Name == reference.Name
                    && tuple.Items.Skip(2).SkipLast(1).All(item => item is Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    && tuple.Items[^1] is Pattern.Variable last && DistinctBindings(peer, reference, last)
                    && arm.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable returned] }
                    && returned.Name == last.Name)
                {
                    width = tuple.Items.Count;
                    exit = tag;
                    result = wrapper;
                    continue;
                }

                if (tuple.Items is not
                    [
                        _, Pattern.Variable sender,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, var payload] }
                    ]
                    || sender.Name != peer.Name || envelope is not null && !envelope.Equals(tag)
                    || arm.Body is not Expr.Sequence sequence
                    || ReadCorrelatedBranch(
                        key,
                        payload,
                        sequence,
                        peer,
                        reference,
                        function.Name,
                        callers
                    ) is not { } branch || !branches.TryAdd(key, branch))
                {
                    return null;
                }

                envelope = tag;
            }

            if (exit is null || result is null || envelope is null || branches.Count < 2
                || !branches.Values.Any(branch => branch.ConsumesMonitor))
            {
                return null;
            }

            // The typed reference comparison is valid only when every entry
            // either creates the monitor or forwards the unchanged reference.
            bool initialized = false;
            foreach (FunctionDefinition caller in localFunctions.Values)
            {
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference address && (address.Name, address.Arity) == signature)
                    {
                        return null;
                    }

                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || (call.Function, call.Arguments.Count) != signature || callers.Contains(call))
                    {
                        continue;
                    }

                    if (owner.IsDeclaredNative((caller.Name, caller.Arity))
                        || ReadMonitorForward(caller) is not { } forward || !ReferenceEquals(forward.Tail, call))
                    {
                        return null;
                    }

                    initialized = true;
                }
            }

            return initialized ? new CorrelatedDispatch(
                width,
                exit,
                result,
                envelope,
                branches.Values.OrderByDescending(branch => branch.Key, MapExpressionKeyOrder).ToArray()
            ) : null;
        }

        private void EmitCorrelatedDispatch(CorrelatedDispatch plan)
        {
            int scan = Label();
            int terminal = Label();
            int grouped = Label();
            var branches = plan.Branches.Select(branch => (
                Arm: branch,
                Target: Label(),
                Nested: Enumerable.Range(0, branch.ExtraLabels).Select(_ => Label()).ToArray()
            )).ToArray();
            int retry = Label();
            int wait = Label();

            EmitGeneralFrame(2, initializedByMoves: 2, slots: DispatchFrame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                DispatchMonitor
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                DispatchPeer
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(retry, [(3, grouped), (plan.ExitWidth, terminal)]);

            // Deferring the final field until after the tests keeps the
            // received tuple as the only live X root across the heap check.
            Mark(terminal);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, plan.ExitTag.Name, retry);
            EmitReceiveCompare(
                2,
                DispatchMonitor,
                retry,
                reference: true
            );
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(ReceiveMarkerClear, YRegisterTag, DispatchMonitor);
            owner.EmitTuplePart(0, plan.ExitWidth - 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.ResultTag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(DispatchFrame);

            // Each inner tag owns a disjoint branch. Only test the repeated
            // sender after its payload pattern succeeds. All failures retry.
            Mark(grouped);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(1, plan.Envelope.Name, retry);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                retry
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitAritySelect(1, branches.Length, retry);
            foreach (var (arm, target, _) in branches.Reverse())
            {
                owner.LiteralOperand(arm.Key);
                owner.Operand(LabelTag, target);
            }

            foreach (var (arm, target, nested) in branches)
            {
                Mark(target);
                if (arm.PayloadWidth > 0)
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        0,
                        arm.PayloadWidth,
                        retry
                    );
                }

                EmitReceiveCompare(
                    2,
                    DispatchPeer,
                    retry,
                    reference: false
                );
                arm.Emit(nested);
            }

            EmitWaitEdges(scan, retry, wait);
        }

        private CorrelatedBranch? ReadCorrelatedBranch(
            Atom key,
            Pattern payload,
            Expr.Sequence body,
            Pattern.Variable peer,
            Pattern.Variable reference,
            string loop,
            HashSet<Expr.Call> callers
        )
        {
            if (body.Items is
                [
                    Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.Demonitor,
                    Arguments: [Expr.Variable token, var options]
                } release,
                    var continuation
                ] && token.Name == reference.Name && owner.ResolvesErlangBif(release)
                && AttributeLiteral.TryNormalizeConstant(options, out Term optionList))
            {
                return ReadReleasedDispatch(
                    key,
                    payload,
                    peer,
                    reference,
                    release,
                    optionList,
                    continuation
                );
            }

            if (payload is not Pattern.Variable input || !DistinctBindings(peer, reference, input)
                || body.Items is not [.., Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable destination, Expr.Variable forwarded]
                } repeat] || repeat.Function != loop || destination.Name != peer.Name || forwarded.Name != reference.Name)
            {
                return null;
            }

            callers.Add(repeat);
            if (body.Items is
                [
                Expr.Receive
                {
                    Timeout: null, After: null, Clauses:
                    [
                        {
                            Guard: null,
                            Patterns: [Pattern.Variable bound],
                            Body: Expr.Sequence { Items: [Expr.Binary send, Expr.Literal] }
                        }
                    ]
                },
                _
                ]
                && bound.Name == input.Name && ReadReply(send, null, DispatchPeer - 1) is { } ack)
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    3,
                    false,
                    labels =>
                    {
                        SavePayload(DispatchScratch);
                        int scan = labels[0];
                        int retry = labels[1];
                        int wait = labels[2];
                        Mark(scan);
                        owner.Op(LoopReceive, LabelTag, wait);
                        owner.Operand(XRegisterTag, 0);
                        EmitReceiveCompare(
                            0,
                            DispatchScratch,
                            retry,
                            reference: false
                        );
                        owner.Op(TestHeap, BeamWire.UnsignedTag, ack.Constructions.Sum(item => item.HeapWords));
                        owner.Operand(BeamWire.UnsignedTag, ack.Live);
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitCallArgumentConstructions(
                            ack,
                            -1,
                            heapChecked: true,
                            afterConstruction: () => EmitRangeTrim(1, DispatchFrame - 1)
                        );
                        EmitMessageSource(send, location);
                        Repeat(1);
                        EmitWaitEdges(scan, retry, wait);
                    }
                );
            }

            if (body.Items is
                [
                    Expr.Match { Pattern: Pattern.Variable output, Value: Expr.Call invoke },
                    Expr.Binary response,
                    _
                ]
                && DistinctBindings(
                    peer,
                    reference,
                    input,
                    output
                )
                && ReadEntryCall(invoke, [input.Name]) is { } producer
                && ReadReply(response, output.Name, DispatchPeer) is { } reply)
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    0,
                    false,
                    _ =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitEntryCall(producer);
                        EmitCallArgumentConstructions(reply, -1);
                        EmitMessageSource(response, CallLocation(invoke, location));
                        Repeat(0);
                    }
                );
            }

            return null;

            CallArgumentConstructions? ReadReply(Expr.Binary operation, string? result, int slot)
            {
                if (operation is not { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple tuple }
                    || target.Name != peer.Name)
                {
                    return null;
                }

                var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
                if (result is not null)
                {
                    inputs.Add(result, 0);
                }

                return ReadCallArgumentConstructions(
                    [target, tuple],
                    -1,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [peer.Name] = slot },
                    inputs: inputs,
                    isSelf: IsReceiverSelf
                );
            }

            void Repeat(int trimmed)
            {
                owner.EmitOrderedTailMoves([], [], [(0, DispatchPeer - trimmed), (1, DispatchMonitor - trimmed)]);
                EmitPreparedFrameTail(
                    new EntryCall(
                        repeat,
                        null,
                        [],
                        []
                    ),
                    location,
                    DispatchFrame - trimmed
                );
            }
        }

        private void SavePayload(int slot)
        {
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.instructions.WriteByte(RemoveMessage);
        }

        private CorrelatedBranch? ReadReleasedDispatch(
            Atom key,
            Pattern payload,
            Pattern.Variable peer,
            Pattern.Variable reference,
            Expr.Call release,
            Term options,
            Expr continuation
        )
        {
            if (payload is Pattern.Variable input && DistinctBindings(input, peer, reference)
                && continuation is Expr.Case
                {
                    Value: Expr.Variable value,
                    Clauses:
                    [
                    { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Call call },
                    { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returned }
                    ]
                }
                && value.Name == input.Name
                && fallback.Name == VariableScopeNames.Wildcard && returned.Name == value.Name
                && HasTupleTag(tuple, out Atom tag)
                && tuple.Items.Count > 1 && tuple.Items.Count < FirstReservedXRegister
                && tuple.Items.Skip(1).All(item => item is Erlang.Pattern.Variable)
                && DistinctBindings([peer, reference, input, .. tuple.Items.Skip(1).Cast<Pattern.Variable>()])
                && tuple.Items.Count == call.Arguments.Count + 1
                && call.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name)
                    .SequenceEqual(tuple.Items.Skip(1).Cast<Pattern.Variable>().Select(item => item.Name))
                && TryResolveOrdinaryCallTarget(call, out string? module)
                && (module is null || !IsTrappingTailBif(module, call.Function, call.Arguments.Count)))
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    1,
                    true,
                    labels =>
                    {
                        Release();
                        owner.EmitRecordTest(
                            labels[0],
                            YRegisterTag,
                            DispatchPeer,
                            tag,
                            tuple.Items.Count
                        );
                        for (int field = 0; field < call.Arguments.Count; field++)
                        {
                            owner.EmitTuplePart(
                                DispatchPeer,
                                field + 1,
                                field,
                                YRegisterTag
                            );
                        }

                        Tail(call, module);
                        Mark(labels[0]);
                        owner.MoveToX0(YRegisterTag, DispatchPeer);
                        owner.EmitFrameReturn(DispatchFrame);
                    }
                );
            }

            if (payload is not Pattern.Tuple fields || fields.Items.Count != DispatchFrame
                || !fields.Items.All(item => item is Erlang.Pattern.Variable)
                || !DistinctBindings([peer, reference, .. fields.Items.Cast<Pattern.Variable>()])
                || continuation is not Expr.Call { Arguments: [Expr.Call { DynamicRemote: false, Module: not null } inner, Expr.List] } outer
                || !TryResolveOrdinaryCallTarget(outer, out string? target, allowControlTransfer: true)
                || target is not null && IsTrappingTailBif(target, outer.Function, outer.Arguments.Count))
            {
                return null;
            }

            string[] names = fields.Items.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            if (!inner.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name).SequenceEqual(names)
                || inner.Arguments.Count != names.Length)
            {
                return null;
            }

            // The peer and reference are dead after demonitor. Assign fields
            // to those free slots, consuming the source on its final read.
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            var loads = new List<(int Destination, int Source)>();
            for (int index = 0; index < names.Length; index++)
            {
                int slot = index == names.Length - 1 ? DispatchPeer : DispatchMonitor - index;
                saved.Add(names[index], slot);
                loads.Add((index, slot));
            }

            if (ReadCallArgumentConstructions(outer.Arguments, 0, saved) is not { } arguments)
            {
                return null;
            }

            return new CorrelatedBranch(
                key,
                fields.Items.Count,
                0,
                true,
                _ =>
                {
                    Release();
                    foreach (var (field, slot) in loads)
                    {
                        owner.Op(GetTupleElement, YRegisterTag, DispatchPeer);
                        owner.Operand(BeamWire.UnsignedTag, field);
                        owner.Operand(YRegisterTag, slot);
                    }

                    owner.EmitOrderedTailMoves([], [], loads);
                    owner.EmitCallLine(inner, CallLocation(release, location));
                    Call(inner.Module, inner.Function, inner.Arguments.Count);
                    EmitCallArgumentConstructions(arguments, 0);
                    EmitPreparedFrameTail(
                        new EntryCall(
                            outer,
                            target,
                            [],
                            []
                        ),
                        CallLocation(inner, location),
                        DispatchFrame
                    );
                }
            );

            void Release()
            {
                SavePayload(DispatchPeer);
                owner.EmitConstant(options, 1);
                owner.MoveToX0(YRegisterTag, DispatchMonitor);
                owner.EmitCallLine(release, location);
                Call(ErlangModuleNames.Module, release.Function, release.Arguments.Count);
                owner.Op(ReceiveMarkerClear, YRegisterTag, DispatchMonitor);
            }

            void Tail(Expr.Call tail, string? remote)
            {
                EmitPreparedFrameTail(
                    new EntryCall(
                        tail,
                        remote,
                        [],
                        []
                    ),
                    CallLocation(release, location),
                    DispatchFrame
                );
            }
        }

        private bool TryEmitTimedProcessMonitor(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable immediateTarget, Erlang.Pattern.Variable immediateTimeout],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable immediateTest, Right: Expr.Literal { Value: Integer equality } },
                    Body: Expr.Sequence direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable timeout],
                    Body: Expr.Sequence monitored
                }
                ]
                || !DistinctBindings(immediateTarget, immediateTimeout) || !DistinctBindings(target, timeout)
                || immediateTest.Name != immediateTimeout.Name
                || ReadEffects(direct) is not
                [
                    Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                    Arguments: [Expr.Variable directTarget, var directArgument]
                } stopDirect,
                    Expr.Literal directResult
                ]
                || directTarget.Name != immediateTarget.Name
                || !AttributeLiteral.TryNormalizeConstant(directArgument, out Term directOption)
                || ReadEffects(monitored) is not
                [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable reference,
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.Monitor, DynamicRemote: false,
                        Arguments: [Expr.Literal { Value: Atom { Name: "process" } category }, Expr.Variable monitorTarget]
                    } monitor
                },
                    Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                    Arguments: [Expr.Variable stopTarget, var stopArgument]
                } stop,
                    Expr.Receive
                {
                    Clauses:
                        [
                        {
                            Guard: null,
                            Patterns:
                                [
                                    Erlang.Pattern.Tuple
                                {
                                    Items:
                                        [
                                            Erlang.Pattern.Literal { Value: Atom { Name: "DOWN" } notification },
                                            Erlang.Pattern.Variable matchedReference,
                                            Erlang.Pattern.Literal { Value: Atom messageCategory },
                                            Erlang.Pattern.Variable matchedTarget,
                                            Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                        ]
                                }
                                ],
                            Body: var receivedBody
                        }
                        ],
                    Timeout: Expr.Variable delay, After: Expr.Sequence expired
                }
                ]
                || !DistinctBindings(target, timeout, reference) || target.Name != monitorTarget.Name
                || target.Name != stopTarget.Name || target.Name != matchedTarget.Name || reference.Name != matchedReference.Name
                || !ReadResult(receivedBody, out Term received)
                || !category.Equals(messageCategory) || timeout.Name != delay.Name
                || !owner.ResolvesErlangBif(monitor)
                || !AttributeLiteral.TryNormalizeConstant(stopArgument, out Term stopOption)
                || ReadEffects(expired) is not
                [
                    Expr.Call
                {
                    Function: AutoImportNames.Demonitor, DynamicRemote: false,
                    Arguments: [Expr.Variable discardReference, var discardOptions]
                } cleanup,
                    var expirationResult
                ]
                || !AttributeLiteral.TryNormalizeConstant(expirationResult, out Term expiration)
                || discardReference.Name != reference.Name || !owner.ResolvesErlangBif(cleanup)
                || !AttributeLiteral.TryNormalizeConstant(discardOptions, out Term cleanupOptions)
                || !HasGuardedProcessEntry(function))
            {
                return false;
            }

            const int referenceSlot = 0;
            const int timeoutSlot = 1;
            const int targetSlot = 2;
            const int frame = 3;
            int fallback = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();

            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(equality);
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(directOption, 1);
            owner.EmitCallLine(stopDirect, location);
            owner.EmitStaticRemoteCall(stopDirect);
            owner.EmitConstant(directResult.Value, 0);
            owner.EmitFrameReturn(0);

            Mark(fallback);
            EmitFrameAllocation(2, frame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                timeoutSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                targetSlot
            );
            owner.Op(ReceiveMarkerReserve, YRegisterTag, referenceSlot);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(category, 0);
            owner.EmitCallLine(monitor, location);
            Call(ErlangModuleNames.Module, monitor.Function, 2);
            owner.Op(ReceiveMarkerBind, YRegisterTag, referenceSlot);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                referenceSlot
            );
            owner.MoveRegister(
                YRegisterTag,
                targetSlot,
                XRegisterTag,
                0
            );
            owner.EmitConstant(stopOption, 1);
            var previous = CallLocation(monitor, location);
            owner.EmitCallLine(stop, previous);
            owner.EmitStaticRemoteCall(stop);
            owner.Op(ReceiveMarkerUse, YRegisterTag, referenceSlot);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                5,
                notification,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(0, 3, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(messageCategory);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(referenceSlot, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(targetSlot, PidTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, referenceSlot);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(received, 0);
            owner.EmitFrameReturn(frame);

            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.Operand(YRegisterTag, timeoutSlot);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(cleanupOptions, 1);
            owner.MoveRegister(
                YRegisterTag,
                referenceSlot,
                YRegisterTag,
                targetSlot
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(cleanup, CallLocation(stop, previous));
            Call(ErlangModuleNames.Module, cleanup.Function, 2);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.EmitConstant(expiration, 0);
            owner.EmitFrameReturn(1);

            return true;

            static bool ReadResult(Expr body, out Term value)
            {
                Expr result = body is Expr.Sequence sequence
                    && sequence.Items.Take(sequence.Items.Count - 1).All(item => item is Expr.Literal)
                    ? sequence.Items[^1] : body;

                return AttributeLiteral.TryNormalizeConstant(result, out value);
            }

            static Expr[] ReadEffects(Expr.Sequence sequence) =>
                [.. sequence.Items.SkipLast(1).Where(item => item is not Expr.Literal), sequence.Items[^1]];
        }

        private bool HasGuardedProcessEntry(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
                call.Arguments[0] is Expr.Variable forwarded
                && caller.Clauses.Any(clause => IsGuardedTail(clause.Body, call, forwarded.Name))
            );

        private bool IsGuardedTail(Expr body, Expr.Call tail, string name)
        {
            Expr value = body is Expr.Sequence sequence && sequence.Items.Take(sequence.Items.Count - 1).All(item => item is Expr.Literal)
                ? sequence.Items[^1] : body;

            return value is Expr.Case decision && decision.Clauses.Any(branch =>
                ReferenceEquals(branch.Body, tail) && branch.Patterns is [Erlang.Pattern.Variable parameter] && parameter.Name == name
                && branch.Guard is Expr.Call { Function: AutoImportNames.IsPid, Arguments: [Expr.Variable tested] } test
                && tested.Name == name && owner.ResolvesErlangBif(test));
        }
    }
}
