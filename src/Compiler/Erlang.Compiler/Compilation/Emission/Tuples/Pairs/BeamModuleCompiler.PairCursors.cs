using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairCursor(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.List { Tail: null, Items.Count: 0 }], Body: Expr.Literal done },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }],
                        Tail: Erlang.Pattern.Variable rest
                    }], Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Call resume] }
                }]
                && DistinctBindings(
                    context,
                    left,
                    right,
                    rest
                ) && MatchesVariables(
                    effect.Arguments,
                    context,
                    left,
                    right
                )
                && MatchesVariables(resume.Arguments, context, rest) && TryResolveOrdinaryCallTarget(effect, out _)
                && TryResolveOrdinaryCallTarget(resume, out _))
            {
                int finish = Label();
                owner.EmitNonemptyList(1, finish);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.EmitTupleCheck(2, 2, failure);
                EmitFrameAllocation(4, 2);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(0, 1);
                owner.EmitTuplePart(2, 0, 1);
                owner.EmitTuplePart(2, 1, 2);
                var at = EmitBranchCall(effect, location);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                EmitBranchTail(resume, 2, at);
                Mark(finish);
                owner.EmitNilTest(XRegisterTag, 1, failure);
                owner.EmitLiteralReturn(done.Value);

                return true;
            }

            if (!function.HasNilTerminatedMapperResult || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Call map] }], Tail: Expr.Call loop }
                },
                    ..,
                { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items.Count: 0 }, var a, var b], Body: Expr.Literal { Value: Nil } },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, var c, var d], Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } },
                            Expr.Variable rejected]
                        }]
                    } error
                }]
                || !IsWildcard(a) || !IsWildcard(b) || !IsWildcard(c) || !IsWildcard(d) || IsWildcard(bad) || rejected.Name != bad.Name
                || !Recur(
                    loop,
                    tail,
                    first,
                    second
                ) || !TryResolveOrdinaryCallTarget(map, out _)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool project;
            if (function.Clauses.Count == 3 && item is Erlang.Pattern.Variable element
                && DistinctBindings(
                    first,
                    second,
                    element,
                    tail
                ) && key.Name == element.Name
                && MatchesVariables(
                    map.Arguments,
                    second,
                    first,
                    element
                ))
            {
                project = false;
            }
            else if (function.Clauses.Count == 4 && item is Erlang.Pattern.Tuple
            {
                Items: [
                    Erlang.Pattern.Variable name, Erlang.Pattern.Variable value]
            }
                && DistinctBindings(
                    first,
                    second,
                    name,
                    value,
                    tail
                ) && key.Name == name.Name
                && MatchesVariables(
                    map.Arguments,
                    value,
                    first,
                    second
                )
                && function.Clauses[1] is
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var any], Tail: Erlang.Pattern.Variable cursor },
                    Erlang.Pattern.Variable saved, Erlang.Pattern.Variable extra], Body: Expr.Call skip
                }
                && IsWildcard(any) && DistinctBindings(cursor, saved, extra) && Recur(
                    skip,
                    cursor,
                    saved,
                    extra
                ))
            {
                project = true;
            }
            else
            {
                return false;
            }

            int next = project ? Label() : 0;
            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            if (project)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                owner.EmitTupleCheck(3, 2, next);
            }
            EmitFrameAllocation(project ? 4 : 3, 4);
            if (project)
            {
                SaveOutgoingX(0, 1);
            }
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            if (project)
            {
                SaveRequestField(3, 0, 0);
                owner.EmitTuplePart(3, 1, 0);
            }
            else
            {
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                owner.MoveToX0(XRegisterTag, 2);
                ReloadOutgoingY(1, 2);
            }
            var previous = EmitBranchCall(map, location);
            // The recursive call consumes the cursor and both captures. Reuse those
            // capture slots for the two fields that remain live after the call.
            ReloadOutgoingY(project ? 1 : 0, 3);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                YRegisterTag,
                project ? 0 : 1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(loop, previous);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            if (project)
            {
                Mark(next);
                EmitTailLocal(entry, 3, null);
            }
            owner.EmitMappingEnd(empty, invalid, error.SourceLine == 0 || error.SourceLine == location.Line
                ? null : CallLocation(error, location));

            return true;

            bool Recur(Expr.Call call, params Erlang.Pattern.Variable[] inputs) =>
                call is { Module: null, DynamicRemote: false } && call.Function == function.Name
                    && MatchesVariables(call.Arguments, inputs);
        }
    }
}
