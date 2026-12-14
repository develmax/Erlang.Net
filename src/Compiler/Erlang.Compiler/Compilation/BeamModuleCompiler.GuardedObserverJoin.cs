using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedObserverJoin(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable target, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Variable item, Clauses: [
                            { Guard: null, Patterns: [AliasPattern alias], Body: var first },
                            { Guard: null, Patterns: [var fallback], Body: var other }]
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call commit } check,
                            Expr.Literal done]
                    }
                }]
                || !IsWildcard(fallback) || data.Name != item.Name || !MatchesVariables(commit.Arguments, target, data)
                || !TryResolveOrdinaryCallTarget(commit, out _) || !expected.Value.Equals(done.Value)
                || !TryReadPatternAlias(alias, out var name, out var shape) || !DistinctBindings(
                    data,
                    target,
                    context,
                    name
                )
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal key], Tail: Erlang.Pattern.Variable ignored }
                || !IsWildcard(ignored))
            {
                return false;
            }

            Action<int, int, bool>? ReadObserver(Expr expression)
            {
                if (expression is not Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [var format, var argument] } trace,
                        Expr.Try
                        {
                            Body: var prepared, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable result],
                                Body: Expr.Call { Arguments: [Expr.Variable handle, var category, Expr.Variable text, var detail] } report
                            }],
                            Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: { Count: 3 } fields }], Body: Expr.Literal }]
                        }]
                    }
                    || fields.Any(p => !IsWildcard(p)) || !DistinctBindings(
                        data,
                        target,
                        context,
                        name,
                        result
                    )
                    || !TryResolveOrdinaryCallTarget(trace, out _) || !TryFoldSourceConstant(format, out var message)
                    || ReadColumnList(prepared, 1, 2) is not { Values: [var sender, Expr.Variable payload] } print
                    || !TryFoldSourceConstant(sender, out var origin) || payload.Name != data.Name
                    || !TryResolveOrdinaryCallTarget(report, out _) || handle.Name != context.Name || text.Name != result.Name
                    || !TryFoldSourceConstant(category, out var kind) || !TryFoldSourceConstant(detail, out var options))
                {
                    return null;
                }

                bool wrap = argument is Expr.List { Items.Count: 1, Tail: null };
                if ((wrap ? ((Expr.List)argument).Items[0] : argument) is not Expr.Variable value
                    || value.Name != data.Name && !(ReferenceEquals(expression, first) && value.Name == name.Name))
                {
                    return null;
                }

                return (handler, join, last) =>
                {
                    if (wrap)
                    {
                        EmitOwnedRecordHeap(2, 0);
                        EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
                    }
                    else
                    {
                        ReloadOutgoingY(2, 1);
                    }
                    owner.EmitConstant(message, 0);
                    var at = EmitBranchCall(trace, location);
                    EmitOwnedRecordHeap(4, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 0);
                    EmitBranchCons(() => owner.LiteralOperand(origin), 0, 1);
                    owner.Op(TryEnter, YRegisterTag, 3);
                    owner.Operand(LabelTag, handler);
                    owner.EmitConstant(print.Prefix[0], 0);
                    at = EmitBranchCall(print.Call, at);
                    owner.Op(TryEnd, YRegisterTag, 3);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    owner.EmitConstant(kind, 1);
                    owner.EmitConstant(options, 3);
                    ReloadOutgoingY(0, 0);
                    owner.EmitSlotKills([0]);
                    EmitBranchCall(report, at);
                    JumpTo(join);
                    Mark(handler);
                    owner.Op(TryCase, YRegisterTag, 3);
                    if (!last)
                    {
                        JumpTo(join);
                    }
                };
            }

            if (ReadObserver(first) is not { } selected || ReadObserver(other) is not { } alternate)
            {
                return false;
            }

            int a = Label();
            int miss = Label();
            int b = Label();
            int join = Label();
            int fail = Label();
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(3, 4);
            for (int i = 0; i < 3; ++i)
            {
                SaveOutgoingX(2 - i, i);
            }
            owner.EmitNonemptyList(0, miss);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            selected(a, join, false);
            Mark(miss);
            alternate(b, join, true);
            Mark(join);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(4, 0);
            EmitBranchCall(commit, location);
            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            owner.EmitFrameReturn(0);
            EmitRowFailure(
                fail,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
