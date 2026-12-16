using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // For a closed callback loop, share the tail and the callback
        // between retry and emit arms. Only the output crosses a non-tail
        // recursive call. The pair column can reuse its slot on all edges.
        private bool TryEmitListCallbackContinuation(FunctionDefinition function, int failure)
        {
            if (!CanEmitCursorOwner(function) || function.Arity != 3
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable state,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable directive, Value: Expr.Case
                                {
                                    Value: Expr.Variable cursor, Clauses: [
                                    { Guard: null, Patterns: [var empty], Body: Expr.Literal final },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Literal more }]
                                }
                            },
                        Expr.Case
                            {
                                Value: Expr.Apply { Function: Expr.Variable callee } invoke, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom retry }, Erlang.Pattern.Variable rest, Erlang.Pattern.Variable item]
                                    }],
                                    Body: var again
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom skip }, BitPattern { Segments: [] }]
                                    }], Body: var advance
                                },
                            ..]
                            } decision]
                        }
                    }]
                || !DistinctBindings(
                    callback,
                    state,
                    head,
                    tail,
                    directive,
                    rest,
                    item
                )
                || !IsEmptyListPattern(empty) || !IsWildcard(any) || cursor.Name != tail.Name
                || callee.Name != callback.Name || !MatchesVariables(
                    invoke.Arguments,
                    state,
                    head,
                    directive
                )
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || again is not Expr.List { Items: [Expr.Variable emitted], Tail: Expr.Call restart }
                || emitted.Name != item.Name || !Recursive(restart)
                || restart.Arguments[2] is not Expr.List { Items: [Expr.Variable prefix], Tail: Expr.Variable suffix }
                || prefix.Name != rest.Name || suffix.Name != tail.Name
                || advance is not Expr.Call bypass || !Recursive(bypass)
                || bypass.Arguments[2] is not Expr.Variable next || next.Name != tail.Name)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, (Expr.Call? Recur, Term? Reset)>(MapKeyOrder);
            foreach (var clause in decision.Clauses.Skip(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                        }],
                        Body: Expr.List { Items: [Expr.Variable output], Tail: var continuation }
                    }
                    || !DistinctBindings(
                        callback,
                        state,
                        head,
                        tail,
                        directive,
                        payload
                    ) || payload.Name != output.Name)
                {
                    return false;
                }

                Term? reset = null;
                var loop = continuation as Expr.Call;
                if (continuation is not null)
                {
                    if (loop is null || !Recursive(loop))
                    {
                        return false;
                    }

                    if (loop.Arguments[2] is Expr.Variable source)
                    {
                        if (source.Name != tail.Name)
                        {
                            return false;
                        }
                    }
                    else if (!TryFoldSourceConstant(loop.Arguments[2], out reset))
                    {
                        return false;
                    }
                }

                if (!arms.TryAdd(tag, (loop, reset)))
                {
                    return false;
                }
            }

            bool grounded = false;
            if (arms.Count < 2 || !arms.ContainsKey(skip)
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, call) =>
                {
                    if (caller.Name == function.Name && caller.Arity == function.Arity)
                    {
                        return Recursive(call);
                    }

                    grounded = true;

                    return ReadFunctionArgument(call.Arguments[0]) is { Arity: 3 };
                }
                ) || !grounded)
            {
                return false;
            }

            const int frame = 4;
            const int savedCallback = 3;
            const int savedState = 2;
            const int savedTail = 1;
            const int savedOutput = 0;
            int pending = Label();
            int ready = Label();
            int triple = Label();
            int pair = Label();
            var targets = arms.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
            int emit = Label();
            int invalid = Label();
            EmitProjectionTest(IsNonemptyList, 2, failure);
            EmitFrameAllocation(function.Arity, frame);
            owner.EmitSlotKills([savedOutput]);
            SaveOutgoingX(1, savedState);
            SaveOutgoingX(0, savedCallback);
            owner.Op(GetList, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, savedTail);
            owner.Op(IsNil, LabelTag, pending);
            owner.Operand(YRegisterTag, savedTail);
            owner.EmitConstant(final.Value, 2);
            JumpTo(ready);
            Mark(pending);
            owner.EmitConstant(more.Value, 2);
            Mark(ready);
            ReloadOutgoingY(savedCallback, invoke.Arguments.Count);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitKnownCallback(invoke, location);
            owner.EmitTupleArityDispatch(invalid, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                2,
                savedOutput
            );
            owner.EmitAtomTest(1, retry.Name, invalid);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                savedTail,
                2
            );
            Restore(null);
            Append(restart);

            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                savedOutput
            );
            EmitAtomMatrixSelection(1, invalid, arms.Keys.Select(tag => (tag, targets[tag])));
            foreach (var (tag, arm) in arms.Reverse())
            {
                Mark(targets[tag]);
                if (tag.Equals(skip))
                {
                    owner.Op(ExactEqualTest, LabelTag, emit);
                    owner.Operand(YRegisterTag, savedOutput);
                    owner.LiteralOperand(new BitString([]));
                    ReloadOutgoingY(savedTail, 2);
                    Restore(null);
                    owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
                    owner.Operand(LabelTag, entry);
                    owner.Operand(BeamWire.UnsignedTag, frame);
                    Mark(emit);
                }

                if (arm.Recur is null)
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 0);
                    EmitWindowSingleton(YRegisterTag, savedOutput, 0);
                    owner.EmitFrameReturn(frame);
                    continue;
                }

                if (arm.Reset is null)
                {
                    ReloadOutgoingY(savedTail, 2);
                }

                Restore(arm.Reset);
                Append(arm.Recur);
            }

            EmitBinaryCaseFailure(decision, invalid, 0);

            return true;

            bool Recursive(Expr.Call call) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable f, Expr.Variable s, _] }
                && call.Function == function.Name && f.Name == callback.Name && s.Name == state.Name;

            void Restore(Term? reset)
            {
                ReloadOutgoingY(savedState, 1);
                if (reset is not null)
                {
                    owner.EmitConstant(reset, 2);
                }

                ReloadOutgoingY(savedCallback, 0);
            }

            void Append(Expr.Call call)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    savedOutput,
                    YRegisterTag,
                    savedCallback
                );
                EmitRangeTrim(savedCallback, 1);
                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
            }
        }
    }
}
