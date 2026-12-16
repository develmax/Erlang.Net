using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SingletonPack(Expr.Call Call, Term Constant, Expr Item);

        private SingletonPack? ReadSingletonPack(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [var key, Expr.List { Items: [var item], Tail: null }]
                } call || !TryResolveOrdinaryCallTarget(call, out var module)
                || !AttributeLiteral.TryNormalizeConstant(key, out Term value))
            {
                return null;
            }

            return new SingletonPack(call with { Module = module }, value, item);
        }

        private static Expr.Apply? ReadUnaryInvocation(Expr expression, Erlang.Pattern.Variable callback, Erlang.Pattern.Variable input) =>
            expression is Expr.Apply { Function: Expr.Variable fun, Arguments: [Expr.Variable value] } apply
                && fun.Name == callback.Name && value.Name == input.Name ? apply : null;

        private void EmitUnaryInvocation(Expr.Apply apply, bool checkedArity, ref BeamSourceLocation at)
        {
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            if (checkedArity)
            {
                owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
            }
            else
            {
                owner.Op(CallFun, BeamWire.UnsignedTag, 1);
            }
        }

        private void EmitSingletonPack(
            SingletonPack pack,
            ref BeamSourceLocation at,
            bool reserved = false,
            int? exchange = null
        )
        {
            if (!reserved)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
            }

            EmitBranchCons(() => owner.Operand(exchange.HasValue ? YRegisterTag : XRegisterTag, exchange ?? 0), null, 1);
            if (exchange is int slot)
            {
                SaveOutgoingX(0, slot);
            }

            owner.EmitConstant(pack.Constant, 0);
            at = EmitBranchCall(pack.Call, at);
        }

        private bool TryEmitSequentialCallbackPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable callback, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable payload,
                            Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.Flatten,
                                    DynamicRemote: false, Arguments: [Expr.Call build]
                                } flatten,
                                Clauses: [
                                { Guard: null, Patterns: [var empty], Body: var nil },
                                {
                                    Guard: null,
                                    Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable rest }],
                                    Body: Expr.Variable dropped
                                }]
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable pair,
                            Value: Expr.List { Tail: null, Items: [var first, var between, var second] } inner
                        },
                            var output]
                    }
                }]
                || !DistinctBindings(
                    source,
                    callback,
                    left,
                    right,
                    rest,
                    payload,
                    pair
                )
                || !MatchesVariables(
                    build.Arguments,
                    source,
                    callback,
                    left,
                    right
                )
                || !TryResolveOrdinaryCallTarget(build, out var module)
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !IsEffectWildcard(ignored)
                || dropped.Name != rest.Name || !AttributeLiteral.TryNormalizeConstant(between, out _)
                || ReadSingletonPack(first) is not { } packLeft || ReadSingletonPack(second) is not { } packRight
                || ReadUnaryInvocation(packLeft.Item, callback, left) is not { } invokeLeft
                || ReadUnaryInvocation(packRight.Item, callback, right) is not { } invokeRight
                || ReadRetainedCons(
                    inner with { Items = [new Expr.Variable(left.Name), between, new Expr.Variable(right.Name)] },
                    (left, YRegisterTag, 0),
                    (right, XRegisterTag, 0)
                ) is not { } elements
                || ReadRetainedCons(output, (pair, XRegisterTag, 0), (payload, YRegisterTag, 1)) is not { } result)
            {
                return false;
            }

            int absent = Label();
            int common = Label();
            EmitGeneralFrame(4, 3, 4);
            for (int i = 1; i < 4; i++)
            {
                SaveOutgoingX(4 - i, i);
            }

            var at = EmitBranchCall(build with { Module = module }, location);
            at = EmitBranchCall(flatten, at);
            // On normal return lists:flatten/1 is proper. Do not transfer
            // this fact to a same-named local function or to flatten/2.
            owner.EmitNonemptyList(0, absent);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            JumpTo(common);
            Mark(absent);
            owner.EmitConstant(Nil.Value, 0, YRegisterTag);
            Mark(common);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(2, 3);
            EmitUnaryInvocation(invokeLeft, false, ref at);
            EmitSingletonPack(packLeft, ref at);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 0);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(2, 2);
            // The same immutable closure returned from the first invocation.
            EmitUnaryInvocation(invokeRight, true, ref at);
            EmitSingletonPack(packRight, ref at);
            EmitOwnedRecordHeap(ConsHeapWords * (elements.Heads.Length + result.Heads.Length), 1);
            EmitRetainedCons(elements);
            EmitRetainedCons(result);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
