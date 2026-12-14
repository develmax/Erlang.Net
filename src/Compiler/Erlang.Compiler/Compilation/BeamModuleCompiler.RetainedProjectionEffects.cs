using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitComputedCaptureMapper(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasProperListResult
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator] }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable environment
                        ],
                    Body: Expr.List
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [
                                    Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                                Left: Expr.Variable head, Right: Expr.Literal { Value: Integer offset }
                            } operation,
                                    Expr.Variable argument
                                ]
                        } map],
                        Tail: Expr.Call
                        {
                            DynamicRemote: false, Module: null, Arguments: [Expr.Variable rest, Expr.Variable saved]
                        } recur
                    }
                },
                { Guard: null, Body: var emptyResult },
                { Guard: null, Body: Expr.Call failure }
                ] || !DistinctBindings(item, tail, environment) || !IsNilExpression(emptyResult)
                || head.Name != item.Name || rest.Name != tail.Name || saved.Name != environment.Name
                || argument.Name != environment.Name || recur.Function != function.Name
                || !entries.TryGetValue((function.Name, 2), out int target)
                || !TryResolveOrdinaryCallTarget(map, out var module))
            {
                return false;
            }

            // There is no outgoing frame on the test or arithmetic failure edges.
            // Only the suffix and environment cross the first call.
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = location;
            EmitAccumulatorOperation(
                operation,
                3,
                () =>
            {
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(offset);
            },
                2,
                ref at
            );
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(map with { Module = module }, at);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            if (at != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitRecursiveCons(target, 2);
            if (CallLocation(failure, location) == location)
            {
                owner.EmitMappingEnd(empty, Label());
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            return true;
        }

        private sealed record PrefixEffect(
            EntryCall Call,
            Term Field,
            Expr.Binary Append,
            Term Prefix
        );

        private bool TryEmitRetainedProjectionEffects(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var projection },
                                Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, var options] } effect,
                                _, ..
                            ]
                        } sequence
                    }
                ] || !DistinctBindings(first, second, name) || x.Name != second.Name || y.Name != first.Name
                || ReadProjectionChain(projection, first.Name) is not { } calls
                || !TryFoldSourceConstant(options, out var initial)
                || !TryResolveOrdinaryCallTarget(effect, out var module))
            {
                return false;
            }

            // If this is the last use of the second input, reuse its outgoing
            // slot for the projection instead of allocating a third slot.
            if (sequence.Items is [_, _, Expr.Call
                {
                    Arguments: [Expr.Variable input, var key, Expr.List
                    {
                        Items: [Expr.Tuple { Items: [var tag, Expr.Variable value] }], Tail: null
                    }]
                } apply] && input.Name == first.Name && value.Name == name.Name
                && TryFoldSourceConstant(key, out var selector) && TryFoldSourceConstant(tag, out var label)
                && TryResolveOrdinaryCallTarget(apply, out var target))
            {
                EmitBranchFrame(2, 0);
                var previous = EmitProjectionChain(calls);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(1, 1);
                owner.EmitConstant(initial, 2);
                previous = EmitBranchCall(effect with { Module = module }, previous);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(label);
                owner.Operand(YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
                owner.EmitConstant(selector, 1);
                ReloadOutgoingY(1, 0);
                EmitPreparedFrameTail(new EntryCall(
                    apply,
                    target,
                    [],
                    []
                ), previous, 2);

                return true;
            }

            var actions = new List<PrefixEffect>();
            foreach (var statement in sequence.Items.Skip(2))
            {
                if (statement is not Expr.Call
                    {
                        Arguments: [
                            Expr.Variable receiver, Expr.Variable source, var column,
                            Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable suffix } append
                        ]
                    } action || receiver.Name != second.Name || source.Name != first.Name || suffix.Name != name.Name
                    || !TryFoldSourceConstant(column, out var field) || !TryFoldSourceConstant(prefix, out var text)
                    || text is not Cons || !TryResolveOrdinaryCallTarget(action, out var resolved))
                {
                    return false;
                }
                actions.Add(new(
                    new EntryCall(
                        action,
                        resolved,
                        [],
                        []
                    ),
                    field,
                    append,
                    text
                ));
            }

            EmitBranchFrame(2, 1);
            var at = EmitProjectionChain(calls);
            ReloadOutgoingY(1, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(initial, 2);
            at = EmitBranchCall(effect with { Module = module }, at);
            for (int index = 0; index < actions.Count; index++)
            {
                var action = actions[index];
                bool last = index == actions.Count - 1;
                ReloadOutgoingY(0, 1);
                if (last)
                {
                    EmitRangeTrim(1, 2);
                }
                owner.EmitConstant(action.Prefix, 0);
                owner.EmitArithmeticLine(action.Append.SourceLine, ref at);
                EmitAppend();
                owner.EmitConstant(action.Field, 2);
                ReloadOutgoingY(last ? 1 : 2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(last ? 0 : 1, 0);
                if (last)
                {
                    EmitPreparedFrameTail(action.Call, at, 2);
                }
                else
                {
                    at = EmitBranchCall(action.Call.Call with { Module = action.Call.Module }, at);
                }
            }

            return true;
        }
    }
}
