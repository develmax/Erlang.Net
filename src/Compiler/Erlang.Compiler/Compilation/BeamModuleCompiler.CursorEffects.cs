using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorFailure(Expr.Call Raise, Term Outer, Term Reason);

        private CursorFailure? ReadCursorFailure(Expr body, Erlang.Pattern.Variable current, Erlang.Pattern.Variable acc)
        {
            if (body is not Expr.Call
                {
                    Arguments: [Expr.Tuple
                    {
                        Items: [var outer, Expr.Tuple
                        {
                            Items: [
                    var key, Expr.Variable value, Expr.Variable list]
                        }]
                    }]
                } call
                || value.Name != current.Name || list.Name != acc.Name || !TryFoldSourceConstant(outer, out var tag)
                || !TryFoldSourceConstant(key, out var reason) || ReadStackFreeThrow(call) is not { } raise)
                return null;

            return new(raise, tag, reason);
        }

        private bool TryEmitCheckedCursorEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable extra,
                        Erlang.Pattern.Variable before, Erlang.Pattern.Variable acc],
                        Body: Expr.Case
                        {
                            Value: Expr.Call probe, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal done], Body: Expr.Sequence
                                {
                                    Items: [
                            var terminal, Expr.Tuple { Items: [var success, Expr.Call finish] }]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Sequence { Items: [var repeated, var failure] } },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable current], Body: Expr.Sequence
                                {
                                    Items: [
                            var start, Expr.Case
                                    {
                                        Value: Expr.Call read, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: var absent },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Variable row], Body: Expr.Sequence
                                            {
                                                Items: [
                                    var ready, Expr.Call
                                                {
                                                    Arguments: [Expr.Variable parent, Expr.Variable argument, Expr.Variable next,
                                        Expr.List { Items: [Expr.Tuple item], Tail: Expr.Variable prior }]
                                                } recurse]
                                            }
                                        }]
                                    }]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(
                    source,
                    extra,
                    before,
                    acc,
                    current,
                    row
                ) || same.Name != before.Name
                || !MatchesVariables(probe.Arguments, source, before) || !MatchesVariables(finish.Arguments, acc)
                || !MatchesVariables(
                    read.Arguments,
                    source,
                    current,
                    extra
                ) || !MatchesVariables(item.Items, current, row)
                || parent.Name != source.Name || argument.Name != extra.Name || next.Name != current.Name || prior.Name != acc.Name
                || !TryFoldSourceConstant(success, out var result) || !new[] { probe, finish, read, recurse }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || ReadContextualEffect(terminal) is not { } end || ReadContextualEffect(repeated, before, before) is not { } duplicate
                || ReadContextualEffect(start, current) is not { } begin || ReadContextualEffect(ready, row) is not { } process
                || ReadCursorFailure(failure, before, acc) is not { } cycle || ReadCursorFailure(absent, current, acc) is not { } invalid)
                return false;

            int check = Label();
            int more = Label();
            int valid = Label();
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 1);
            for (int i = 3; i >= 0; i--)
                SaveOutgoingX(i, 4 - i);

            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(probe, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, check);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(done.Value);
            PrepareContextualEffect(end);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            var stopped = EmitBranchCall(end.Call, at);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(finish, stopped);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchPair(result);
            owner.EmitFrameReturn(0);

            Mark(check);
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            EmitOwnedRecordHeap(duplicate.Words, 0);
            PrepareContextualEffect(duplicate, (YRegisterTag, 2), (YRegisterTag, 2));
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 2);
            Fail(cycle, 2, EmitBranchCall(duplicate.Call, at));

            Mark(more);
            EmitOwnedRecordHeap(begin.Words, 0);
            PrepareContextualEffect(begin, (YRegisterTag, 0));
            ClearDetailSlots(2);
            at = EmitBranchCall(begin.Call, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(read, at);
            SaveOutgoingX(0, 2);
            owner.Op(ExactEqualTest, LabelTag, valid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(missing.Value);
            Fail(invalid, 5, at);

            Mark(valid);
            EmitOwnedRecordHeap(process.Words, 0);
            PrepareContextualEffect(process, (YRegisterTag, 2));
            at = EmitBranchCall(process.Call, at);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (YRegisterTag, 2));
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 0);
            EmitProtectedProjectionTail(recurse, 5, at);

            return true;

            void Fail(CursorFailure error, int frame, BeamSourceLocation previous)
            {
                EmitOwnedRecordHeap(7, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(error.Reason);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(error.Outer);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitProtectedProjectionTail(error.Raise, frame, previous);
            }
        }
    }
}
