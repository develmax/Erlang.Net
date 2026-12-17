using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SingleProjectionCall(
            Expr.Call Call,
            int Slot,
            (int Index, Term Value)[] Constants
        );

        private SingleProjectionCall? ReadSingleProjectionCall(Expr.Call call, Func<Expr, bool> accepts)
        {
            if (call.Arguments.Count >= FirstReservedXRegister || !BindColumnCall(ref call))
            {
                return null;
            }

            var values = new List<(int Index, Term Value)>();
            int slot = -1;
            for (int index = 0; index < call.Arguments.Count; index++)
            {
                Expr argument = call.Arguments[index];
                if (slot < 0 && accepts(argument))
                {
                    slot = index;
                }
                else if (TryFoldSourceConstant(argument, out var literal))
                {
                    values.Add((index, literal));
                }
                else
                {
                    return null;
                }
            }

            return slot < 0 ? null : new(call, slot, values.ToArray());
        }

        private BeamSourceLocation EmitSingleProjectionCall(
            SingleProjectionCall plan,
            BeamSourceLocation? previous = null,
            Action? beforeFinalMove = null
        )
        {
            foreach (var move in plan.Constants.OrderBy(item => item.Index == 0 ? 2 : item.Value is Atom ? 0 : 1)
                .ThenByDescending(item => item.Index))
            {
                if (move.Index == 0)
                {
                    beforeFinalMove?.Invoke();
                }
                owner.EmitConstant(move.Value, move.Index);
            }

            return EmitBranchCall(plan.Call, previous ?? location);
        }

        // The outer tag has been checked at every call site. The child
        // record and tuple must still be checked outside the catch. The
        // function-producing call and its invocation share the handler.
        private bool TryEmitCaughtProjectionApply(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, AliasPattern alias],
                    Body: Expr.Catch
                    {
                        Operand: Expr.Apply { Function: Expr.Call producer } invoke
                    }
                }]
                || !TryReadPatternAlias(alias, out var input, out var shape)
                || !ReadSingletonRecordPattern(
                    shape,
                    out var outer,
                    out int width,
                    out int column,
                    out var nested
                )
                || !ReadSingletonRecordPattern(
                    nested,
                    out var tag,
                    out int arity,
                    out int index,
                    out var part
                )
                || part is not Erlang.Pattern.Tuple pair || !IndependentVariables(
                    pair.Items.Where(item => !IsWildcard(item)),
                    a,
                    b,
                    input
                )
                || !DistinctBindings(a, b, input)
                || pair.Items.Where(item => !IsWildcard(item)).ToArray() is not [Erlang.Pattern.Variable value]
                || !MatchesVariables(
                    invoke.Arguments,
                    a,
                    value,
                    b
                )
                || ReadSingleProjectionCall(producer, MatchesAccess) is not { } call
                || call.Slot is < 2 or > 3
                || !HasCheckedRecordEdge(
                    function,
                    2,
                    outer.Name,
                    width
                ))
            {
                return false;
            }

            var field = (Expr.RecordAccess)producer.Arguments[call.Slot];
            int position = Array.IndexOf(pair.Items.ToArray(), value);
            int handler = Label();
            owner.EmitTuplePart(2, column, 3);
            EmitDetailRecordTest(
                3,
                arity,
                tag,
                failure
            );
            owner.EmitTuplePart(3, index, 4);
            owner.EmitTupleCheck(4, pair.Items.Count, failure);
            owner.EmitTuplePart(3, field.Index, call.Slot);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.Op(CatchEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            var at = EmitSingleProjectionCall(call);
            owner.EmitTuplePart(
                0,
                position,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(0, 3);
            owner.EmitArithmeticLine(invoke.SourceLine, ref at);
            owner.Op(CallFun, BeamWire.UnsignedTag, invoke.Arguments.Count);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, 3);
            owner.EmitFrameReturn(4);

            return true;

            bool MatchesAccess(Expr expression) =>
                expression is Expr.RecordAccess { Value: Expr.RecordAccess { Value: Expr.Variable source } parent } child
                && source.Name == input.Name && parent.Name == outer.Name && parent.Arity == width && parent.Index == column
                && child.Name == tag.Name && child.Arity == arity && child.Index > 0 && child.Index < arity;
        }
    }
}
