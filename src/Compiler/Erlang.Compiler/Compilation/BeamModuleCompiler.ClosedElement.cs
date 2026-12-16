using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosedElementProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }]
                || IsWildcard(input))
            {
                return false;
            }

            if (body is Expr.Call use && IsField(use))
            {
                int bits = owner.ReadProjectedArgumentType((function.Name, function.Arity), 0);
                if ((bits & TupleTypeBits) == 0)
                {
                    return false;
                }

                Project(use, XRegisterTag, bits);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (body is not Expr.Try
                {
                    After: null,
                    Body: Expr.Call { Arguments: [var argument] } invoke,
                    Clauses: var outcomes,
                    Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var trace] }], Body: Expr.Call fallback }]
                }
                || !IsEffectWildcard(kind) || !IsEffectWildcard(reason) || !IsEffectWildcard(trace) || !BindActionCall(ref invoke))
            {
                return false;
            }

            if (outcomes is [] && argument is Expr.Variable forwarded && forwarded.Name == input.Name && IsField(fallback))
            {
                int bits = owner.ReadProjectedArgumentType((function.Name, function.Arity), 0);
                if ((bits & TupleTypeBits) == 0)
                {
                    return false;
                }

                int recover = Label();
                Enter(recover);
                EmitBranchCall(invoke, location);
                owner.Op(TryEnd, YRegisterTag, 1);
                owner.EmitFrameReturn(2);
                Recover(recover);
                Project(fallback, YRegisterTag, bits);
                owner.EmitFrameReturn(2);

                return true;
            }

            if (argument is not Expr.Call projection || !IsField(projection)
                || outcomes is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: Expr.Call alternative },
                { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Variable returned }]
                || !DistinctBindings(input, result) || returned.Name != result.Name
                || !MatchesVariables(alternative.Arguments, input) || !MatchesVariables(fallback.Arguments, input)
                || !BindActionCall(ref alternative) || !BindActionCall(ref fallback))
            {
                return false;
            }

            int type = owner.ReadProjectedArgumentType((function.Name, function.Arity), 0);
            if ((type & TupleTypeBits) == 0)
            {
                return false;
            }

            int pass = Label();
            int caught = Label();
            Enter(caught);
            Project(projection, XRegisterTag, type);
            var afterCall = EmitBranchCall(invoke, CallLocation(projection, location));
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, pass);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            Tail(alternative, afterCall);
            Mark(pass);
            owner.EmitFrameReturn(2);
            Recover(caught);
            Tail(fallback, location);

            return true;

            bool IsField(Expr.Call call) =>
                call is
                {
                    DynamicRemote: false, Function: AutoImportNames.Element,
                    Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable tuple]
                }
                && position.Value.Sign > 0 && position.Value <= int.MaxValue && input.Name == tuple.Name
                && owner.ResolvesErlangBif(call);

            void Enter(int label)
            {
                EmitBranchFrame(1, 0, 1);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, label);
            }

            void Recover(int label)
            {
                Mark(label);
                owner.Op(TryCase, YRegisterTag, 1);
            }

            void Project(Expr.Call call, int tag, int bits)
            {
                owner.EmitCallLine(call, location);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 2));
                owner.LiteralOperand(((Expr.Literal)call.Arguments[0]).Value);
                owner.EmitTypedRegister(0, bits, registerTag: tag);
                owner.Operand(XRegisterTag, 0);
            }

            void Tail(Expr.Call call, BeamSourceLocation previous)
            {
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new EntryCall(
                    call,
                    call.Module,
                    [],
                    []
                ), previous, 2);
            }
        }
    }
}
