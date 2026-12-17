using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedActionPaths(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.IsInlineFailure || recursiveClosure is { SelfName: not null } or { GuardFailure: not null } or { CaptureCount: > 0 })
            {
                return false;
            }

            return TryEmitConditionalSelfMessage(function)
                || recursiveClosure is null && (TryEmitGroupedPairValidation(function)
                    || TryEmitTimedLiteralMessage(function)
                    || TryEmitPairOrAtomReceive(function)
                    || TryEmitOrderedMembershipUpdates(function)
                    || TryEmitBracketedListEffect(function)
                    || TryEmitCaughtArityEffects(function)
                    || TryEmitSuccessfulSignalWait(function, failure));
        }

        private bool TryEmitGroupedPairValidation(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var input] } read,
                        Clauses: [
                        {
                            Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable field] }],
                            Guard: { } guard, Body: Expr.Variable same
                        }, ..,
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: var absent },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom repeated }, Pattern.Variable bad] }],
                            Body: Expr.Call reject
                        }]
                    } decision
                }]
                || !tag.Equals(repeated) || field.Name != same.Name || IsWildcard(field) || IsWildcard(bad)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryFoldSourceConstant(input, out var argument)
                || ReadTaggedThrowConstruction(reject, bad.Name) is not { } error)
            {
                return false;
            }

            Atom? sentinel = null;
            Integer? minimum = null;
            Expr test = guard;
            if (decision.Clauses.Count == 4)
            {
                if (guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var type,
                        Right: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable source, Right: Expr.Literal { Value: Integer bound } }
                    }
                    || source.Name != field.Name || type is not Expr.Call { Function: AutoImportNames.IsInteger }
                    || decision.Clauses[1] is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal outer, Pattern.Literal { Value: Atom option }] }],
                        Body: Expr.Literal value
                    } || !outer.Value.Equals(tag) || !option.Equals(value.Value))
                {
                    return false;
                }

                test = type;
                minimum = new Integer(bound.Value + 1);
                sentinel = option;
            }
            else if (decision.Clauses.Count != 3)
            {
                return false;
            }

            if (test is not Expr.Call check || !MatchesVariables(check.Arguments, field) || !owner.ResolvesErlangBif(check)
                || TypeGuardOpcode(check) == 0 || check.DynamicRemote)
            {
                return false;
            }

            Expr.Call? raise = null;
            if (!TryFoldSourceConstant(absent, out var result))
            {
                if (absent is not Expr.Call thrown || ReadStackFreeThrow(thrown, requireCallerHandler: true) is not { } prepared
                    || !TryFoldSourceConstant(prepared.Arguments[1], out result))
                {
                    return false;
                }

                raise = prepared;
            }

            int atom = Label();
            int unmatched = Label();
            int invalid = Label();
            int maybe = sentinel is null ? invalid : Label();
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(argument, 0);
            var at = EmitBranchCall(read, location);
            EmitCheckedPairSelector(tag, atom, unmatched);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(TypeGuardOpcode(check), LabelTag, maybe);
            owner.Operand(XRegisterTag, 0);
            if (minimum is not null)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, invalid);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.LiteralOperand(minimum);
            }

            owner.EmitFrameReturn(0);
            if (sentinel is not null)
            {
                Mark(maybe);
                EmitConfigurationAtomTest(sentinel, invalid);
                owner.EmitFrameReturn(0);
            }

            Mark(invalid);
            EmitCallArgumentConstructions(error.Arguments, -1);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitBranchTail(error.Call, 0, at);
            Mark(atom);
            EmitConfigurationAtomTest(missing, unmatched);
            if (raise is null)
            {
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(0);
            }
            else
            {
                owner.EmitConstant(result, 1);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitBranchTail(raise, 0, at);
            }

            Mark(unmatched);
            EmitConfigurationCaseFailure(decision, at);

            return true;
        }

        private bool TryEmitTimedLiteralMessage(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable duration, Pattern.Variable destination],
                    Body: Expr.Receive
                    {
                        Clauses.Count: 0, Timeout: Expr.Variable timeout,
                        After: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable pid, Right: var literal } send
                    }
                }] || !DistinctBindings(duration, destination) || duration.Name != timeout.Name || destination.Name != pid.Name
                || !TryFoldSourceConstant(literal, out var message))
            {
                return false;
            }

            int wait = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(message, 1);
            ReloadOutgoingY(0, 0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitConditionalSelfMessage(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call test,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom expected }],
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self,
                                Right: Expr.Tuple { Items: [var tag, Expr.Variable payload] }
                            } send
                        },
                        { Guard: null, Patterns: [Pattern.Variable fallback], Body: var other }]
                    }
                }]
                || !IsWildcard(fallback) || IsWildcard(input) || !MatchesVariables(test.Arguments, input) || !TryResolveOrdinaryCallTarget(test, out _)
                || self.DynamicRemote || !owner.ResolvesErlangBif(self) || payload.Name != input.Name
                || !TryFoldSourceConstant(tag, out var key) || !TryFoldSourceConstant(other, out var result))
            {
                return false;
            }

            int done = Label();
            EmitBranchFrame(1, 0);
            var at = EmitBranchCall(test, location);
            EmitConfigurationAtomTest(expected, done);
            EmitOwnedRecordHeap(3, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(key);
            owner.Operand(YRegisterTag, 0);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitPairOrAtomReceive(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || function.Clauses is not [
                { Guard: null, Patterns: [var first, var second], Body: var empty },
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b], Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item] }],
                            Body: Expr.Call { Module: null } update
                        },
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable source, Right: var constant },
                            Patterns: [Pattern.Literal { Value: Atom key }], Body: var done
                        },
                        { Guard: null, Patterns: [Pattern.Literal repeated], Body: Expr.Tuple result }]
                    }
                }]
                || ListEntryTest(first) != IsNil || ListEntryTest(second) != IsNil || !TryFoldSourceConstant(empty, out var initial)
                || !DistinctBindings(a, b, item) || !MatchesVariables(
                    update.Arguments,
                    item,
                    a,
                    b
                )
                || !TryResolveOrdinaryCallTarget(update, out var module) || module is not null
                || source.Name != a.Name || !TryFoldSourceConstant(constant, out var nil) || nil is not Nil
                || !TryFoldSourceConstant(done, out var accepted) || !key.Equals(repeated.Value)
                || ReadCallArgumentConstructions(
                    [result],
                    -1,
                    new Dictionary<string, int> { [a.Name] = 1, [b.Name] = 0 },
                    inputs: new Dictionary<string, int>()
                ) is not { Live: 0, Constructions.Count: > 0, Loads.Count: 0, Constants.Count: 0, Moves.Count: 0 } plan)
            {
                return false;
            }

            int receive = Label();
            int scan = Label();
            int atom = Label();
            int reject = Label();
            int skip = Label();
            int wait = Label();
            owner.EmitNilTest(XRegisterTag, 0, receive);
            owner.EmitNilTest(XRegisterTag, 1, receive);
            owner.EmitLiteralReturn(initial);
            Mark(receive);
            EmitBranchFrame(2, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitCheckedPairSelector(tag, atom, skip);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitTailLocal(owner.LocalCallTarget(update.Function, 3, entries[(update.Function, 3)]), 3, 2);
            Mark(atom);
            EmitConfigurationAtomTest(key, skip);
            owner.EmitNilTest(YRegisterTag, 1, reject);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(accepted, 0);
            owner.EmitFrameReturn(2);
            Mark(reject);
            EmitOwnedRecordHeap(plan.Constructions.Sum(op => op.HeapWords), 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            owner.EmitFrameReturn(2);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }

        private bool TryEmitOrderedMembershipUpdates(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable a, Pattern.Variable b], Body: Expr.Case first
                }]
                || !DistinctBindings(key, a, b) || !ReadBooleanBranches(first, out var left, out var next)
                || next is not Expr.Case second || !ReadBooleanBranches(second, out var right, out var missing)
                || left is not Expr.Call { Arguments: [Expr.Call replaceA, Expr.Variable keepB] } onA || keepB.Name != b.Name
                || right is not Expr.Call { Arguments: [Expr.Variable keepA, Expr.Call replaceB] } onB || keepA.Name != a.Name
                || missing is not Expr.Call fallback || !MatchesVariables(fallback.Arguments, a, b)
                || !TryResolveOrdinaryCallTarget(fallback, out _) || !TryResolveOrdinaryCallTarget(onA, out _)
                || !TryResolveOrdinaryCallTarget(onB, out _) || !TryResolveOrdinaryCallTarget(replaceA, out _)
                || !TryResolveOrdinaryCallTarget(replaceB, out _) || !MatchesVariables(replaceA.Arguments, key, a)
                || !MatchesVariables(replaceB.Arguments, key, b)
                || first.Value is not Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false } testA
                || second.Value is not Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false } testB
                || !MatchesVariables(testA.Arguments, key, a) || !MatchesVariables(testB.Arguments, key, b))
            {
                return false;
            }

            EmitBranchFrame(3, 0);
            var at = location;
            for (int index = 0; index < 2; index++)
            {
                int other = Label();
                int current = 1 - index;
                if (index != 0)
                {
                    ReloadOutgoingY(current, 1);
                    ReloadOutgoingY(2, 0);
                }

                at = EmitBranchCall(index == 0 ? testA : testB, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, other);
                ReloadOutgoingY(current, 1);
                ReloadOutgoingY(2, 0);
                var retained = new Dictionary<string, int> { [index == 0 ? b.Name : a.Name] = index };
                int frame = CompactCallSlots(retained, 3);
                var after = EmitBranchCall(index == 0 ? replaceA : replaceB, at);
                if (index != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                ReloadOutgoingY(0, current);
                var tail = index == 0 ? onA : onB;
                if (tail.Module is null && entries.TryGetValue((tail.Function, 2), out int entry))
                {
                    EmitTailLocal(owner.LocalCallTarget(tail.Function, 2, entry), 2, frame);
                }
                else
                {
                    EmitBranchTail(tail, frame, after);
                }

                Mark(other);
            }

            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            if (fallback.Module is null && entries.TryGetValue((fallback.Function, 2), out int last))
            {
                EmitTailLocal(owner.LocalCallTarget(fallback.Function, 2, last), 2, 3);
            }
            else
            {
                EmitBranchTail(fallback, 3, at);
            }

            return true;
        }

        private bool TryEmitBracketedListEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Literal { Value: Atom first }, Value: Expr.Call { Arguments: [var x] } start } open,
                        Expr.Call
                        {
                            Arguments: [Expr.Fun { SelfName: null } callback, Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Variable left, Right: Expr.Variable right
                            } append]
                        } visit,
                        Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call read },
                        Expr.Match { Pattern: Pattern.Literal { Value: Atom second }, Value: Expr.Call { Arguments: [var y] } end } close,
                        Expr.Variable result]
                    }
                }]
                || !DistinctBindings(a, b, saved) || saved.Name != result.Name || left.Name != a.Name || right.Name != b.Name
                || !MatchesVariables(read.Arguments, a, b) || !TryFoldSourceConstant(x, out var arg) || !TryFoldSourceConstant(y, out var final)
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(visit, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(end, out _)
                || ClosureCaptures.Capture(callback, new Dictionary<string, Term> { [a.Name] = Nil.Value, [b.Name] = Nil.Value }).Count != 0)
            {
                return false;
            }

            int failed = Label();
            int invalid = Label();
            EmitBranchFrame(2, 1);
            owner.EmitConstant(arg, 0);
            var at = EmitBranchCall(start, location);
            EmitConfigurationAtomTest(first, failed);
            EmitGeneralClosure(
                callback,
                emitCapturedFailure: true,
                destination: 0,
                destinationTag: YRegisterTag
            );
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(visit, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(read, at);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(final, 0);
            at = EmitBranchCall(end, at);
            EmitConfigurationAtomTest(second, invalid);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(invalid);
            owner.EmitArithmeticLine(close.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(failed);
            owner.EmitArithmeticLine(open.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private static Expr.Call? ReadIdentityChoiceCall(Expr body, params Pattern.Variable[] bound)
        {
            return body is Expr.Case
            {
                Value: Expr.Call action, Clauses: [
                { Guard: null, Patterns: [Pattern.Literal literal], Body: Expr.Literal same },
                { Guard: null, Patterns: [Pattern.Variable parameter], Body: Expr.Variable returned }]
            }
                && literal.Value.Equals(same.Value) && !IsWildcard(parameter) && bound.All(name => name.Name != parameter.Name) && parameter.Name == returned.Name ? action : null;
        }

        private bool TryEmitCaughtArityEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { Arguments: [] } read },
                        Clauses: [
                        {
                            Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                            {
                                Items: [Expr.Call { Arguments: [var message, Expr.List { Items: [Expr.Variable item], Tail: null }] } report,
                                    Expr.Variable returned]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom special }, Pattern.Variable a, Pattern.Variable b] }],
                            Body: var plain
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable c, Pattern.Variable d] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Call { Arguments: [var first, var second, Expr.List { Items: [Expr.Variable value, Expr.Call self], Tail: null }] } start,
                                var continued]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom other }], Body: var end }]
                    } decision
                }]
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable detail] }
                || !DistinctBindings(pair, detail) || detail.Name != item.Name || returned.Name != pair.Name
                || !DistinctBindings(a, b) || !DistinctBindings(key, c, d) || key.Name != value.Name || !IsReceiverSelf(self)
                || !TryFoldSourceConstant(first, out var x) || !TryFoldSourceConstant(second, out var y)
                || !TryFoldSourceConstant(message, out var format) || !TryFoldSourceConstant(end, out var result)
                || ReadIdentityChoiceCall(plain, a, b) is not { Module: null, DynamicRemote: false } left
                || ReadIdentityChoiceCall(
                    continued,
                    key,
                    c,
                    d
                ) is not { Module: null, DynamicRemote: false } right
                || !MatchesVariables(left.Arguments, a, b) || !MatchesVariables(right.Arguments, c, d)
                || !entries.TryGetValue((left.Function, 2), out int one) || !entries.TryGetValue((right.Function, 2), out int two)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(report, out _)
                || !TryResolveOrdinaryCallTarget(start, out _))
            {
                return false;
            }

            int caught = Label();
            int triple = Label();
            int ordinary = Label();
            int alert = Label();
            int atom = Label();
            int bad = Label();
            EmitBranchFrame(0, 1, 1);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(read, location);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 1);
            SaveOutgoingX(0, 1);
            owner.EmitTupleArityDispatch(
                bad,
                [(2, alert), (3, triple)],
                1,
                YRegisterTag,
                atom
            );
            Mark(triple);
            owner.EmitTuplePart(
                1,
                0,
                0,
                YRegisterTag
            );
            for (int slot = 0; slot < 2; slot++)
            {
                owner.Op(GetTupleElement, YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, slot + 1);
                owner.Operand(YRegisterTag, slot);
            }

            EmitConfigurationAtomTest(special, ordinary);
            Tail(left, one);
            Mark(ordinary);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitReceiverSelf(1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
            owner.EmitConstant(y, 1);
            owner.EmitConstant(x, 0);
            EmitBranchCall(start, at);
            Tail(right, two);
            Mark(alert);
            owner.EmitTuplePart(
                1,
                0,
                0,
                YRegisterTag
            );
            EmitConfigurationAtomTest(tag, bad);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.EmitTuplePart(
                1,
                1,
                0,
                YRegisterTag
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(format, 0);
            EmitBranchCall(report, at);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);
            Mark(atom);
            owner.Op(ExactEqualTest, LabelTag, bad);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(other);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(2);
            Mark(bad);
            owner.EmitLine(CaseSourceLocation(decision) ?? at);
            owner.Op(CaseEnd, YRegisterTag, 1);

            return true;

            void Tail(Expr.Call call, int entry)
            {
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(call.Function, 2, entry), 2, 2);
            }
        }

        // Explore every normal return edge of a closed call graph, including
        // mutually recursive receive loops. A cycle contributes no exit itself.
        private bool HasOnlyExpectedPairOrAtom(Expr.Call root, Atom tag, Atom atom)
        {
            bool foundPair = false;
            bool foundAtom = false;
            var visited = new HashSet<(string, int)>();
            var pending = new Stack<Expr>();
            pending.Push(root);
            while (pending.TryPop(out var body))
            {
                switch (body)
                {
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var key = (call.Function, call.Arguments.Count);
                        if (!localFunctions.TryGetValue(key, out var callee) || owner.IsDeclaredNative(key))
                        {
                            return false;
                        }

                        if (visited.Add(key))
                        {
                            foreach (var clause in callee.Clauses)
                            {
                                pending.Push(clause.Body);
                            }
                        }

                        break;
                    case Expr.Sequence { Items: [.., Expr.Variable variable] } saved:
                        if (saved.Items.OfType<Expr.Match>().LastOrDefault(match =>
                            match.Pattern is Pattern.Variable name && name.Name == variable.Name) is not { } assignment)
                        {
                            return false;
                        }

                        pending.Push(assignment.Value);
                        break;
                    case Expr.Sequence sequence:
                        pending.Push(sequence.Items[^1]);
                        break;
                    case Expr.Case decision when ReadIdentityChoiceCall(decision) is { } identity:
                        pending.Push(identity);
                        break;
                    case Expr.Case decision:
                        foreach (var branch in decision.Clauses)
                        {
                            if (branch.Patterns is [AliasPattern alias] && TryReadPatternAlias(alias, out var name, out var shape)
                                && shape is Pattern.Tuple { Items: [Pattern.Literal first, _] } && first.Value.Equals(tag)
                                && (branch.Body is Expr.Sequence seq ? seq.Items[^1] : branch.Body) is Expr.Variable result
                                && name.Name == result.Name && !IsWildcard(name))
                            {
                                foundPair = true;
                            }
                            else
                            {
                                pending.Push(branch.Body);
                            }
                        }

                        break;
                    case Expr.Receive { Timeout: null, After: null } receive:
                        foreach (var branch in receive.Clauses)
                        {
                            pending.Push(branch.Body);
                        }

                        break;
                    case Expr.Literal value when value.Value.Equals(atom):
                        foundAtom = true;
                        break;
                    case Expr.Tuple { Items: [Expr.Literal marker, _] } when marker.Value.Equals(tag):
                        foundPair = true;
                        break;
                    default:
                        return false;
                }
            }

            return foundPair && foundAtom;
        }

        private bool TryEmitSuccessfulSignalWait(FunctionDefinition function, int failure)
        {
            if (!owner.ReceiveOptimizationEnabled || function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty], Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [var x, var y] } effect,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [] } read,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom ok }], Body: Expr.Sequence
                                {
                                    Items: [Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [var key] } lookup,
                                        Clauses: [
                                        {
                                            Guard: Expr.Call { Function: AutoImportNames.IsPid, DynamicRemote: false } test,
                                            Patterns: [Pattern.Variable pid], Body: Expr.Sequence
                                            {
                                                Items: [
                                                Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                                    Right: Expr.Tuple { Items: [var signal, Expr.Call self] }
                                                } send,
                                                Expr.Receive
                                                {
                                                    Timeout: null, After: null, Clauses: [
                                                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom reply }], Body: var accepted }]
                                                }]
                                            }
                                        },
                                        { Guard: null, Patterns: [Pattern.Variable fallback], Body: var ignored }]
                                    }, var terminal]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom failed }, Pattern.Variable error] }],
                                Body: Expr.Tuple { Items: [var reason, Expr.Variable same] }
                            }]
                        }]
                    }
                }]
                || ListEntryTest(empty) != IsNil || !IsWildcard(fallback) || IsWildcard(pid) || IsWildcard(error)
                || pid.Name != target.Name || error.Name != same.Name || !MatchesVariables(test.Arguments, pid) || !owner.ResolvesErlangBif(test)
                || !IsReceiverSelf(self) || !TryFoldSourceConstant(x, out var a) || !TryFoldSourceConstant(y, out var b)
                || !TryFoldSourceConstant(key, out var input) || !TryFoldSourceConstant(reason, out var tag)
                || !TryFoldSourceConstant(signal, out var message) || !TryFoldSourceConstant(terminal, out var done)
                || !TryFoldSourceConstant(ignored, out _) || !TryFoldSourceConstant(accepted, out _)
                || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _) && (effect.DynamicRemote || effect.Function != AutoImportNames.ProcessFlag || !owner.ResolvesErlangBif(effect))
                || !HasOnlyExpectedPairOrAtom(read, failed, ok))
            {
                return false;
            }

            int proceed = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();
            int finish = Label();
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(b, 1);
            owner.EmitConstant(a, 0);
            var at = EmitBranchCall(effect, location);
            at = EmitBranchCall(read, at);
            owner.Op(IsTuple, LabelTag, proceed);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(proceed);
            owner.EmitConstant(input, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(IsPid, LabelTag, finish);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3, 1);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(message);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitConfigurationAtomTest(reply, skip);
            owner.instructions.WriteByte(RemoveMessage);
            JumpTo(finish);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            Mark(finish);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private sealed record RowFormat(
            Expr.Call Apply,
            Expr.Call Format,
            Term Template,
            Expr.Call Recur
        );

        private sealed record RowDetail(
            Expr.Call Query,
            Term Key,
            Term Default,
            Expr.Call Fetch,
            Expr.Call Position
        );

        private bool ReadFormattedRow(
            FunctionDefinition function,
            Clause clause,
            Atom tag,
            bool detailed,
            out RowFormat row,
            out RowDetail? detail
        )
        {
            row = null!;
            detail = null;
            bool collect = function.Arity == 4;
            if (clause is not { Guard: null, Body: Expr.Sequence sequence }
                || clause.Patterns is not [Pattern.Variable file, .., Pattern.List
                {
                    Items: [
                    Pattern.Tuple { Items: [var key, Pattern.Variable receiver, Pattern.Variable error] }], Tail: Pattern.Variable tail
                },
                    Pattern.Variable options]
                || collect && clause.Patterns[1] is not Pattern.Variable { })
            {
                return false;
            }

            Pattern.Variable[] leading = [.. clause.Patterns.Take(function.Arity - 2).Cast<Pattern.Variable>()];
            List<Pattern.Variable> bindings = [.. leading, tail, options, receiver, error];
            var items = sequence.Items;
            int offset = detailed ? 3 : 0;
            if (items.Count != offset + (collect && detailed ? 3 : 2))
            {
                return false;
            }

            Expr format = items[offset];
            Expr last = items[^1];
            if (collect)
            {
                if (format is not Expr.Match { Pattern: Pattern.Variable saved, Value: var value }
                    || last is not Expr.List { Items: [var head], Tail: Expr.Call recursive })
                {
                    return false;
                }

                bindings.Add(saved);
                last = recursive;
                if (detailed)
                {
                    if (head is not Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Variable source, Expr.Variable pos] }, Expr.Variable msg] }
                        || items[^2] is not Expr.Match { Pattern: Pattern.Variable locationName, Value: Expr.Variable alias }
                        || items[0] is not Expr.Match { Pattern: Pattern.Variable start }
                        || source.Name != file.Name || locationName.Name != pos.Name || alias.Name != start.Name || msg.Name != saved.Name)
                    {
                        return false;
                    }

                    bindings.Add(locationName);
                    format = value;
                }
                else
                {
                    if (head is not Expr.Variable result || result.Name != saved.Name
                        || value is not Expr.Tuple { Items: [Expr.Literal literal, var expression] } || !literal.Value.Equals(tag))
                    {
                        return false;
                    }

                    format = expression;
                }
            }

            if (last is not Expr.Call { Module: null, DynamicRemote: false } recur || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, [.. leading, tail, options])
                || format is not Expr.Call { Arguments: [Expr.Literal template, Expr.List { Tail: null } args] } write
                || !TryResolveOrdinaryCallTarget(write, out _) || args.Items.Count != leading.Length + 1 + (detailed ? 2 : 0)
                || args.Items[0] is not Expr.Variable input || input.Name != file.Name
                || collect && (args.Items[detailed ? 2 : 1] is not Expr.Variable prefix || prefix.Name != leading[1].Name)
                || args.Items[detailed ? ^2 : ^1] is not Expr.Call apply || !ReadUnaryApply(apply, receiver.Name, error.Name))
            {
                return false;
            }

            if (detailed)
            {
                if (key is not Pattern.Variable loc
                    || items[0] is not Expr.Match { Pattern: Pattern.Variable first, Value: Expr.Variable origin }
                    || items[1] is not Expr.Match { Pattern: Pattern.Variable end, Value: Expr.Variable begin }
                    || items[2] is not Expr.Match
                    {
                        Pattern: Pattern.Variable text,
                        Value: Expr.Case { Value: Expr.Call { Arguments: [Expr.Literal flag, Expr.Variable opt] } query } decision
                    }
                    || !ReadBooleanBranches(decision, out var yes, out var no) || yes is not Expr.Literal empty
                    || no is not Expr.Call fetch || !MatchesVariables(
                        fetch.Arguments,
                        file,
                        first,
                        end
                    )
                    || args.Items[1] is not Expr.Call position || !MatchesVariables(position.Arguments, first)
                    || args.Items[^1] is not Expr.Variable src || src.Name != text.Name
                    || origin.Name != loc.Name || begin.Name != first.Name || opt.Name != options.Name
                    || !TryResolveOrdinaryCallTarget(query, out _) || !TryResolveOrdinaryCallTarget(fetch, out _)
                    || !TryResolveOrdinaryCallTarget(position, out _))
                {
                    return false;
                }

                bindings.AddRange([loc, first, end, text]);
                detail = new(
                    query,
                    flag.Value,
                    empty.Value,
                    fetch,
                    position
                );
            }

            row = new(
                apply,
                write,
                template.Value,
                recur
            );

            return DistinctBindings(bindings.ToArray());
        }

        private bool TryEmitFormattedRows(FunctionDefinition function, int failure)
        {
            int arity = function.Arity;
            if (arity is not (3 or 4) || function.Clauses is not [
                { Patterns: [.., Pattern.List { Items: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] }] }, _] } first,
                    var second, { Guard: null, Patterns: [.., var nil, _] } done]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(done.Body, out var result)
                || !HasUnconditionalParameters(done with { Patterns = done.Patterns.Where((_, i) => i != arity - 2).ToArray() })
                || !ReadFormattedRow(
                    function,
                    first,
                    tag,
                    false,
                    out var plain,
                    out _
                )
                || !ReadFormattedRow(
                    function,
                    second,
                    tag,
                    true,
                    out var full,
                    out var detail
                ) || detail is null)
            {
                return false;
            }

            bool collect = arity == 4;
            int list = arity - 2;
            int expanded = Label();
            int accepted = Label();
            int rejected = Label();
            int join = Label();
            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(list, empty);
            owner.Op(GetList, XRegisterTag, list);
            owner.Operand(XRegisterTag, arity);
            owner.Operand(XRegisterTag, arity + 1);
            EmitTupleShapeTest(
                XRegisterTag,
                arity,
                3,
                failure
            );
            owner.EmitTuplePart(arity, 0, list);
            owner.EmitTuplePart(arity, 1, arity + 2);
            owner.EmitTuplePart(arity, 2, arity);
            owner.EmitAtomTest(list, tag.Name, expanded);
            int local = collect ? 1 : 0;
            BeginRow(local);
            owner.MoveRegister(
                XRegisterTag,
                arity + 2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(((Expr.Literal)plain.Apply.Arguments[1]).Value, 2);
            owner.MoveRegister(
                XRegisterTag,
                arity,
                XRegisterTag,
                0
            );
            Format(plain, false, location);
            if (collect)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(YRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }

            Resume(plain, local);
            Mark(expanded);
            BeginRow(4);
            owner.MoveRegister(
                XRegisterTag,
                arity - 1,
                XRegisterTag,
                1
            );
            owner.EmitConstant(detail.Key, 0);
            var queryAt = EmitBranchCall(detail.Query, location);
            EmitBooleanSelector(accepted, rejected, invalid);
            owner.EmitConstant(detail.Default, 0, YRegisterTag);
            JumpTo(join);
            Mark(rejected);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(arity + 3, 0);
            EmitBranchCall(detail.Fetch, queryAt);
            SaveOutgoingX(0, 0);
            Mark(join);
            ReloadOutgoingY(1, 0);
            if (!collect)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                TrimConsumedInput(arity + 3);
            }

            var posAt = EmitBranchCall(detail.Position, queryAt);
            owner.Op(Swap, YRegisterTag, 2 + local);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(((Expr.Literal)full.Apply.Arguments[1]).Value, 2);
            ReloadOutgoingY(1 + local, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1 + local
            );
            TrimConsumedInput(arity + 2 + local);
            Format(full, true, posAt);
            if (collect)
            {
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(4, 4);
                SaveOutgoingX(0, 3);
                ReloadOutgoingY(2, 3);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    0
                );
                EmitBranchCall(full.Recur, CallLocation(full.Format, posAt));
                EmitOwnedRecordHeap(8, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(YRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(3);
            }
            else
            {
                Resume(full, 0);
            }

            Mark(empty);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, list);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitCaseEnd(queryAt);

            return true;

            void BeginRow(int slots)
            {
                EmitFrameAllocation(arity + 3, arity + slots);
                if (slots > 0)
                {
                    EmitFrameInitialization(0, 1);
                }

                if (slots == 4)
                {
                    SaveOutgoingX(list, 1);
                    SaveOutgoingX(arity + 2, 2);
                    SaveOutgoingX(arity, 3);
                }

                SaveOutgoingX(arity + 1, slots);
                SaveOutgoingX(arity - 1, slots + 1);
                for (int i = list - 1; i >= 0; i--)
                {
                    SaveOutgoingX(i, slots + arity - 1 - i);
                }
            }

            void Format(RowFormat plan, bool extended, BeamSourceLocation at)
            {
                owner.EmitCallLine(plan.Apply, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                int retained = extended ? 2 : 0;
                EmitOwnedRecordHeap((arity - 1 + retained) * 2, 1);
                if (extended)
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, local), null, 1);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), extended ? 1 : null, 0);
                if (collect)
                {
                    ConsSlot(list + local + retained, 0);
                }

                if (extended)
                {
                    ConsSlot(1 + local, 0);
                }

                ConsSlot(arity - 1 + local + retained, 1);
                if (extended)
                {
                    if (collect)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            2
                        );
                    }

                    EmitRangeTrim(2, arity + local);
                }

                owner.EmitConstant(plan.Template, 0);
                EmitBranchCall(plan.Format, CallLocation(plan.Apply, at));
            }

            void ConsSlot(int slot, int dest) => EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, dest);

            void Resume(RowFormat plan, int offset)
            {
                ReloadOutgoingY(offset, list);
                ReloadOutgoingY(offset + 1, arity - 1);
                for (int i = list - 1; i >= 0; i--)
                {
                    ReloadOutgoingY(arity - 1 + offset - i, i);
                }

                if (collect)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        arity
                    );
                    EmitRangeTrim(arity, 1);
                    EmitBranchCall(plan.Recur, CallLocation(plan.Format, location));
                    EmitOwnedRecordHeap(2, 1);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    EmitTailLocal(owner.LocalCallTarget(plan.Recur.Function, arity, entries[(plan.Recur.Function, arity)]), arity, arity);
                }
            }
        }

        private void EmitBranchFrame(int arguments, int locals, int handlers = 0)
        {
            EmitFrameAllocation(arguments, arguments + locals + handlers);
            EmitFrameInitialization(0, locals);
            for (int i = 0; i < arguments; i++)
            {
                SaveOutgoingX(arguments - 1 - i, locals + i);
            }
        }

        private void EmitCheckedPairSelector(Atom tag, int alternative, int failure)
        {
            owner.Op(IsTuple, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
        }

        private void EmitBooleanSelector(int positive, int negative, int failure)
        {
            owner.EmitAtomSelection(
                0,
                failure,
                ErlangBooleanAtoms.False,
                negative,
                ErlangBooleanAtoms.True,
                positive
            );
            Mark(positive);
        }

        private void EmitBranchCons(Action head, int? tail, int destination)
        {
            owner.instructions.WriteByte(PutList);
            head();
            if (tail is int input)
            {
                owner.Operand(XRegisterTag, input);
            }
            else
            {
                owner.LiteralOperand(Nil.Value);
            }

            owner.Operand(XRegisterTag, destination);
        }

        private bool IsExpandedApply(Expr.Call call) =>
            IsApplyBif(call) || call is { DynamicRemote: true, Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply, Arguments.Count: 3 };

        private bool ReadUnaryApply(Expr expression, string receiver, string argument)
        {
            return expression is Expr.Call
            {
                Arguments: [Expr.Variable module, Expr.Literal { Value: Atom },
                Expr.List { Items: [Expr.Variable value], Tail: null }]
            } call
                && module.Name == receiver && value.Name == argument && IsExpandedApply(call);
        }

        private void EmitUnaryApply(
            Expr.Call call,
            BeamSourceLocation previous,
            int receiver,
            int argument,
            int slots
        )
        {
            ReloadOutgoingY(receiver, 1);
            owner.EmitConstant(((Expr.Literal)call.Arguments[1]).Value, 2);
            ReloadOutgoingY(argument, 0);
            owner.EmitCallLine(call, previous);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, slots);
        }

        private bool ReadListEffect(
            Expr body,
            IReadOnlyList<Pattern.Variable> bound,
            out Expr.Call effect,
            out Term prefix,
            out Expr.Call tail,
            out IReadOnlyList<Expr> items
        )
        {
            tail = effect = null!;
            items = null!;
            prefix = null!;
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable name, Value: var constant },
                Expr.Call { Arguments: [Expr.Variable input, Expr.List { Tail: null } list] } call,
                Expr.Call apply]
                } || !DistinctBindings([.. bound, name]) || name.Name != input.Name
                || !TryFoldSourceConstant(constant, out prefix) || !TryResolveOrdinaryCallTarget(call, out _)
                || !ReadUnaryApply(apply, bound[0].Name, bound[1].Name))
            {
                return false;
            }

            effect = call;
            items = list.Items;
            tail = apply;

            return true;
        }

        private bool TryEmitValidatedProjection(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable receiver, Pattern.Variable key],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal prefix, Expr.Variable field] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable module, Expr.Literal { Value: Atom method },
                                Expr.List { Items: [Expr.Variable first, Expr.Variable second], Tail: null }]
                                } apply
                            } validation
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: Expr.Call other }
                    ]
                    } outer
                }
                || !DistinctBindings(receiver, key, value) || field.Name != key.Name || receiver.Name != module.Name
                || first.Name != key.Name || second.Name != value.Name || !IsExpandedApply(apply)
                || !TryResolveOrdinaryCallTarget(query, out _) || !ReadUnaryApply(other, receiver.Name, key.Name)
                || !ReadBooleanBranches(validation, out var yes, out var no) || yes is not Expr.Variable result || result.Name != value.Name
                || !ReadListEffect(
                    no,
                    [receiver, key, value],
                    out var effect,
                    out var format,
                    out var tail,
                    out var items
                )
                || items is not [Expr.Variable a, Expr.Variable b, Expr.Variable c]
                || a.Name != receiver.Name || b.Name != key.Name || c.Name != value.Name)
            {
                return false;
            }

            int absent = Label();
            int invalid = Label();
            int unexpected = Label();
            int accepted = Label();
            int rejected = Label();
            EmitBranchFrame(2, 1);
            owner.EmitConstant(prefix.Value, 0);
            var at = EmitBranchCall(query, location);
            EmitCheckedPairSelector(tag, absent, unexpected);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 2);
            owner.EmitConstant(method, 3);
            ReloadOutgoingY(1, 0);
            owner.EmitCallLine(apply, at);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            EmitBooleanSelector(accepted, rejected, invalid);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);
            Mark(rejected);
            EmitOwnedRecordHeap(items.Count * 2, 0);
            for (int i = 0; i < items.Count; i++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, i), i == 0 ? null : 0, i == items.Count - 1 ? 1 : 0);
            }

            TrimConsumedInput(2);
            owner.EmitConstant(format, 0);
            var previous = EmitBranchCall(effect, CallLocation(apply, at));
            EmitUnaryApply(
                tail,
                previous,
                1,
                0,
                2
            );
            Mark(absent);
            owner.EmitAtomTest(0, missing.Name, unexpected);
            EmitUnaryApply(
                other,
                at,
                2,
                1,
                3
            );
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(validation));
            EmitBooleanCaseFailure(unexpected, CaseSourceLocation(outer));

            return true;
        }

        private void EmitBranchTail(Expr.Call call, int slots, BeamSourceLocation previous)
        {
            int arity = call.Arguments.Count;
            owner.EmitCallLine(call, previous);
            if (call.Module is null && entries.TryGetValue((call.Function, arity), out int entry))
            {
                EmitTailLocal(owner.LocalCallTarget(call.Function, arity, entry), arity, slots);

                return;
            }

            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module ?? owner.ResolveExternalModule(call.Function, arity)!, call.Function, arity));
            owner.Operand(BeamWire.UnsignedTag, slots);
        }

        private Action? ReadRecoveryTail(Expr expression, Pattern.Variable[] bound)
        {
            if (!ReadListEffect(
                expression,
                bound,
                out var call,
                out var format,
                out var tail,
                out var items
            )
                || items is not [Expr.Variable receiver, Expr.Call { Function: AutoImportNames.Self or AutoImportNames.Node, Arguments: [] } bif]
                || receiver.Name != bound[0].Name || !owner.ResolvesErlangBif(bif) || bif.DynamicRemote)
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(items.Count * 2, 0);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, bif.Function, 0));
                owner.Operand(XRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitConstant(format, 0);
                var previous = EmitBranchCall(call, location);
                EmitUnaryApply(
                    tail,
                    previous,
                    0,
                    1,
                    2
                );
            };
        }

        private bool TryEmitRecoveredRequest(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable receiver, Pattern.Variable input, Pattern.Variable option],
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Call
                        {
                            Arguments: [
                    Expr.Call { Arguments: [Expr.Variable variable] } resolve, Expr.Variable second, Expr.Variable third]
                        } request,
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom kind },
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom reason }, Pattern.Variable detail] },
                        Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                                }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Literal first, Expr.Literal index, Expr.Call { Arguments: [] } all] } find,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var ignored] }],
                                        Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable target] } predicate } decision
                                    },
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: var missing }
                        ]
                                } outer
                            }]
                    }
                }
                || !DistinctBindings(
                    receiver,
                    input,
                    option,
                    detail
                ) || variable.Name != receiver.Name || second.Name != input.Name
                || third.Name != option.Name || target.Name != receiver.Name
                || ignored is not (Erlang.Pattern.Variable or Erlang.Pattern.Any)
                || !TryResolveOrdinaryCallTarget(resolve, out _) || !TryResolveOrdinaryCallTarget(request, out _)
                || !TryResolveOrdinaryCallTarget(all, out _) || !TryResolveOrdinaryCallTarget(find, out _)
                || !TryResolveOrdinaryCallTarget(predicate, out var module) || module is not null
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || !(IsExhaustiveLocalBooleanSelector(predicate) || owner.ReadResultAlternatives()?.ReturnsOnly(
                    (predicate.Function, 1), Term.A(ErlangBooleanAtoms.True), Term.A(ErlangBooleanAtoms.False)) == true)
                || yes is not Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom repeated }, Expr.Variable payload] }] } raise
                || payload.Name != detail.Name || !repeated.Equals(reason) || !TryResolveOrdinaryCallTarget(raise, out _, allowControlTransfer: true))
            {
                return false;
            }

            Pattern.Variable[] bound = [receiver, input, option, detail];
            if (ignored is Pattern.Variable { Name: not VariableScopeNames.Wildcard } info)
            {
                if (!DistinctBindings([.. bound, info]))
                {
                    return false;
                }

                bound = [.. bound, info];
            }

            if (ReadRecoveryTail(no, bound) is not { } negative
                || ReadRecoveryTail(missing, [receiver, input, option, detail]) is not { } fallback)
            {
                return false;
            }

            int handler = Label();
            int retry = Label();
            int other = Label();
            int propagate = Label();
            int invalid = Label();
            EmitBranchFrame(3, 0, 1);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            var previous = EmitBranchCall(resolve, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(request, previous);
            owner.Op(TryEnd, YRegisterTag, 3);
            owner.EmitFrameReturn(4);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            SaveOutgoingX(1, 3);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitRecordTest(
                propagate,
                XRegisterTag,
                1,
                reason,
                2
            );
            previous = EmitBranchCall(all, location);
            owner.EmitConstant(index.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(first.Value, 0);
            previous = EmitBranchCall(find, previous);
            EmitCheckedPairSelector(tag, other, invalid);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(predicate, previous);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, retry);
            ReloadOutgoingY(3, 0);
            EmitBranchTail(raise, 4, previous);
            Mark(retry);
            negative();
            Mark(other);
            owner.EmitAtomTest(0, absent.Name, invalid);
            fallback();
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(outer));

            return true;
        }

        private bool TryEmitCheckedPairContinuations(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            var body = SkipIgnoredLiterals(clause.Body);
            if (clause.Patterns is [Pattern.Variable input, Pattern.Variable data]
                && body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right] } call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom tag },
                            Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any]
                        }], Body: Expr.Literal result
                    },
                    { Guard: null, Patterns: [Pattern.Variable alternative], Body: Expr.Variable unchanged }
                    ]
                } && DistinctBindings(input, data, alternative) && input.Name == left.Name && data.Name == right.Name
                && alternative.Name == unchanged.Name && TryResolveOrdinaryCallTarget(call, out var module))
            {
                int other = Label();
                EmitFrameAllocation(2, 0);
                owner.EmitCallLine(call, location);
                Call(module, call.Function, 2);
                owner.EmitRecordTest(
                    other,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                owner.EmitConstant(result.Value, 0);
                owner.EmitFrameReturn();
                Mark(other);
                owner.EmitFrameReturn();

                return true;
            }

            if (clause.Patterns is not [Pattern.Variable state, var nil] || !IsEmptyListPattern(nil)
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom expected }, Pattern.Variable payload] } pair,
                        Value: Expr.Call { Arguments.Count: 0 } produce
                    },
                    Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call { Arguments.Count: 0 } prepare },
                    Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } effect, Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom success }], Body: Expr.Tuple response },
                        {
                            Guard: null, Patterns: [Pattern.Variable error], Body: Expr.Sequence
                            { Items: [Expr.Call { Arguments.Count: 0 } cleanup, Expr.Variable returned] }
                        }
                    ]
                    }
                ]
                } || !DistinctBindings(
                    state,
                    payload,
                    saved,
                    error
                )
                || first.Name != state.Name || second.Name != saved.Name || returned.Name != error.Name || !ReturnsMatchedTuple(pair, response)
                || !TryResolveOrdinaryCallTarget(produce, out var producer) || !TryResolveOrdinaryCallTarget(prepare, out var preparation)
                || !TryResolveOrdinaryCallTarget(effect, out var action) || !TryResolveOrdinaryCallTarget(cleanup, out var release))
            {
                return false;
            }

            int failed = Label();
            int badMatch = Label();
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitCallLine(produce, location);
            Call(producer, produce.Function, 0);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                badMatch,
                XRegisterTag,
                0,
                expected,
                2
            );
            owner.EmitCallLine(prepare, CallLocation(produce, location));
            Call(preparation, prepare.Function, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitFrameInitialization(1, 2);
            owner.EmitCallLine(effect, CallLocation(prepare, location));
            Call(action, effect.Function, 2);
            SaveOutgoingX(0, 1);
            owner.EmitAtomTest(0, success.Name, failed);
            owner.MoveToX0(YRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(failed);
            TrimConsumedInput(1);
            owner.EmitLine(CallLocation(cleanup, location));
            Call(release, cleanup.Function, 0);
            owner.MoveToX0(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitResultFailure(
                badMatch,
                CallLocation(produce, location),
                BadMatch,
                0
            );

            return true;
        }

        private static Pattern UnwrapResultPattern(Pattern pattern, out Pattern.Variable? variable)
        {
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var name, out var shape))
            {
                variable = name;

                return shape;
            }
            variable = null;

            return pattern;
        }

        private bool TryEmitCheckedResultPaths(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            if (TryEmitMaskedList(function))
            {
                return true;
            }

            if (clause.Patterns is not [Pattern.Variable first, Pattern.Variable second])
            {
                return false;
            }

            IReadOnlyList<Expr> items = clause.Body is Expr.Sequence body ? body.Items : [clause.Body];
            if (items[^1] is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var input, var options] } inspect,
                    Clauses: [
                    { Guard: null, Patterns: [var pattern], Body: Expr.Sequence success },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any],
                        Body: Expr.Call { Function: AutoImportNames.Exit or AutoImportNames.Throw or AutoImportNames.Error, Arguments: [Expr reason] } exit
                    }
                    ]
                }
                || UnwrapResultPattern(pattern, out var alias) is not Pattern.Tuple
                { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable field] } pair
                || !DistinctBindings(first, second, field)
                || alias is not null && !DistinctBindings(
                    first,
                    second,
                    field,
                    alias
                )
                || !TryResolveOrdinaryCallTarget(inspect, out var inspectModule)
                || !TryResolveOrdinaryCallTarget(exit, out var terminating, allowControlTransfer: true) || terminating != ErlangModuleNames.Module
                || !AttributeLiteral.TryNormalizeConstant(options, out var constant)
                || !AttributeLiteral.TryNormalizeConstant(reason, out var error))
            {
                return false;
            }

            var at = location;
            int failure;
            if (items.Count == 1 && input is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable left,
                    Right: Expr.List { Items: [Expr.Literal { Value: Integer or Atom } head], Tail: Expr.Call { Arguments: [Expr.Variable right] } convert }
                } append
                && left.Name == first.Name && right.Name == second.Name && TryResolveOrdinaryCallTarget(convert, out var module)
                && success.Items is [Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } effect, var result]
                && a.Name == first.Name && b.Name == second.Name && (result is Expr.Tuple reconstructed && ReturnsMatchedTuple(pair, reconstructed)
                    || result is Expr.Variable identity && identity.Name == alias?.Name)
                && TryResolveOrdinaryCallTarget(effect, out var target))
            {
                // The pair already exists on entry to the success arm. Its
                // lifetime starts at the call, before the tag test.
                failure = Label();
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                Invoke(convert, module);
                EmitOwnedRecordHeap(2, 1);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(head.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.MoveToX0(YRegisterTag, 2);
                Append(append);
                Inspect();
                SaveOutgoingX(0, 0);
                TestPair();
                ReloadOutgoingY(1, 1);
                owner.MoveToX0(YRegisterTag, 2);
                CompactCallSlots(new Dictionary<string, int> { [field.Name] = 0 }, 3);
                Invoke(effect, target);
                owner.MoveToX0(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Fail(3);

                return true;
            }

            // A chain of suffix appends feeds a checked call. Keep only
            // definitions used after the call. All appends also leave X0 valid.
            var names = new HashSet<string>([first.Name, second.Name, field.Name], StringComparer.Ordinal);
            var prefixes = new List<(string Name, Expr.Binary Expression, Term Suffix)>();
            string current = first.Name;
            foreach (var item in items.SkipLast(1))
            {
                if (item is not Expr.Match
                    {
                        Pattern: Pattern.Variable binding, Value: Expr.Binary
                        { Operator: ErlangOperators.Append, Left: Expr.Variable prefix, Right: var suffix } expression
                    }
                    || prefix.Name != current || !BindOnce(names, binding)
                    || !AttributeLiteral.TryNormalizeConstant(suffix, out var literal) || literal is not Cons)
                {
                    return false;
                }

                current = binding.Name;
                prefixes.Add((current, expression, literal));
            }

            if (alias is not null || prefixes.Count == 0 || input is not Expr.Variable selector || selector.Name != current
                || success.Items.Count < 3 || success.Items[^1] is not Expr.Literal { Value: Atom returned })
            {
                return false;
            }

            var actions = new List<(Expr.Call Call, string? Module, Atom Expected, string[] Arguments)>();
            var last = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in success.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Pattern.Literal { Value: Atom expected }, Value: Expr.Call action }
                    || !TryResolveOrdinaryCallTarget(action, out var targetModule))
                {
                    return false;
                }

                string[] args;
                if (actions.Count == 0)
                {
                    if (action.Arguments is not [Expr.Variable projected, Expr.List { Items: [Expr.Variable value], Tail: null }]
                        || projected.Name != field.Name || value.Name != second.Name)
                    {
                        return false;
                    }

                    args = [field.Name, second.Name];
                }
                else
                {
                    if (action.Arguments.Any(arg => arg is not Expr.Variable variable || !names.Contains(variable.Name)
                        || variable.Name == first.Name || variable.Name == second.Name))
                    {
                        return false;
                    }
                    args = action.Arguments.Cast<Expr.Variable>().Select(arg => arg.Name).ToArray();
                }

                foreach (var arg in args)
                {
                    last[arg] = actions.Count;
                }
                actions.Add((action, targetModule, expected, args));
            }

            if (actions[^1].Expected.Name != returned.Name || last[field.Name] == 0)
            {
                return false;
            }

            failure = Label();
            int[] failures = actions.Select(_ => Label()).Reverse().ToArray();
            int frame = 1 + prefixes.Count(prefix => last.ContainsKey(prefix.Name));
            int slot = frame - 1;
            EmitFrameAllocation(2, frame);
            EmitFrameInitialization(0, slot);
            SaveOutgoingX(1, slot);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [field.Name] = slot };
            foreach (var prefix in prefixes)
            {
                owner.EmitConstant(prefix.Suffix, 1);
                Append(prefix.Expression);
                if (last.ContainsKey(prefix.Name))
                {
                    saved.Add(prefix.Name, --slot);
                    SaveOutgoingX(0, slot);
                }
            }

            Inspect();
            TestPair();
            int size = frame;
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (i == 0)
                {
                    // Build the singleton before letting the tuple projection
                    // take over the dead argument slot (beam_ssa_pre_codegen).
                    EmitOwnedRecordHeap(2, 1);
                    EmitListCell(
                        YRegisterTag,
                        frame - 1,
                        AtomTag,
                        NilAtomIndex
                    );
                    SaveRequestField(0, 1, frame - 1);
                    owner.MoveToX0(YRegisterTag, frame - 1);
                }
                else
                {
                    for (int j = action.Arguments.Length - 1; j >= 0; j--)
                    {
                        ReloadOutgoingY(saved[action.Arguments[j]], j);
                    }

                    foreach (var arg in action.Arguments.Where(arg => last[arg] == i))
                    {
                        saved.Remove(arg);
                    }
                    size = CompactCallSlots(saved, size);
                }

                Invoke(action.Call, action.Module);
                owner.EmitAtomTest(0, action.Expected.Name, failures[i]);
            }

            owner.EmitFrameReturn(size);
            Fail(frame);
            for (int index = failures.Length - 1; index >= 0; index--)
            {
                EmitResultFailure(
                    failures[index],
                    CallLocation(actions[index].Call, location),
                    BadMatch,
                    0
                );
            }

            return true;

            void Append(Expr.Binary operation)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                Call(ErlangModuleNames.Module, operation.Operator, 2);
            }

            void Invoke(Expr.Call call, string? resolved)
            {
                owner.EmitCallLine(call, at);
                at = CallLocation(call, at);
                Call(resolved, call.Function, call.Arguments.Count);
            }

            void Inspect()
            {
                owner.EmitConstant(constant, 1);
                Invoke(inspect, inspectModule);
            }

            void TestPair() => owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                pair.Items.Count
            );

            void Fail(int originalSize)
            {
                Mark(failure);
                owner.EmitConstant(error, 0);
                owner.EmitLine(CallLocation(exit, location));
                EmitCheckedDecoderExit(exit, originalSize);
            }
        }

        private void EmitResultFailure(
            int label,
            BeamSourceLocation at,
            byte opcode,
            int register
        )
        {
            Mark(label);
            owner.EmitLine(at);
            owner.Op(opcode, XRegisterTag, register);
        }

        private void SaveOutgoingX(int x, int y) => owner.MoveRegister(
            XRegisterTag,
            x,
            YRegisterTag,
            y
        );

        private void ReloadOutgoingY(int y, int x) => owner.MoveRegister(
            YRegisterTag,
            y,
            XRegisterTag,
            x
        );

        private int CompactCallSlots(Dictionary<string, int> live, int size)
        {
            int removed = size - live.Count;
            if (removed == 0)
            {
                return size;
            }

            // The outgoing arguments have already been loaded. Move live
            // values below the cut into holes above it, then rebase the map.
            int hole = size;
            var occupied = live.Values.ToHashSet();
            foreach (var (key, source) in live.OrderBy(pair => pair.Value).ToArray())
            {
                int destination = source;
                if (source < removed)
                {
                    do
                    {
                        hole--;
                    } while (occupied.Contains(hole));
                    destination = hole;
                    owner.MoveRegister(
                        YRegisterTag,
                        source,
                        YRegisterTag,
                        destination
                    );
                }
                live[key] = destination - removed;
            }

            owner.Op(TrimFrame, BeamWire.UnsignedTag, removed);
            owner.Operand(BeamWire.UnsignedTag, live.Count);

            return live.Count;
        }

        private sealed record CallResultCheck(
            Expr.Match Match,
            Atom? Tag,
            int? Arity,
            int? Field,
            int Destination = 0,
            (int Field, string Name)[]? Bindings = null,
            (int Field, int Register, bool Saved)[]? Projections = null,
            bool ShapeKnown = false,
            int? SavedTupleSlot = null
        );

        private sealed record DeferredCallTuple(
            string Binding,
            int Consumer,
            (int Field, string Name)[] Fields,
            IReadOnlyDictionary<string, int>? FieldConsumers = null
        );

        private sealed record TupleFieldCase(
            int Field,
            Term Key,
            TupleFieldArm Match,
            TupleFieldArm Fallback
        );

        private sealed record TupleFieldArm(
            CaseTupleOperand[] Operands, (int Field, int Register)[] Projections, int Live
        );

        private static TupleFieldCase? ReadTupleFieldCase(
            Expr.Case decision, (int Field, string Name)[] fields, Dictionary<string, int> saved
        )
        {
            if (decision is not
                {
                    Value: Expr.Variable selector,
                    Clauses: [
                    { Guard: null, Patterns: [var pattern], Body: Expr.Tuple match },
                    { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Tuple alternate }
                    ]
                }
                || saved.ContainsKey(fallback.Name) || fields.Any(field => field.Name == fallback.Name))
            {
                return null;
            }

            Term? key = pattern switch
            {
                Pattern.Literal literal => literal.Value,
                Pattern.List { Items.Count: 0, Tail: null } => Nil.Value,
                _ => null
            };
            if (key is null || ReadTupleFieldArm(
                match,
                fields,
                saved,
                selector.Name,
                key
            ) is not { } matched
                || ReadTupleFieldArm(
                    alternate,
                    fields,
                    saved,
                    selector.Name,
                    alias: fallback.Name
                ) is not { } unmatched)
            {
                return null;
            }

            return new(
                fields.Single(field => field.Name == selector.Name).Field,
                key,
                matched,
                unmatched
            );
        }

        private static TupleFieldArm? ReadTupleFieldArm(
            Expr.Tuple tuple,
            (int Field, string Name)[] fields,
            Dictionary<string, int> saved,
            string? selector = null,
            Term? key = null,
            string? alias = null
        )
        {
            var projections = new Dictionary<int, int>();
            var operands = new CaseTupleOperand[tuple.Items.Count];
            bool usesSelector = false;
            for (int index = 0; index < operands.Length; index++)
            {
                Expr item = tuple.Items[index];
                if (item is Expr.Variable variable)
                {
                    if (variable.Name == selector || variable.Name == alias)
                    {
                        usesSelector |= key is null;
                        operands[index] = key is not null ? new(0, 0, key) : new(XRegisterTag, 1, null);
                        continue;
                    }

                    if (saved.TryGetValue(variable.Name, out int slot))
                    {
                        operands[index] = new(YRegisterTag, slot, null);
                        continue;
                    }

                    int fieldIndex = Array.FindIndex(fields, candidate => candidate.Name == variable.Name);
                    if (fieldIndex < 0 || projections.Count >= FirstReservedXRegister - 2)
                    {
                        return null;
                    }

                    int field = fields[fieldIndex].Field;
                    int register = projections.Count == 0 || selector is null ? projections.Count : projections.Count + 1;
                    projections.TryAdd(field, register);
                    operands[index] = new(XRegisterTag, projections[field], null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                {
                    operands[index] = new(0, 0, constant);
                }
                else
                {
                    return null;
                }
            }

            int live = usesSelector ? 2 : projections.Count == 0 ? 0 : 1;

            return new(
                operands,
                projections.OrderBy(projection => projection.Value == 0)
                .Select(projection => (projection.Key, projection.Value)).ToArray(),
                live
            );
        }

        private void EmitTupleFieldCase(TupleFieldCase plan, int frame)
        {
            owner.EmitTuplePart(0, plan.Field, 1);
            int fallback = Label();
            owner.Op(plan.Key is Nil ? IsNil : ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            if (plan.Key is not Nil)
            {
                owner.LiteralOperand(plan.Key);
            }

            EmitTupleFieldArm(plan.Match, frame);
            Mark(fallback);
            EmitTupleFieldArm(plan.Fallback, frame);
        }

        private void EmitTupleFieldArm(TupleFieldArm arm, int frame)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, arm.Operands.Length + 1);
            owner.Operand(BeamWire.UnsignedTag, arm.Live);
            foreach (var (field, register) in arm.Projections)
            {
                owner.EmitTuplePart(0, field, register);
            }

            owner.EmitTupleHeader(XRegisterTag, arm.Operands.Length);
            foreach (var operand in arm.Operands)
            {
                EmitCaseOperand(operand);
            }

            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitCheckedCallSequence(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence { Items: [_, .., var result] } sequence
                || !sequence.Items.Any(item => ReadTupleCallCheck(item) is not null))
            {
                return false;
            }

            Term? constant = null;
            if (result is not Expr.Call && !AttributeLiteral.TryNormalizeConstant(result, out constant))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var statements = constant is null ? sequence.Items : sequence.Items.Take(sequence.Items.Count - 1);
            var items = FlattenCallArguments(statements);
            if (ReadCallsWithChecks(items, parameters, out var checks) is not { Length: > 0 } calls
                || ReadSavedCallSequence(
                    calls,
                    parameters,
                    extraction: null,
                    constant: constant,
                    checks: checks
                ) is not { } plan)
            {
                return false;
            }

            EmitSavedCallSequence(plan);

            return true;
        }

        private (Expr.Call Call, string? Result)[]? ReadCallsWithChecks(
            IReadOnlyList<Expr> items,
            string[] parameters,
            out Dictionary<int, CallResultCheck> checks
        )
        {
            checks = [];
            var rewritten = items.ToArray();
            var names = parameters.ToHashSet(StringComparer.Ordinal);
            for (int index = 0; index < items.Count; index++)
            {
                if (ReadTupleCallCheck(items[index]) is { } tuple)
                {
                    var (check, binding) = tuple;
                    if (check.Bindings?.Any(field => !names.Add(field.Name)) == true
                        || binding is not null && !names.Add(binding))
                    {
                        return null;
                    }

                    checks.Add(index, check);
                    rewritten[index] = check.Match with
                    {
                        Pattern = new Pattern.Variable(binding ?? VariableScopeNames.Wildcard)
                    };
                }
                else if (items[index] is Expr.Match { Pattern: Pattern.Literal { Value: Atom atom }, Value: Expr.Call } exact)
                {
                    checks.Add(index, new CallResultCheck(
                        exact,
                        atom,
                        null,
                        null
                    ));
                    rewritten[index] = exact with { Pattern = new Pattern.Variable(VariableScopeNames.Wildcard) };
                }
                else if (items[index] is Expr.Match { Pattern: Pattern.Variable variable, Value: Expr.Call }
                    && variable.Name != VariableScopeNames.Wildcard && !names.Add(variable.Name))
                {
                    return null;
                }
            }

            return ReadStraightCalls(rewritten, parameters);
        }

        private static (CallResultCheck Check, string? Binding)? ReadTupleCallCheck(Expr expression)
        {
            if (ReadSimpleTaggedCallMatch(expression) is { } tagged)
            {
                var (check, payload) = tagged;

                return (new(
                    check.Match,
                    check.Tag,
                    check.Arity,
                    payload?.Field
                ), payload?.Name);
            }

            if (expression is not Expr.Match { Pattern: Pattern.Tuple tuple, Value: Expr.Call } match)
            {
                return null;
            }

            Atom? tag = HasTupleTag(tuple, out Atom atom) ? atom : null;
            var fields = new List<(int Field, string Name)>();
            for (int index = tag is null ? 0 : 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is not Pattern.Variable variable)
                {
                    return null;
                }

                if (variable.Name != VariableScopeNames.Wildcard)
                {
                    fields.Add((index, variable.Name));
                }
            }

            if (fields is [var field])
            {
                return (new(
                    match,
                    tag,
                    tuple.Items.Count,
                    field.Field
                ), field.Name);
            }

            return (new(
                match,
                tag,
                tuple.Items.Count,
                null,
                Bindings: fields.Count == 0 ? null : fields.ToArray()
            ), null);
        }

        private static string[] ReadCallResultRegisters(
            CallResultCheck check,
            int nextCall,
            Expr.Call consumer,
            IReadOnlyDictionary<string, int> lastReads,
            Dictionary<string, int> saved,
            List<int> lastSlotReads,
            Dictionary<int, CallResultCheck> checks
        )
        {
            var fields = check.Bindings!.Where(field => lastReads.GetValueOrDefault(field.Name, -1) == nextCall).ToArray();
            var registers = new string[fields.Length];
            var projections = new List<(int Field, int Register, bool Saved)>();
            for (int index = 0; index < fields.Length; index++)
            {
                int register = (index + 1) % fields.Length;
                registers[register] = fields[index].Name;
                projections.Add((fields[index].Field, register, false));
            }

            var occupied = saved.Values.ToHashSet();
            int slot = 0;
            foreach (var (field, name) in check.Bindings!)
            {
                int lastUse = lastReads.GetValueOrDefault(name, -1);
                if (lastUse <= nextCall)
                {
                    continue;
                }

                while (occupied.Contains(slot))
                {
                    slot++;
                }

                saved.Add(name, slot);
                if (slot == lastSlotReads.Count)
                {
                    lastSlotReads.Add(lastUse);
                }
                else
                {
                    lastSlotReads[slot] = lastUse;
                }

                projections.Add((field, slot, true));
                slot++;
            }

            if (fields is [var single] && projections.Count > 1)
            {
                int[] destinations = Enumerable.Range(0, consumer.Arguments.Count)
                    .Where(index => consumer.Arguments[index] is Expr.Variable variable && variable.Name == single.Name)
                    .ToArray();
                int destination = destinations is [int argument] && argument > 0 ? argument
                    : projections.Any(field => field.Saved && field.Field > single.Field) ? 1 : 0;
                if (destination != 0)
                {
                    registers = Enumerable.Repeat(VariableScopeNames.Wildcard, destination + 1).ToArray();
                    registers[destination] = single.Name;
                    projections[0] = (single.Field, destination, false);
                }
            }

            checks[nextCall - 1] = check with
            {
                // X0 holds the source tuple until the final projection.
                Projections = projections.OrderBy(field => !field.Saved && field.Register == 0)
                    .ThenBy(field => field.Field).ToArray()
            };

            return registers;
        }

        private static IEnumerable<string> ReadAdditionalCallResultBindings(Dictionary<int, CallResultCheck>? checks) =>
            checks?.Values.SelectMany(check => check.Bindings ?? []).Select(field => field.Name) ?? [];

        private static DeferredCallTuple? ReadDeferredCallTuple(
            CallResultCheck check,
            int nextCall,
            (Expr.Call Call, string? Result)[] calls,
            IReadOnlyDictionary<string, int> firstReads,
            IReadOnlyDictionary<string, int> lastReads
        )
        {
            var fields = check.Bindings!.Where(field => firstReads.GetValueOrDefault(field.Name, -1) > nextCall
                && firstReads[field.Name] == lastReads[field.Name] && lastReads[field.Name] < calls.Length).ToArray();
            if (fields.Length < 2)
            {
                return null;
            }

            int consumer = lastReads[fields[0].Name];
            if (fields.Any(field => lastReads[field.Name] != consumer)
                || !calls[consumer].Call.Arguments.All(IsPreparedOperand))
            {
                return null;
            }

            return new(FormattableString.Invariant($"\0checked-tuple-{nextCall}"), consumer, fields);
        }

        private DeferredCallTuple? ReadResultTupleLifetime(
            CallResultCheck check,
            int nextCall,
            (Expr.Call Call, string? Result)[] calls,
            IReadOnlyDictionary<string, int> firstReads,
            IReadOnlyDictionary<string, int> lastReads
        )
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || check is not { Tag: null, Arity: int arity, Bindings: { } bindings }
                || !HasFixedTupleCallResult(calls[nextCall - 1].Call, arity))
            {
                return null;
            }

            var fields = bindings.Where(field => lastReads.GetValueOrDefault(field.Name, -1) > nextCall).ToArray();
            if (fields.Count(field => lastReads[field.Name] == calls.Length) < 2)
            {
                return null;
            }

            var consumers = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                int use = lastReads[field.Name];
                if (use == calls.Length)
                {
                    if (firstReads.ContainsKey(field.Name))
                    {
                        return null;
                    }
                }
                else if (firstReads.GetValueOrDefault(field.Name, -1) != use
                    || !calls[use].Call.Arguments.All(IsPreparedOperand))
                {
                    return null;
                }

                consumers.Add(field.Name, use);
            }

            return new(
                FormattableString.Invariant($"\0checked-tuple-{nextCall}"),
                calls.Length,
                fields,
                consumers
            );
        }

        private static void PrepareCallResultChecks(
            (Expr.Call Call, string? Result)[] calls,
            Dictionary<string, int> lastReads,
            List<SavedCallStep> steps,
            CallSequenceTupleSource? tuple,
            Dictionary<int, CallResultCheck> checks
        )
        {
            foreach (int index in checks.Keys.ToArray())
            {
                CallResultCheck check = checks[index];
                if (check.Field is null || calls[index].Result is not { } name)
                {
                    continue;
                }

                int lastUse = lastReads.GetValueOrDefault(name, -1);
                if (lastUse <= index && (index < calls.Length - 1 || tuple?.Reads.Contains(name) != true))
                {
                    checks[index] = check with { Field = null };
                    continue;
                }

                if (index >= steps.Count || lastUse != index + 1
                    || steps[index] is not { Spill: null, Closure: null } next
                    || next.Call is not { ConstructedArgument: null, RegisterConstructions: null } call)
                {
                    continue;
                }

                int[] uses = Enumerable.Range(0, call.Call.Arguments.Count)
                    .Where(argument => call.Call.Arguments[argument] is Expr.Variable variable && variable.Name == name)
                    .ToArray();
                if (uses is [int destination] && destination != 0 && call.Moves.Remove((destination, 0)))
                {
                    checks[index] = check with { Destination = destination };
                }
            }
        }

        private void EmitCallResultCheck(
            CallResultCheck check,
            int failure,
            int frame,
            Action? beforeProjections = null
        )
        {
            if (check.SavedTupleSlot is int slot)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    frame - 1 - slot
                );
            }

            if (check.Arity is int arity)
            {
                if (check.Tag is { } tag)
                {
                    EmitDetailRecordTest(
                        0,
                        arity,
                        tag,
                        failure
                    );
                }
                else if (!check.ShapeKnown)
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        0,
                        arity,
                        failure
                    );
                }

                if (check.Field is int field)
                {
                    owner.EmitTuplePart(0, field, check.Destination);
                }

                beforeProjections?.Invoke();

                if (check.Projections is { } projections)
                {
                    foreach (var (element, register, saved) in projections)
                    {
                        owner.Op(GetTupleElement, XRegisterTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, element);
                        owner.Operand(saved ? YRegisterTag : XRegisterTag, saved ? frame - 1 - register : register);
                    }
                }
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(check.Tag!);
            }
        }
    }
}
