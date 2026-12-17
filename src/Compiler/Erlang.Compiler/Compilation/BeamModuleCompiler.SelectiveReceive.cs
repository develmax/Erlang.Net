using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private const int ReceiveMessageSlot = -1;
        private const string HibernateFunction = "hibernate";
        private Expr.Call? preparedReceiveCall;

        // Partition disjoint tuple arities and then literal tags. Within
        // one tag keep source order: a failed guard must see the original
        // message and reach the next row before retrying the mailbox.
        private bool TryEmitReceiveRoutes(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable state],
                        Body: Expr.Receive { Timeout: null, After: null } receive
                    }] || IsWildcard(state))
            {
                return false;
            }

            var triples = new Dictionary<Atom, List<Clause>>();
            Clause? pair = null;
            foreach (var row in receive.Clauses)
            {
                if (row.Patterns is not [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple])
                {
                    return false;
                }

                if (tuple.Items.Count == 2 && pair is null)
                {
                    pair = row;
                }
                else if (tuple.Items.Count == 3)
                {
                    if (!triples.TryGetValue(tag, out var group))
                    {
                        triples[tag] = group = [];
                    }
                    group.Add(row);
                }
                else
                {
                    return false;
                }
            }

            var arms = triples.OrderByDescending(entry => entry.Key, AtomDispatchOrder)
                .Select(entry => (entry.Key, Emit: PlanTripleRoute(entry.Value, state))).ToArray();
            if (arms.Length < 2 || arms.Any(arm => arm.Emit is null)
                || pair is null || PlanNestedRoute(pair, state) is not { } emitNested)
            {
                return false;
            }

            int scan = Label();
            int wide = Label();
            var targets = arms.Select(arm => (arm.Key, Target: Label(), Next: Label())).ToArray();
            int narrow = Label();
            int fallback = Label();
            int next = Label();
            int wait = Label();
            EmitFrameAllocation(1, 2);
            owner.EmitSlotKills([0]);
            SaveOutgoingX(0, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuardSelection();
            Mark(wide);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, next, targets.Reverse().Select(item => (item.Key, item.Target)));
            for (int i = 0; i < arms.Length; i++)
            {
                Mark(targets[i].Target);
                arms[i].Emit!(targets[i].Next);
            }
            Mark(narrow);
            emitNested(next, fallback);
            EmitWaitEdges(scan, next, wait);

            return true;

            void EmitTupleArityGuardSelection()
            {
                owner.Op(IsTuple, LabelTag, next);
                owner.Operand(XRegisterTag, 0);
                EmitTwoArities(
                    2,
                    narrow,
                    3,
                    wide,
                    next
                );
            }
        }

        private Action<int>? PlanTripleRoute(IReadOnlyList<Clause> rows, Pattern.Variable state)
        {
            if (rows is not [{ Patterns: [Pattern.Tuple { Items: [_, var key, var ignored] }] } head,
                { Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable field, var other] }] } rest]
                || !DistinctBindings(state, field))
            {
                return null;
            }

            if (head.Guard is null && key is Pattern.Literal literal
                && head.Body is Expr.Call { Arguments: [Expr.Call first] } direct
                && rest.Body is Expr.Call { Arguments: [Expr.Call second] } general
                && MatchesVariables(first.Arguments, state) && MatchesVariables(second.Arguments, field, state)
                && HasOrdinaryClosedTryTarget(direct) && HasOrdinaryClosedTryTarget(general)
                && TryResolveOrdinaryCallTarget(first, out _) && TryResolveOrdinaryCallTarget(second, out _)
                && IsUnused(ignored, [state], head.Body) && IsUnused(other, [state, field], rest.Body))
            {
                return next =>
                {
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(XRegisterTag, 2);
                    owner.LiteralOperand(literal.Value);
                    owner.instructions.WriteByte(RemoveMessage);
                    ReloadOutgoingY(1, 0);
                    EmitRangeTrim(2, 0);
                    EmitBranchCall(first, location);
                    EmitTerminalCallTail(
                        direct,
                        null,
                        true,
                        0
                    );
                    Mark(next);
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.instructions.WriteByte(RemoveMessage);
                    ReloadOutgoingY(1, 1);
                    EmitRangeTrim(2, 0);
                    EmitBranchCall(second, location);
                    EmitTerminalCallTail(
                        general,
                        null,
                        true,
                        0
                    );
                };
            }

            if (head.Guard is Expr.RecordAccess { Value: Expr.Variable record } flag && record.Name == state.Name
                && key is Pattern.Variable peer && DistinctBindings(state, peer)
                && IsUnused(ignored, [state, peer], head.Body)
                && head.Body is Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable to,
                    Right: Expr.Tuple { Items: [Expr.Call self, Expr.Literal tag] }
                } send
                && to.Name == peer.Name && IsReceiverSelf(self)
                && other is Pattern.Variable payload && DistinctBindings(state, field, payload)
                && rest.Body is Expr.Call forward && HasOrdinaryClosedTryTarget(forward)
                && MatchesVariables(
                    forward.Arguments,
                    field,
                    payload,
                    state
                ))
            {
                return next =>
                {
                    owner.EmitRecordTest(
                        next,
                        YRegisterTag,
                        1,
                        Term.A(flag.Name),
                        flag.Arity
                    );
                    EmitSavedRecordField(1, flag.Index, 1);
                    owner.EmitAtomTest(1, ErlangBooleanAtoms.True, next);
                    EmitOwnedRecordHeap(3, 3);
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitReceiverSelf(1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(tag.Value);
                    EmitMessageSource(send, location);
                    owner.EmitFrameReturn(2);

                    Mark(next);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    owner.instructions.WriteByte(RemoveMessage);
                    owner.EmitTuplePart(0, 2, 0);
                    ReloadOutgoingY(1, 2);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    EmitTerminalCallTail(
                        forward,
                        null,
                        true,
                        2
                    );
                };
            }

            return null;

            static bool IsUnused(Pattern pattern, Pattern.Variable[] inputs, Expr body) =>
                IsWildcard(pattern) || pattern is Pattern.Variable name && DistinctBindings([.. inputs, name])
                    && !LocalFunctionEntries.Walk(body).OfType<Expr.Variable>().Any(use => use.Name == name.Name);
        }

        private Action<int, int>? PlanNestedRoute(Clause clause, Pattern.Variable state)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom key },
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value, var ignored] }]
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call predicate, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Call self, Expr.Variable captured, Expr.Variable source] } produce] } yes
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Call no
                        }]
                    }
                }
                || !DistinctBindings(state, value)
                || !IsWildcard(ignored) && !(ignored is Pattern.Variable unused && DistinctBindings(state, value, unused))
                || !MatchesVariables(predicate.Arguments, value, state) || !ReturnsCheckedBoolean(predicate)
                || !TryResolveOrdinaryCallTarget(predicate, out _)
                || !IsReceiverSelf(self) || captured.Name != value.Name || source.Name != state.Name
                || !MatchesVariables(no.Arguments, state) || !HasOrdinaryClosedTryTarget(yes)
                || !HasOrdinaryClosedTryTarget(no) || !TryResolveOrdinaryCallTarget(produce, out _))
            {
                return null;
            }

            return (next, fallback) =>
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitAtomTest(1, key.Name, next);
                EmitDetailRecordTest(
                    0,
                    3,
                    tag,
                    next
                );
                owner.instructions.WriteByte(RemoveMessage);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                var tested = EmitBranchCall(predicate, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, fallback);
                EmitReceiverSelf(0);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 2);
                EmitRangeTrim(2, 0);
                EmitBranchCall(produce, tested);
                EmitTerminalCallTail(
                    yes,
                    null,
                    true,
                    0
                );
                Mark(fallback);
                ReloadOutgoingY(1, 0);
                EmitTerminalCallTail(
                    no,
                    null,
                    true,
                    2
                );
            };
        }

        private bool TryEmitLiteralTimeoutReceive(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Receive
                    {
                        Clauses.Count: 0,
                        Timeout: { } timeout, After: Expr.Literal result
                    }
                } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            if (timeout is Expr.Variable variable)
            {
                int index = Array.FindIndex(clause.Patterns.ToArray(), pattern => pattern is Pattern.Variable parameter
                    && parameter.Name == variable.Name);
                if (index < 0 || ReadPrivateIntegerConstant(function, index, new()) is not { } value)
                {
                    return false;
                }

                timeout = new Expr.Literal(value);
            }

            if (timeout is not Expr.Literal { Value: Integer integer } || integer.Value <= 0 || integer.Value > uint.MaxValue)
            {
                return false;
            }

            EmitFrameAllocation(0, 0);
            int wait = Label();
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, wait);
            GuardOperand(timeout, null);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.instructions.WriteByte(Move);
            owner.LiteralOperand(result.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private Integer? ReadPrivateIntegerConstant(FunctionDefinition function, int index, HashSet<(string, int, int)> path)
        {
            var target = (function.Name, function.Arity);
            var key = (function.Name, function.Arity, index);
            if (owner.exportedFunctions.Contains(target) || !path.Add(key))
            {
                return null;
            }

            Integer? agreed = null;
            foreach (var caller in localFunctions.Values)
            {
                foreach (var clause in caller.Clauses)
                {
                    foreach (var expression in LocalFunctionEntries.ClauseExpressions([clause]).SelectMany(LocalFunctionEntries.Walk))
                    {
                        if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == target)
                        {
                            path.Remove(key);

                            return null;
                        }

                        if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                            || (call.Function, call.Arguments.Count) != target)
                        {
                            continue;
                        }

                        Integer? actual = (call.Arguments[index] as Expr.Literal)?.Value as Integer;
                        if (call.Arguments[index] is Expr.Variable argument)
                        {
                            if (ReferenceEquals(caller, function)
                                && clause.Patterns[index] is Pattern.Variable parameter
                                && parameter.Name == argument.Name && ContainsTimeoutCall(clause.Body, call))
                            {
                                // A recursive edge carrying the same argument preserves the entry fact.
                                continue;
                            }

                            actual = ReadBoundTimeout(clause.Body, call, argument.Name);
                        }

                        if (actual is null && ReferenceEquals(clause.Body, call)
                            && call.Arguments[index] is Expr.Variable forwarded)
                        {
                            int parameter = Array.FindIndex(clause.Patterns.ToArray(), pattern => pattern is Pattern.Variable input
                                && input.Name == forwarded.Name);
                            if (parameter >= 0)
                            {
                                actual = ReadPrivateIntegerConstant(caller, parameter, path);
                            }
                        }

                        if (actual is null || agreed is not null && !agreed.Equals(actual))
                        {
                            path.Remove(key);

                            return null;
                        }

                        agreed = actual;
                    }
                }
            }

            path.Remove(key);

            return agreed;
        }

        private static Integer? ReadBoundTimeout(Expr body, Expr.Call call, string name)
        {
            if (body is not Expr.Sequence sequence)
            {
                return null;
            }

            Integer? value = null;
            foreach (var item in sequence.Items)
            {
                if (ContainsTimeoutCall(item, call))
                {
                    return value;
                }

                if (item is Expr.Match { Pattern: Pattern.Variable variable, Value: Expr.Literal { Value: Integer literal } }
                    && variable.Name == name)
                {
                    value = literal;
                }
            }

            return null;
        }

        private static bool ContainsTimeoutCall(Expr body, Expr.Call call) =>
            ReferenceEquals(body, call) || body switch
            {
                Expr.Sequence sequence => sequence.Items.Any(item => ContainsTimeoutCall(item, call)),
                Expr.Match match => ContainsTimeoutCall(match.Value, call),
                Expr.Case selection => selection.Clauses.Any(clause => ContainsTimeoutCall(clause.Body, call)),
                Expr.Receive receive => receive.Clauses.Any(clause => ContainsTimeoutCall(clause.Body, call)),
                Expr.Try attempt => ContainsTimeoutCall(attempt.Body, call),
                _ => false
            };

        private bool TryEmitOrderedReceiveSequence(Expr.Sequence sequence)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || !ReadOrderedReceiveCount(sequence, terminal: true, out int count) || count < 2)
            {
                return false;
            }

            var coldBlocks = new List<(int Scan, int Retry, int Wait)>(count);
            EmitOrderedReceiveContinuation(sequence, coldBlocks);
            for (int index = coldBlocks.Count - 1; index >= 0; index--)
            {
                var (scan, retry, wait) = coldBlocks[index];
                Mark(retry);
                owner.Op(LoopReceiveEnd, LabelTag, scan);
                Mark(wait);
                owner.Op(Wait, LabelTag, scan);
            }

            return true;
        }

        private bool ReadOrderedReceiveCount(Expr expression, bool terminal, out int count)
        {
            count = 0;
            switch (expression)
            {
                case Expr.Sequence sequence when terminal && sequence.Items[^1] is Expr.Receive:
                    foreach (Expr item in sequence.Items.Take(sequence.Items.Count - 1))
                    {
                        if (!ReadOrderedReceiveCount(item, terminal: false, out int part))
                        {
                            return false;
                        }

                        count += part;
                    }

                    if (!ReadOrderedReceiveCount(sequence.Items[^1], terminal: true, out int last))
                    {
                        return false;
                    }

                    count += last;

                    return true;
                case Expr.Receive { Timeout: null, After: null, Clauses: [var clause] }
                    when IsFlatUnguardedReceiveTuple(clause):
                    // Discarded receives cannot introduce a binding visible to a
                    // later expression under this layout. Direct effects keep
                    // the normal evaluation and slot management.
                    if (!terminal && (clause.Patterns.SelectMany(Semantics.Variables).Any(name =>
                            name != VariableScopeNames.Wildcard && !variables.ContainsKey(name))
                        || clause.Body is not (Expr.Call or Expr.Literal or Expr.Variable))
                        || !ReadOrderedReceiveCount(clause.Body, terminal, out int nested))
                    {
                        return false;
                    }

                    count = nested + 1;

                    return true;
                case Expr.Call:
                case Expr.Literal:
                case Expr.Variable:
                    return true;
                default:
                    return false;
            }
        }

        private void EmitOrderedReceiveContinuation(Expr continuation, List<(int Scan, int Retry, int Wait)> coldBlocks)
        {
            if (continuation is Expr.Sequence sequence)
            {
                for (int index = 0; index < sequence.Items.Count - 1; index++)
                {
                    if (sequence.Items[index] is Expr.Receive receive)
                    {
                        EmitReceive(receive, discardResult: true, coldBlocks: coldBlocks);
                    }
                    else
                    {
                        EmitOrderedReceiveEffect(sequence, index);
                    }
                }

                continuation = sequence.Items[^1];
            }

            EmitReceive((Expr.Receive)continuation, terminal: true, coldBlocks: coldBlocks);
        }

        private void EmitOrderedReceiveEffect(Expr.Sequence sequence, int index)
        {
            Expr item = sequence.Items[index];
            var bindings = variables.Select(pair => new Pattern.Variable(pair.Key)).ToArray();
            if (index == sequence.Items.Count - 2 && item is Expr.Call { DynamicRemote: false } call
                && deferredPairMembers.Count == 0 && TryResolveOrdinaryCall(call, out string? module)
                && call.Arguments.OfType<Expr.Variable>().All(argument => variables.ContainsKey(argument.Name))
                && ReadUsedEntryParameters(new Clause(bindings, null, sequence.Items[^1])) is { } used)
            {
                var retained = used.Select(name => variables[name]).ToHashSet();
                int[] expired = call.Arguments.OfType<Expr.Variable>().Select(argument => variables[argument.Name])
                    .Where(slot => !retained.Contains(slot)).Distinct().Order().ToArray();
                if (expired.Length != 0)
                {
                    for (int argument = call.Arguments.Count - 1; argument >= 0; argument--)
                    {
                        EmitFinalCallOperand(call.Arguments[argument], argument);
                    }

                    // The last call consumes the loaded values in X. No later
                    // receive or nested guard uses those saved Y homes.
                    owner.EmitSlotKills(expired);
                    owner.EmitCallLine(call, location);
                    Call(module, call.Function, call.Arguments.Count);

                    return;
                }
            }

            DiscardSequenceItem(
                sequence.Items,
                index,
                null,
                reuseCallSlots: true
            );
        }

        private void EmitReceive(
            Expr.Receive receive,
            IReadOnlyList<string>? exports = null,
            bool terminal = false,
            int? freshReferenceSlot = null,
            bool discardResult = false,
            List<(int Scan, int Retry, int Wait)>? coldBlocks = null
        )
        {
            Expr? timeout = receive.Timeout;
            if (timeout is Expr.Variable timeoutVariable && parentFunction is { Clauses: [var entryClause] } function
                && ReferenceEquals(entryClause.Body, receive) && HasUnconditionalParameters(entryClause))
            {
                int index = Array.FindIndex(entryClause.Patterns.ToArray(), pattern => pattern is Pattern.Variable parameter
                    && parameter.Name == timeoutVariable.Name);
                if (index >= 0 && ReadPrivateIntegerConstant(function, index, new()) is { } value
                    && value.Value > 0 && value.Value <= uint.MaxValue)
                {
                    timeout = new Expr.Literal(value);
                }
            }

            bool infinite = timeout is null or Expr.Literal { Value: Atom { Name: ReceiveTimeoutAtoms.Infinity } };
            // Delay-only receives do not install a matcher that could replace X0.
            bool timeoutInRegister = !infinite && receive.Clauses.Count == 0 && coldBlocks is null
                && freshReferenceSlot is null && !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && timeout is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(timeout!, out _);
            if (timeoutInRegister)
            {
                Expression(timeout!);
            }

            int? timeoutSlot = infinite || timeoutInRegister ? null : GuardSlot(timeout!, null);
            var original = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            var joined = ReserveBranchExports(exports);
            bool tupleOnly = receive.Clauses.All(clause => clause.Patterns[0] is Pattern.Tuple);
            var arityGroups = tupleOnly
                ? receive.Clauses.GroupBy(clause => ((Pattern.Tuple)clause.Patterns[0]).Items.Count)
                    .OrderBy(group => group.Key).ToArray()
                : [];
            SharedReceiveTail? sharedTail = terminal && exports is null && freshReferenceSlot is null
                && !owner.ModuleOptimizationDisabled
                && timeout is Expr.Literal { Value: Integer { Value.IsZero: true } }
                ? ReadSharedReceiveTail(arityGroups)
                : null;
            int scan = Label();
            bool orderedReceive = terminal && arityGroups.Length > 1;
            // The arity table points forward to branches, then retry and wait.
            int[]? layoutLabels = orderedReceive
                ? Enumerable.Range(0, receive.Clauses.Count + 2).Select(_ => Label()).ToArray()
                : null;
            int wait = layoutLabels is not null ? layoutLabels[^1] : receive.Clauses.Count == 0 ? scan : Label();
            int done = terminal || coldBlocks is not null ? 0 : Label();
            int deferredRetry = 0;
            if (coldBlocks is not null)
            {
                // Linearize the success continuation first and retain the
                // independent retry/wait pair in reverse nesting order.
                deferredRetry = Label();
                coldBlocks.Add((scan, deferredRetry, wait));
            }

            if (freshReferenceSlot is int reference)
            {
                owner.Op(ReceiveMarkerUse, YRegisterTag, reference);
            }

            Mark(scan);
            if (receive.Clauses.Count != 0)
            {
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                var scratch = new Dictionary<int, int>();

                int message;
                if (tupleOnly)
                {
                    // No clause can bind the whole message to a variable.
                    message = ReceiveMessageSlot;
                    // Flat patterns without guards only use the message and their scratch registers.
                    bool keepMessageInX0 = receive.Clauses.All(IsFlatUnguardedReceiveTuple);
                    scratch.Add(message, keepMessageInX0 ? 0 : 1);
                    if (!keepMessageInX0)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                    }
                }
                else if (receive.Clauses.All(clause => clause.Guard is null
                    && (clause.Patterns[0] is Pattern.Literal { Value: Atom }
                        || clause.Patterns[0] is Pattern.Variable variable && !original.ContainsKey(variable.Name))))
                {
                    // Atom tests and fresh variable bindings leave the received value in X0.
                    message = Slot();
                    scratch.Add(message, 0);
                }
                else
                {
                    owner.receiveScratchRegisters = scratch;
                    message = Save();
                    owner.receiveScratchRegisters = null;
                }
                int branchBase = nextSlot;
                int branchLimit = branchBase;
                bool exhaustive = false;
                // Distinct tuple arities cannot match the same message. Within an arity
                // group, keep source order so guards and overlapping patterns behave as before.
                int retry = deferredRetry;
                var groups = new List<(int Label, IReadOnlyList<Clause> Clauses, int[]? ClauseLabels)>();
                if (sharedTail is { } shared && layoutLabels is not null)
                {
                    retry = layoutLabels[^2];
                    EmitSharedReceiveTail(
                        shared,
                        arityGroups,
                        layoutLabels,
                        joined
                    );
                }
                else if (arityGroups.Length > 1)
                {
                    retry = layoutLabels is null ? Label() : layoutLabels[^2];
                    var cases = new (int Arity, int Label)[arityGroups.Length];
                    int offset = 0;
                    for (int index = cases.Length - 1; index >= 0; index--)
                    {
                        Clause[] clauses = arityGroups[index].ToArray();
                        int label = layoutLabels is null ? 0 : layoutLabels[offset];
                        int[]? clauseLabels = layoutLabels?[(offset + 1)..(offset + clauses.Length)];
                        groups.Add((label, clauses, clauseLabels));
                        offset += clauses.Length;
                    }
                    for (int index = 0; index < cases.Length; index++)
                    {
                        int groupIndex = cases.Length - 1 - index;
                        var group = groups[groupIndex];
                        int label = layoutLabels is null ? Label() : group.Label;
                        cases[index] = (arityGroups[index].Key, label);
                        groups[groupIndex] = (label, group.Clauses, group.ClauseLabels);
                    }
                    owner.EmitTupleArityDispatch(retry, cases);
                }
                else
                {
                    groups.Add((0, receive.Clauses, null));
                }

                foreach (var group in groups)
                {
                    if (group.Label != 0)
                    {
                        Mark(group.Label);
                    }

                    bool sharedFields = group.Label != 0 && scratch[message] == 0
                        && TryEmitSharedReceiveFields(group.Clauses, original, retry);
                    for (int index = 0; index < group.Clauses.Count; index++)
                    {
                        Clause clause = group.Clauses[index];
                        variables = new(original, StringComparer.Ordinal);
                        nextSlot = branchBase;
                        int next = deferredRetry != 0 || group.Label != 0 && index == group.Clauses.Count - 1
                            ? retry : group.ClauseLabels?[index] ?? Label();
                        if (!IsReceivePattern(clause.Patterns[0]))
                        {
                            throw new NotSupportedException(UnsupportedReceivePattern(clause.Patterns[0]));
                        }
                        if (clause.Guard is { } guard
                            && LocalFunctionEntries.Walk(guard).FirstOrDefault(item => !IsReceiveGuardExpression(item)) is { } unsupported)
                        {
                            throw new NotSupportedException(UnsupportedReceiveGuard(unsupported));
                        }

                        int? resultField = terminal && !sharedFields ? ReadReceiveResultField(clause) : null;
                        int previousPeak = peakSlot;
                        var clauseScratch = new Dictionary<int, int>(scratch);
                        owner.receiveScratchRegisters = clauseScratch;
                        try
                        {
                            if (sharedFields)
                            {
                                BindSharedReceiveFields((Pattern.Tuple)clause.Patterns[0], clauseScratch, next);
                            }
                            else if (!(terminal && group.Label != 0 && group.Clauses.Count == 1
                                && freshReferenceSlot is null && joined.Length == 0 && clauseScratch[message] == 0
                                && TryEmitReceiveColumns(
                                    receive,
                                    clause,
                                    resultField,
                                    next
                                ))
                                && !(terminal && receive.Clauses.Count == 1 && group.Label == 0
                                && TryEmitLiteralBeforeBoundReceiveCheck(
                                    clause,
                                    clauseScratch,
                                    message,
                                    next
                                )))
                            {
                                Pattern(
                                    clause.Patterns[0],
                                    message,
                                    next,
                                    checkedShape: group.Label != 0 ? clause.Patterns[0] : null,
                                    checkedTupleTag: false,
                                    receiveResultField: resultField,
                                    useLastBoundReceiveField: deferredRetry != 0
                                );
                            }
                            Guard(clause.Guard, next);
                        }
                        finally
                        {
                            owner.receiveScratchRegisters = null;
                        }

                        bool emittedBranch = terminal && IsFlatUnguardedReceiveTuple(clause)
                            && (TryEmitReceiveRegisterException(
                                clause.Body,
                                clauseScratch,
                                branchBase,
                                previousPeak
                            )
                                || TryEmitReceiveRegisterListCall(
                                    clause.Body,
                                    clauseScratch,
                                    branchBase,
                                    previousPeak
                                ));
                        if (!emittedBranch)
                        {
                            if (freshReferenceSlot is int matchedReference)
                            {
                                owner.Op(ReceiveMarkerClear, YRegisterTag, matchedReference);
                            }

                            owner.instructions.WriteByte(RemoveMessage);
                        }
                        if (!emittedBranch && resultField.HasValue)
                        {
                            owner.EmitFrameReturn(frameSize);
                        }
                        else if (!emittedBranch && terminal && clause.Body is Expr.Variable result
                            && variables.TryGetValue(result.Name, out int resultSlot)
                            && clauseScratch.TryGetValue(resultSlot, out int resultRegister))
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                resultRegister,
                                XRegisterTag,
                                0
                            );
                            owner.EmitFrameReturn(frameSize);
                        }
                        else if (!emittedBranch)
                        {
                            if (!terminal || clause.Body is not (Expr.Variable or Expr.Literal))
                            {
                                foreach (int slot in variables.Values.Distinct())
                                {
                                    if (clauseScratch.TryGetValue(slot, out int register))
                                    {
                                        owner.MoveRegister(
                                            XRegisterTag,
                                            register,
                                            YRegisterTag,
                                            slot
                                        );
                                    }
                                }
                            }
                            if (terminal && coldBlocks is not null && clause.Body is (Expr.Receive or Expr.Sequence))
                            {
                                EmitOrderedReceiveContinuation(clause.Body, coldBlocks);
                            }
                            else
                            {
                                EmitReceiveBranch(
                                    clause.Body,
                                    joined,
                                    terminal,
                                    discardResult
                                );
                            }
                        }
                        if (terminal && clause.Body is Expr.Variable or Expr.Literal
                            && IsFlatUnguardedReceiveTuple(clause))
                        {
                            // Only the scratch registers are used by this pattern and its result.
                            peakSlot = previousPeak;
                            nextSlot = branchBase;
                        }
                        branchLimit = Math.Max(branchLimit, nextSlot);
                        if (!terminal && coldBlocks is null)
                        {
                            JumpTo(done);
                        }
                        if (clause.Guard is null or Expr.Literal { Value: Atom { Name: "true" } }
                            && clause.Patterns[0] is Pattern.Variable variable
                            && (variable.Name == VariableScopeNames.Wildcard || !original.ContainsKey(variable.Name)))
                        {
                            exhaustive = true;
                            break;
                        }
                        if (next != retry)
                        {
                            Mark(next);
                        }
                    }
                }

                nextSlot = branchLimit;
                if (coldBlocks is null)
                {
                    if (retry != 0)
                    {
                        Mark(retry);
                    }

                    if (!exhaustive)
                    {
                        owner.Op(LoopReceiveEnd, LabelTag, scan);
                    }
                    Mark(wait);
                }
            }

            variables = new(original, StringComparer.Ordinal);
            if (infinite)
            {
                if (coldBlocks is null)
                {
                    owner.Op(Wait, LabelTag, scan);
                }
            }
            else
            {
                // Pinned codegen emits only timeout for an immediate integer zero.
                if (timeout is not Expr.Literal { Value: Integer { Value.IsZero: true } })
                {
                    owner.Op(WaitTimeout, LabelTag, scan);
                    if (timeoutInRegister)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        GuardOperand(timeout!, timeoutSlot);
                    }
                }

                owner.instructions.WriteByte(ReceiveTimeout);
                EmitReceiveBranch(
                    receive.After!,
                    joined,
                    terminal,
                    discardResult
                );
            }

            if (!terminal && coldBlocks is null)
            {
                Mark(done);
            }
            variables = original;
            foreach (var (name, slot) in joined)
            {
                variables.Add(name, slot);
            }
        }

        // A variable already bound outside the receive becomes an implicit
        // equality guard. The literal pattern columns are matched first.
        // Sink the sole returned field to the successful edge, and omit
        // unrelated fresh bindings only when the clause cannot export them.
        private bool TryEmitReceiveColumns(
            Expr.Receive receive,
            Clause clause,
            int? resultField,
            int failure
        )
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || clause.Patterns[0] is not Pattern.Tuple tuple || !IsFlatUnguardedReceiveTuple(clause)
                || resultField is null && !AttributeLiteral.TryNormalizeConstant(clause.Body, out _))
            {
                return false;
            }

            var fields = new List<(int Index, Term? Literal, string? Binding)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is Pattern.Literal literal)
                {
                    fields.Add((index, literal.Value, null));
                }
                else if (tuple.Items[index] is Pattern.Variable variable && !IsWildcard(variable))
                {
                    if (!seen.Add(variable.Name) || deferredPairMembers.ContainsKey(variable.Name))
                    {
                        return false;
                    }
                    if (variables.ContainsKey(variable.Name))
                    {
                        fields.Add((index, null, variable.Name));
                    }
                }
            }

            if (!fields.Any(field => field.Binding is not null))
            {
                return false;
            }

            for (int i = 0; i < fields.Count; i++)
            {
                owner.EmitTupleElement(fields[i].Index, Register(i));
            }
            foreach (int i in Enumerable.Range(0, fields.Count).OrderBy(i => fields[i].Literal is null))
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, Register(i));
                if (fields[i].Literal is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    string name = fields[i].Binding!;
                    int type = ReadReceiveEntryType(receive, name);
                    if (type == 0)
                    {
                        owner.Operand(YRegisterTag, variables[name]);
                    }
                    else
                    {
                        owner.EmitTypedRegister(variables[name], type, registerTag: YRegisterTag);
                    }
                }
            }
            if (resultField is int field)
            {
                owner.EmitTupleElement(field, 0);
            }

            return true;

            int Register(int index) => resultField is null && index == fields.Count - 1 ? 0 : index + 1;
        }

        private int ReadReceiveEntryType(Expr.Receive receive, string name)
        {
            if (parentFunction is not { Clauses: [var entry] } target || !ReferenceEquals(entry.Body, receive)
                || !HasUnconditionalParameters(entry) || owner.IsDeclaredNative((target.Name, target.Arity)))
            {
                return 0;
            }

            int index = Array.FindIndex(entry.Patterns.ToArray(), p => p is Pattern.Variable arg && arg.Name == name);
            int types = 0;
            if (index < 0 || !HasOnlyLocalCalls(target, target.Arity, Accept))
            {
                return 0;
            }

            return types;

            bool Accept(FunctionDefinition caller, Expr.Call call)
            {
                switch (call.Arguments[index])
                {
                    case Expr.Literal { Value: Atom }:
                        types |= AtomTypeBits;

                        return true;
                    case Expr.Call { DynamicRemote: false, Function: AutoImportNames.Monitor, Arguments.Count: 2 } monitor
                        when owner.ResolvesErlangBif(monitor):
                        types |= ReferenceTypeBits;

                        return true;
                    case Expr.Variable value when ReferenceEquals(caller, target):
                        return ReferenceEquals(receive.After, call) && value.Name == name;
                    case Expr.Variable value when caller.Clauses is [{ Guard: { } guard, Body: var body }]
                        && (ReferenceEquals(body, call)
                            || body is Expr.Sequence sequence && ReferenceEquals(sequence.Items[^1], call))
                        && IsDirectStateBif(guard, AutoImportNames.IsPid, value.Name):
                        types |= PidTypeBits;

                        return true;
                    default:
                        return false;
                }
            }
        }

        private bool TryEmitLiteralBeforeBoundReceiveCheck(
            Clause clause,
            IReadOnlyDictionary<int, int> scratch,
            int message,
            int failure
        )
        {
            if (!CanUseEntryTypeFacts() || !scratch.TryGetValue(message, out int selector) || selector != 0
                || clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Literal { Value: Atom tag },
                        Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Pattern.Literal { Value: Atom literal }
                    ]
                    }],
                    Body: Expr.Literal
                }
                || !variables.TryGetValue(binding.Name, out int bound)
                || deferredPairMembers.ContainsKey(binding.Name) || scratch.ContainsKey(bound))
            {
                return false;
            }

            // The existing binding is an implicit guard in Core Erlang.
            // Inspect both fields, test the literal pattern, then test that guard.
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                selector,
                tag,
                3
            );
            owner.EmitTupleElement(1, 1);
            owner.EmitTupleElement(2, 0);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(literal);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, bound);

            return true;
        }

        private bool TryEmitSharedReceiveFields(
            IReadOnlyList<Clause> clauses, IReadOnlyDictionary<string, int> original, int retry)
        {
            if (clauses is not [
                { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal leftTag, Pattern.Variable bound, Pattern.Variable leftValue] }] },
                { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal rightTag, Pattern.Variable key, Pattern.Variable rightValue] }] }
            ] || leftTag.Value is not Atom tag || !Equals(tag, rightTag.Value)
                || !original.ContainsKey(bound.Name) || !IsFresh(leftValue) || !IsFresh(key) || !IsFresh(rightValue)
                || key.Name == rightValue.Name)
            {
                return false;
            }

            owner.EmitTupleElement(0, 1);
            owner.EmitTupleElement(1, 2);
            owner.EmitTupleElement(2, 0);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(tag);

            return true;

            bool IsFresh(Pattern.Variable variable) => variable.Name != VariableScopeNames.Wildcard
                && !original.ContainsKey(variable.Name) && !deferredPairMembers.ContainsKey(variable.Name);
        }

        private void BindSharedReceiveFields(Pattern.Tuple tuple, Dictionary<int, int> scratch, int failure)
        {
            var key = (Pattern.Variable)tuple.Items[1];
            if (variables.TryGetValue(key.Name, out int bound))
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(YRegisterTag, bound);
            }
            else
            {
                Bind(key, 2);
            }
            Bind((Pattern.Variable)tuple.Items[2], 0);

            void Bind(Pattern.Variable variable, int register)
            {
                int slot = Slot();
                variables.Add(variable.Name, slot);
                scratch[slot] = register;
            }
        }

        private bool TryEmitReceiveRegisterException(
            Expr body,
            IReadOnlyDictionary<int, int> scratch,
            int branchBase,
            int previousPeak
        )
        {
            if (body is not Expr.Call
                {
                    DynamicRemote: false, Module: null or ErlangModuleNames.Module,
                    Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw,
                    Arguments: [Expr.Tuple tuple]
                } call || !owner.ResolvesErlangBif(call))
            {
                return false;
            }

            int scratchRegister = -1;
            foreach (Expr item in tuple.Items)
            {
                if (item is Expr.Variable variable && variables.TryGetValue(variable.Name, out int slot)
                    && !deferredPairMembers.ContainsKey(variable.Name))
                {
                    if (scratch.TryGetValue(slot, out int register))
                    {
                        if (scratchRegister >= 0 && scratchRegister != register)
                        {
                            return false;
                        }
                        scratchRegister = register;
                    }
                }
                else if (!AttributeLiteral.TryNormalizeConstant(item, out _))
                {
                    return false;
                }
            }

            if (scratchRegister < 0)
            {
                return false;
            }

            peakSlot = previousPeak;
            nextSlot = branchBase;
            if (scratchRegister != 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    scratchRegister,
                    XRegisterTag,
                    0
                );
            }
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            foreach (Expr item in tuple.Items)
            {
                if (item is Expr.Variable variable)
                {
                    int slot = variables[variable.Name];
                    if (scratch.ContainsKey(slot))
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, slot);
                    }
                }
                else
                {
                    GuardOperand(item, null);
                }
            }

            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
            owner.Operand(BeamWire.UnsignedTag, frameSize);

            return true;
        }

        private bool TryEmitReceiveRegisterListCall(
            Expr body,
            IReadOnlyDictionary<int, int> scratch,
            int branchBase,
            int previousPeak
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Value: Expr.Call
                        {
                            Module: not null and not ErlangModuleNames.Module, DynamicRemote: false,
                            Arguments: [var constant, Expr.List { Items: [Expr.Variable first, Expr.Variable second], Tail: null }]
                        } call
                    }, ..]
                } sequence
                || !AttributeLiteral.TryNormalizeConstant(constant, out _)
                || !variables.TryGetValue(first.Name, out int firstSlot) || !scratch.TryGetValue(firstSlot, out int firstRegister)
                || !variables.TryGetValue(second.Name, out int secondSlot) || !scratch.TryGetValue(secondSlot, out int secondRegister)
                || firstRegister == secondRegister
                || TryForwardReceiveCall(sequence) is not { } forwarded)
            {
                return false;
            }

            var scratchBindings = variables.Where(binding => scratch.ContainsKey(binding.Value))
                .Select(binding => (Pattern)new Pattern.Variable(binding.Key)).ToArray();
            var rest = sequence with { Items = sequence.Items.Skip(1).ToArray() };
            if (ReadUsedEntryParameters(new Clause(scratchBindings, null, rest)) is not { Count: 0 })
            {
                return false;
            }

            foreach (var binding in scratchBindings.Cast<Pattern.Variable>())
            {
                variables.Remove(binding.Name);
            }
            peakSlot = previousPeak;
            nextSlot = branchBase;

            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, Math.Max(firstRegister, secondRegister) + 1);
            if (firstRegister != 1 && secondRegister != 1)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    secondRegister,
                    XRegisterTag,
                    1
                );
                secondRegister = 1;
            }
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(PutList, XRegisterTag, secondRegister);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, secondRegister);
            owner.Op(PutList, XRegisterTag, firstRegister);
            owner.Operand(XRegisterTag, secondRegister);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(constant, 0);
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, 2);

            var previousCall = preparedReceiveCall;
            preparedReceiveCall = call;
            try
            {
                EmitReceiveBranch(forwarded, [], terminal: true);
            }
            finally
            {
                preparedReceiveCall = previousCall;
            }

            return true;
        }

        private static Expr.Call? ReadHibernateCall(Expr? body) => body is Expr.Call
        { Module: ErlangModuleNames.Module, DynamicRemote: false, Function: HibernateFunction, Arguments.Count: 3 } call
            ? call
            : null;

        private void EmitReceiveBranch(
            Expr body,
            (string Name, int Slot)[] joined,
            bool terminal,
            bool discardResult = false
        )
        {
            if (!terminal)
            {
                if (!discardResult || joined.Length != 0 || body is not Expr.Literal)
                {
                    EmitExportingBranch(body, joined);
                }

                StoreBranchExports(joined);

                return;
            }

            if (body is Expr.Sequence sequence && TryForwardReceiveCall(sequence) is { } forwarded)
            {
                body = forwarded;
            }

            if (TailLocal(body, reuseCallSlots: true))
            {
                return;
            }

            if (ReadHibernateCall(body) is { } hibernate)
            {
                if (TryEmitRegisterConstructedArgument(
                    hibernate,
                    new Dictionary<string, int>(),
                    frame: (variables, frameSize, owner.lastEmittedLine, new HashSet<Expr>()),
                    allowControlTransfer: true
                ))
                {
                    return;
                }

                if (hibernate.Arguments.All(IsPreparedOperand))
                {
                    EmitCaseExternalTail(hibernate, ErlangModuleNames.Module);

                    return;
                }
            }

            if (ReadEntryCaseExternalTail(body) is { } external)
            {
                EmitCaseExternalTail(external.Call, external.Module);

                return;
            }

            if (body is Expr.Call
                {
                    DynamicRemote: false, Module: null or ErlangModuleNames.Module, Arguments.Count: 1,
                    Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw
                } failure && owner.ResolvesErlangBif(failure))
            {
                EmitCaseExternalTail(failure, ErlangModuleNames.Module);

                return;
            }

            EmitReturnExpression(body, reuseCallSlots: true);
            owner.EmitFrameReturn(frameSize);
        }

        private static bool IsReceivePattern(Pattern pattern) => pattern switch
        {
            Pattern.Literal { } or Pattern.Variable { } => true,
            BitPattern
            {
                Segments: [..,
                {
                    Value: Pattern.Variable { Name: not VariableScopeNames.Wildcard },
                    Specification: { Type: BitSegmentTypes.Binary, Size: null }
                }]
            } bits =>
                bits.Segments.SkipLast(1).All(segment =>
                    FixedSize(segment.Specification) is not null && IsReceivePattern(segment.Value)),
            Pattern.Tuple tuple => tuple.Items.All(IsReceivePattern),
            Pattern.List list => list.Items.All(IsReceivePattern) && (list.Tail is null || IsReceivePattern(list.Tail)),
            AliasPattern alias => IsReceivePattern(alias.Left) && IsReceivePattern(alias.Right),
            MapPattern map => map.Fields.All(field =>
                AttributeLiteral.TryNormalizeConstant(field.Key, out _) && IsReceivePattern(field.Value)),
            _ => false
        };

        private Expr? TryForwardReceiveCall(Expr.Sequence sequence)
        {
            if (sequence.Items is not
                [Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call input }, var consumer, ..]
                || binding.Name == VariableScopeNames.Wildcard || variables.ContainsKey(binding.Name)
                || deferredPairMembers.ContainsKey(binding.Name)
                || ForwardReceiveCallOperand(consumer, binding.Name, input) is not { } rewritten)
            {
                return null;
            }

            Expr[] remaining = sequence.Items.Skip(2).ToArray();
            if (remaining.Length == 0)
            {
                return rewritten;
            }

            var continuation = new Expr.Sequence(remaining);

            return ReadUsedEntryParameters(new Clause([binding], null, continuation)) is { Count: 0 }
                ? sequence with { Items = [rewritten, .. remaining] }
                : null;
        }

        // Only follow a single evaluated operand through calls and constant constructors.
        private static Expr? ForwardReceiveCallOperand(Expr expression, string name, Expr.Call input) => expression switch
        {
            Expr.Variable variable when variable.Name == name => input,
            Expr.Call { Module: not null, DynamicRemote: false, Arguments: [var operand] } call
                when ForwardReceiveCallOperand(operand, name, input) is { } rewritten =>
                    call with { Arguments = [rewritten] },
            Expr.Tuple { Items: [.., var last] } tuple
                when tuple.Items.SkipLast(1).All(item => AttributeLiteral.TryNormalizeConstant(item, out _))
                    && ForwardReceiveCallOperand(last, name, input) is { } rewritten =>
                    tuple with { Items = [.. tuple.Items.SkipLast(1), rewritten] },
            Expr.List { Items: [.., var last], Tail: null } list
                when list.Items.SkipLast(1).All(item => AttributeLiteral.TryNormalizeConstant(item, out _))
                    && ForwardReceiveCallOperand(last, name, input) is { } rewritten =>
                    list with { Items = [.. list.Items.SkipLast(1), rewritten] },
            _ => null
        };

        private int? ReadReceiveResultField(Clause clause)
        {
            if (clause.Guard is not null || clause.Body is not Expr.Variable result
                || variables.ContainsKey(result.Name) || deferredPairMembers.ContainsKey(result.Name)
                || clause.Patterns[0] is not Pattern.Tuple { Items: [.., Pattern.Variable field] } tuple
                || field.Name != result.Name
                || !IsFlatUnguardedReceiveTuple(clause)
                || tuple.Items.Take(tuple.Items.Count - 1).Any(item => item is Pattern.Variable previous && previous.Name == field.Name))
            {
                return null;
            }

            // The final extraction cannot fail after the tuple shape and earlier fields matched.
            return tuple.Items.Count - 1;
        }

        private static bool IsFlatUnguardedReceiveTuple(Clause clause) =>
            clause.Guard is null && clause.Patterns[0] is Pattern.Tuple tuple
            && tuple.Items.All(item => item is Pattern.Variable { } or Pattern.Literal { } or Pattern.Any { });

        private int ReceiveGuardLiveRegisters => owner.receiveScratchRegisters is { } scratch
            ? scratch.Count + (scratch.GetValueOrDefault(ReceiveMessageSlot, 1) == 0 ? 0 : 1)
            : 0;

        private bool IsReceiveGuardExpression(Expr expression) => expression switch
        {
            Expr.Variable or Expr.Literal => true,
            Expr.GuardAlternatives => true,
            Expr.Binary { Operator: ErlangOperators.AndAlso } => true,
            Expr.Binary { Operator: ErlangOperators.OrElse } disjunction =>
                IsReceiveBooleanTest(disjunction.Left) && IsReceiveGuardExpression(disjunction.Right),
            Expr.RecordTest { Value: Expr.Variable or Expr.Literal } => true,
            Expr.Binary binary when IsReceiveComparison(binary) =>
                IsReceiveGuardValue(binary.Left) && IsReceiveGuardValue(binary.Right),
            Expr.Call call when IsReceiveTypeTest(call) => true,
            _ => IsReceiveGuardValue(expression)
        };

        private bool IsReceiveBooleanTest(Expr expression) => expression switch
        {
            Expr.Literal { Value: Atom { Name: "true" or "false" } } => true,
            Expr.Unary { Operator: ErlangOperators.Not } negation => IsReceiveBooleanTest(negation.Operand),
            Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } binary =>
                IsReceiveBooleanTest(binary.Left) && IsReceiveBooleanTest(binary.Right),
            Expr.Binary binary => IsReceiveComparison(binary)
                && binary.Left is Expr.Variable or Expr.Literal
                && binary.Right is Expr.Variable or Expr.Literal,
            Expr.RecordTest record => IsReceiveGuardExpression(record),
            Expr.Call call => IsReceiveTypeTest(call),
            _ => false
        };

        private static bool IsReceiveComparison(Expr.Binary binary) =>
            binary.Operator is ErlangOperators.ExactEqual
                or ErlangOperators.ExactNotEqual or ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual
                or ErlangOperators.Less or ErlangOperators.Greater or ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual;

        private bool IsReceiveGuardValue(Expr expression) => expression switch
        {
            Expr.Variable or Expr.Literal => true,
            Expr.RecordAccess access => IsReceiveGuardValue(access.Value),
            Expr.List list => AttributeLiteral.TryNormalizeConstant(list, out _),
            Expr.Tuple tuple => tuple.Items.All(IsReceiveGuardValue),
            Expr.Unary { Operator: ErlangOperators.Not } unary => IsReceiveGuardValue(unary.Operand),
            Expr.Binary { Operator: ErlangOperators.Plus } binary =>
                IsReceiveGuardValue(binary.Left) && IsReceiveGuardValue(binary.Right),
            Expr.Call { DynamicRemote: false } call when owner.ResolvesErlangBif(call) => call switch
            {
                { Function: AutoImportNames.Self, Arguments: [] } => true,
                {
                    Function: AutoImportNames.Node or AutoImportNames.ByteSize or AutoImportNames.TupleSize or AutoImportNames.Length,
                    Arguments: [var operand]
                } => IsReceiveGuardValue(operand),
                {
                    Function: AutoImportNames.IsTuple or AutoImportNames.IsList or AutoImportNames.IsPort,
                    Arguments: [var operand]
                } => IsReceiveGuardValue(operand),
                { Function: AutoImportNames.Element or AutoImportNames.IsMapKey, Arguments: [var index, var value] } =>
                    IsReceiveGuardValue(index) && IsReceiveGuardValue(value),
                _ => false
            },
            _ => false
        };

        private bool IsReceiveTypeTest(Expr.Call call) => !call.DynamicRemote && owner.ResolvesErlangBif(call)
            && (call is
            {
                Function: AutoImportNames.IsAtom or AutoImportNames.IsBinary or AutoImportNames.IsInteger
                    or AutoImportNames.IsList or AutoImportNames.IsTuple or AutoImportNames.IsPid
                    or AutoImportNames.IsReference or AutoImportNames.IsBoolean or AutoImportNames.IsMap
                    or AutoImportNames.IsFunction or AutoImportNames.IsPort,
                Arguments: [Expr.Variable or Expr.Literal]
            }
            || call is
            {
                Function: AutoImportNames.IsFunction,
                Arguments: [Expr.Variable or Expr.Literal, Expr.Literal { Value: Integer arity }]
            } && arity.Value >= 0 && arity.Value <= byte.MaxValue
            || owner.ReadRecordTest(call) is { Value: Expr.Variable or Expr.Literal });
    }
}
