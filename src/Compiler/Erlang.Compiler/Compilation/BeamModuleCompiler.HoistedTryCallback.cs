using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_opt:shrink_try moves leading non-throwing definitions
        // before the tag, preserving their order. A closed literal fun
        // then shares its heap reservation with the handler frame.
        private bool TryEmitHoistedTryCallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || variables.Count != 0
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Try
                        {
                            After: null, Clauses: [], Body: Expr.Call invocation,
                            Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [var kind, Erlang.Pattern.Variable reason, var trace]
                                    }],
                                    Body: Expr.Tuple result
                                }]
                        }
                    }]
                || !IsWildcard(kind) || !IsWildcard(trace) || IsWildcard(reason)
                || ReadCaseTuple(
                    result,
                    reason.Name,
                    new(),
                    selectorRegister: 1
                ) is not { UsesSelector: true } reply)
            {
                return false;
            }

            int argument = Array.FindIndex(invocation.Arguments.ToArray(), value => value is Expr.Fun);
            if (argument < 0 || invocation.Arguments[argument] is not Expr.Fun { SelfName: null } callback
                || ReadEntryCall(invocation, [], preparedOperand: argument) is not { Moves.Count: 0 } call)
            {
                return false;
            }

            int handler = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 0, 1);
            EmitGeneralClosure(callback, heapChecked: true, destination: argument);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitEntryCall(call);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            EmitCaseTuple(reply with
            {
                EntryLive = 2
            });
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
