using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SelfEnvelope(
            Expr.Binary Message,
            Term Target,
            Term Tag,
            string? Argument
        );

        private SelfEnvelope? ReadSelfEnvelope(Expr expression)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Literal target,
                    Right: Expr.Tuple { Items: [Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self, var body] }
                } send
                || !owner.ResolvesErlangBif(self))
            {
                return null;
            }
            if (body is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable argument] })
            {
                return new(
                    send,
                    target.Value,
                    tag.Value,
                    argument.Name
                );
            }

            return AttributeLiteral.TryNormalizeConstant(body, out var value)
                ? new(
                    send,
                    target.Value,
                    value,
                    null
                ) : null;
        }

        private BeamSourceLocation EmitSelfEnvelope(
            SelfEnvelope envelope,
            int input,
            int kind,
            BeamSourceLocation previous,
            int[]? release = null
        )
        {
            int self = kind == XRegisterTag && input == 0 && envelope.Argument is not null ? 1 : 0;
            int slot = 1 - self;
            EmitReceiverSelf(self);
            if (envelope.Argument is not null)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, slot);
                owner.LiteralOperand(envelope.Tag);
                owner.Operand(kind, input);
            }
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, self);
            if (envelope.Argument is not null)
            {
                owner.Operand(XRegisterTag, slot);
            }
            else
            {
                owner.LiteralOperand(envelope.Tag);
            }
            if (release is { Length: > 0 })
            {
                owner.EmitSlotKills(release);
            }
            owner.EmitConstant(envelope.Target, 0);
            owner.EmitArithmeticLine(envelope.Message.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);

            return previous;
        }

        private bool TryEmitEnvelopeContinuation(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: { Count: > 0 } args,
                    Body: Expr.Sequence { Items: [var send, ..] statements }
                }]
                || ReadSelfEnvelope(send) is not { } envelope)
            {
                return false;
            }

            int input = args.Count - 1;
            var action = args[0] as Erlang.Pattern.Literal;
            if (args.Count is not (1 or 2) || (action is null ? 0 : 1) + (envelope.Argument is null ? 0 : 1) != args.Count
                || envelope.Argument is not null && (args[input] is not Erlang.Pattern.Variable argument
                    || IsWildcard(argument) || envelope.Argument != argument.Name))
            {
                return false;
            }

            Expr.Call? next = null;
            Atom? wrapper = null;
            Term? constant = null;
            if (statements is [_, Expr.Call { Arguments.Count: 0 } tail] && TryResolveOrdinaryCallTarget(tail, out _))
            {
                next = tail;
            }
            else if (statements is [_, Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call { Arguments.Count: 0 } call },
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }]
                && !IsWildcard(bound) && bound.Name == returned.Name && bound.Name != envelope.Argument && TryResolveOrdinaryCallTarget(call, out _))
            {
                next = call;
                wrapper = tag;
            }
            else if (statements is not [_, var done] || !AttributeLiteral.TryNormalizeConstant(done, out constant))
            {
                return false;
            }

            if (action is not null)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(action.Value);
            }
            EmitFrameAllocation(envelope.Argument is null ? 0 : args.Count, 0, envelope.Argument is null ? 3 : 6);
            var at = EmitSelfEnvelope(
                envelope,
                input,
                XRegisterTag,
                location
            );
            if (next is null)
            {
                owner.EmitConstant(constant!, 0);
                owner.EmitFrameReturn();
            }
            else if (wrapper is not null)
            {
                EmitBranchCall(next, at);
                EmitOwnedRecordHeap(3, 1);
                EmitLookupTag(wrapper, 0);
                owner.EmitFrameReturn();
            }
            else
            {
                EmitBranchTail(next, 0, at);
            }

            return true;
        }
    }
}
