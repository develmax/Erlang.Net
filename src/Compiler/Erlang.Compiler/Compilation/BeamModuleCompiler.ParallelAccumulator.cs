using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Both spines advance or the clause fails before any call or frame.
        // A closed unary mapper permits a direct map update after the call,
        // since the only loop-carried state is the preceding map result.
        private bool TryEmitParallelAccumulator(FunctionDefinition function, int failure)
        {
            if (function.Arity is not (3 or 4) || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable left], Tail: Erlang.Pattern.Variable keys },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable right], Tail: Erlang.Pattern.Variable values },
                        .., Erlang.Pattern.Variable state] parameters,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable a, Expr.Variable b, .., Expr.Call
                        {
                            Arguments: [Expr.Variable item, var value, Expr.Variable map]
                        } update]
                    } recur
                },
                {
                    Guard: null, Patterns: [var empty, var end, .., Erlang.Pattern.Variable initial] terminal,
                    Body: Expr.Variable result
                }]
                || !IsEmptyListPattern(empty) || !IsEmptyListPattern(end) && end is not Erlang.Pattern.Variable
                || !IndependentVariables(terminal.Skip(IsEmptyListPattern(end) ? 2 : 1))
                || IsWildcard(initial) || result.Name != initial.Name || !DistinctBindings(
                    left,
                    keys,
                    right,
                    values,
                    state
                )
                || a.Name != keys.Name || b.Name != values.Name || item.Name != left.Name || map.Name != state.Name
                || !IsThreadEdge(recur, function) || !TryResolveOrdinaryCallTarget(update, out _))
            {
                return false;
            }

            Expr.Apply? projection = null;
            int target = -1;
            if (function.Arity == 3)
            {
                if (value is not Expr.Variable input || input.Name != right.Name)
                {
                    return false;
                }
            }
            else
            {
                if (parameters[2] is not Erlang.Pattern.Variable mapper || !DistinctBindings(
                    left,
                    keys,
                    right,
                    values,
                    state,
                    mapper
                )
                    || recur.Arguments[2] is not Expr.Variable carry || carry.Name != mapper.Name
                    || update is not { Module: MapModuleNames.Module, Function: MapModuleNames.Put }
                    || value is not Expr.Apply { Function: Expr.Variable callback } apply
                    || callback.Name != mapper.Name || !MatchesVariables(apply.Arguments, right)
                    || !ReadClosedParallelUpdate(function, recur, out target))
                {
                    return false;
                }
                projection = apply;
            }

            int done = Label();
            int head = function.Arity;
            int tail = head + 1;
            int frame = projection is null ? 2 : 5;
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                tail
            );
            owner.EmitNonemptyList(1, failure);
            EmitFrameAllocation(tail + 1, frame);
            if (projection is null)
            {
                SaveOutgoingX(tail, 1);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                owner.MoveToX0(XRegisterTag, head);
                EmitBranchCall(update, location);
                owner.EmitOrderedTailMoves([(2, 0)], [], [(0, 1), (1, 0)]);
            }
            else
            {
                SaveOutgoingX(head, 1);
                SaveOutgoingX(tail, 2);
                SaveOutgoingX(3, 3);
                SaveOutgoingX(2, 4);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                var at = location;
                owner.EmitArithmeticLine(projection.SourceLine, ref at);
                // The assembler operand is the lambda index, not the code label.
                // A layout probe or a forward definition has no such index yet.
                if (target >= 0)
                {
                    owner.Op(CallFunTyped, BeamWire.UnsignedTag, target);
                }
                else
                {
                    owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                }
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
                EmitMapInstruction(
                    false,
                    0,
                    3,
                    1,
                    1,
                    destination: 3,
                    sourceTag: YRegisterTag
                );
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitOrderedTailMoves([], [], [(0, 2), (1, 0), (2, 4)]);
            }

            EmitRetiredBranch(recur, frame, location);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (IsEmptyListPattern(end))
            {
                owner.EmitNilTest(XRegisterTag, 1, failure);
            }
            owner.MoveToX0(XRegisterTag, function.Arity - 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool ReadClosedParallelUpdate(FunctionDefinition function, Expr.Call recur, out int index)
        {
            index = -1;
            Expr.Fun? mapper = null;
            if (!HasOnlyLocalCalls(function, function.Arity, Accept) || mapper is null)
            {
                return false;
            }

            // The actual make_fun and the call_fun2 operand must use the
            // same lambda entry, even for look-alike nested definitions.
            int first = owner.closures.FindIndex(lambda => ReferenceEquals(lambda.SourceLambda, mapper));
            if (first >= 0 && owner.closures.FindLastIndex(lambda => ReferenceEquals(lambda.SourceLambda, mapper)) == first)
            {
                index = first;
            }

            return true;

            bool Accept(FunctionDefinition caller, Expr.Call call)
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                return HasKnownArgumentBinding(
                    caller,
                    call,
                    3,
                    value => value is Expr.Map or Expr.Literal { Value: MapTerm }
                ) && HasKnownArgumentBinding(
                    caller,
                    call,
                    2,
                    value =>
                    {
                        if (value is not Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 1 }] } closure
                            || mapper is not null && !ReferenceEquals(mapper, closure))
                        {
                            return false;
                        }
                        mapper = closure;

                        return true;
                    }
                );
            }
        }
    }
}
