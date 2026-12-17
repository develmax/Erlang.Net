using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CallbackPair(
            Expr.FunctionReference Reference,
            int Target,
            Expr.Call Call,
            Term Mode,
            Expr Payload
        );

        private CallbackPair? ReadCallbackPair(
            Clause arm,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable saved,
            params Erlang.Pattern.Variable[] rest
        )
        {
            if (arm.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple
                        {
                            Items: [
                        Expr.FunctionReference reference, Expr.Tuple { Items: [Expr.Variable env, var payload] }]
                        }
                    },
                    Expr.Call { Arguments: [Expr.Variable first, Expr.Literal mode, Expr.Variable result] } use]
                }
                || !DistinctBindings([context, saved, pair, .. rest]) || first.Name != context.Name
                || env.Name != saved.Name || result.Name != pair.Name || !TryResolveOrdinaryCallTarget(use, out _)
                || !entries.TryGetValue((reference.Name, reference.Arity), out int target))
            {
                return null;
            }

            return new(
                reference,
                target,
                use,
                mode.Value,
                payload
            );
        }

        private bool TryEmitCallbackPairDispatch(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable ctx, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Guard: var isList, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var settings] } open,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom ok },
                                    Erlang.Pattern.Variable item]
                            }]
                        } found,
                        { Guard: null, Patterns: [Erlang.Pattern.Variable retained], Body: Expr.Variable unchanged }]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable index, Erlang.Pattern.Variable unused],
                    Guard: var isInteger, Body: Expr.Call
                    {
                        Arguments: [Expr.Variable env, Expr.Literal mode,
                            Expr.Call { Arguments: [Expr.Literal key, Expr.Variable value] } build]
                    } submit
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable second, Erlang.Pattern.Literal { Value: Atom fallback },
                        Erlang.Pattern.Variable data]
                } other,
                {
                    Patterns: [Erlang.Pattern.Variable third, AliasPattern alias, Erlang.Pattern.Variable ignored], Guard: var isFunction,
                    Body: Expr.Call { Arguments: [Expr.Variable direct, Expr.Literal kind, Expr.Variable actual] } use
                }]
                || !IsUnaryBif(isList, AutoImportNames.IsList, input) || !IsUnaryBif(isInteger, AutoImportNames.IsInteger, index)
                || !TryReadPatternAlias(alias, out var pair, out var tuple)
                || tuple is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable fun, Erlang.Pattern.Variable payload] }
                || !IsUnaryBif(isFunction, AutoImportNames.IsFunction, fun)
                || !DistinctBindings(first, index) || !IndependentVariables([unused], first, index)
                || !DistinctBindings(third, pair, fun) || !IndependentVariables(
                    [payload, ignored],
                    third,
                    pair,
                    fun
                )
                || !DistinctBindings(
                    ctx,
                    input,
                    state,
                    retained
                ) || source.Name != input.Name || retained.Name != unchanged.Name
                || first.Name != env.Name || index.Name != value.Name || third.Name != direct.Name || actual.Name != pair.Name
                || ReadCallbackPair(
                    found,
                    ctx,
                    state,
                    input,
                    item
                ) is not { Payload: Expr.Variable result } checkedPair
                || result.Name != item.Name || ReadCallbackPair(other, second, data) is not { } constantPair
                || !AttributeLiteral.TryNormalizeConstant(settings, out var options)
                || !AttributeLiteral.TryNormalizeConstant(constantPair.Payload, out var constant)
                || new[] { open, build, submit, use }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int error = Label();
            int numeric = Label();
            int composed = Label();
            int literal = Label();
            owner.Op(IsList, LabelTag, numeric);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(options, 1);
            var at = EmitBranchCall(open, location);
            owner.EmitCatchTagTest(0, ok.Name, error);
            owner.EmitClosureAllocation(6, 1, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitPair(
                checkedPair,
                YRegisterTag,
                0,
                null
            );
            ReloadOutgoingY(1, 0);
            EmitBranchTail(checkedPair.Call, 2, at);
            Mark(error);
            owner.EmitFrameReturn(2);
            Mark(numeric);
            owner.Op(IsInteger, LabelTag, composed);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(build, location);
            owner.EmitConstant(mode.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(submit, 1, at);
            Mark(composed);
            owner.Op(IsTuple, LabelTag, literal);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 0, 3);
            owner.Op(IsFunction, LabelTag, failure);
            owner.Operand(XRegisterTag, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(kind.Value, 1);
            EmitPreparedTail(use, location);
            Mark(literal);
            owner.EmitAtomTest(1, fallback.Name, failure);
            owner.EmitClosureAllocation(6, 3, 1);
            EmitPair(
                constantPair,
                XRegisterTag,
                2,
                constant
            );
            EmitPreparedTail(constantPair.Call, location);

            return true;

            void EmitPair(
                CallbackPair callback,
                int inputTag,
                int register,
                Term? value
            )
            {
                owner.EmitDeclaredFunctionReference(callback.Reference, callback.Target, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.Operand(inputTag, register);
                if (value is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(value);
                }
                owner.EmitTupleHeader(XRegisterTag, 2, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, register);
                owner.EmitConstant(callback.Mode, 1);
            }
        }
    }
}
