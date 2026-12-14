using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitFilteredColumnPair(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !function.IsRecursiveListMapper || !function.HasNilTerminatedMapperResult || function.Arity != 1
                || !entries.TryGetValue((function.Name, 1), out int entry)
                || function.RecursiveGenerator is not
                {
                    Items: [Expr.Tuple { Items: [Expr.Call transform, Expr.Call { Function: AutoImportNames.Hd, Arguments: [Expr.Call project] } head] }],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                        }
                    },
                        ComprehensionQualifier.Filter { Expression: Expr.Call first },
                        ComprehensionQualifier.Filter { Expression: Expr.Call second },
                        ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Binary
                        {
                            Operator: ErlangOperators.OrElse,
                            Left: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Call read, Right: Expr.Literal key },
                            Right: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Call retry, Right: Expr.Literal alternate }
                        }
                    }]
                }
                || !DistinctBindings(a, b) || !MatchesVariables(first.Arguments, a) || !MatchesVariables(second.Arguments, b)
                || !MatchesVariables(read.Arguments, a) || !MatchesVariables(retry.Arguments, a)
                || !MatchesVariables(transform.Arguments, b) || !MatchesVariables(project.Arguments, b) || !owner.ResolvesErlangBif(head)
                || !new[] { first, second, read, retry, transform, project }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || first.Module is null or ErlangModuleNames.Module || second.Module is null or ErlangModuleNames.Module)
                return false;

            int again = Label();
            int filter = Label();
            int forward = Label();
            int badSecond = Label();
            int skip = Label();
            int badFirst = Label();
            int mismatch = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, mismatch);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(0, 2);
            SaveRequestField(1, 0, 1);
            SaveRequestField(1, 1, 0);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(first, location);
            var yes = Term.A(ErlangBooleanAtoms.True);
            var no = Term.A(ErlangBooleanAtoms.False);
            EmitTagPair(
                0,
                yes,
                again,
                no,
                skip,
                badFirst
            );
            Mark(again);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(second, at);
            EmitTagPair(
                0,
                yes,
                filter,
                no,
                skip,
                badSecond
            );
            Mark(filter);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(read, at);
            owner.Op(ExactNotEqualTest, LabelTag, forward);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            EmitBranchCall(retry, at);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(alternate.Value);
            Mark(forward);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(transform, location);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            ClearDetailSlots(0);
            at = EmitBranchCall(project, at);
            owner.EmitCallLine(head, at);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            if (location != CallLocation(head, at))
                owner.EmitLine(location);

            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (YRegisterTag, 1));
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Reject(badSecond, second);
            Mark(skip);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(entry, 1, 3);
            Reject(badFirst, first);
            Mark(mismatch);
            EmitTailLocal(entry, 1, null);
            EmitRecursiveListMappingEnd(function, empty);

            return true;

            void Reject(int label, Expr.Call call)
            {
                Mark(label);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitProtectedPair(AtomTag, owner.Intern(ComprehensionErrorReasons.BadFilter));
                owner.EmitLine(CallLocation(call, location));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 3);
            }
        }

        private bool TryEmitReusedProjectionSource(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call produce },
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call { Arguments: [Expr.Call mapper] } consume },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call following }, Expr.Tuple result]
                    }
                }]
                || !DistinctBindings(
                    input,
                    source,
                    first,
                    second
                ) || !MatchesVariables(produce.Arguments, input)
                || !MatchesVariables(mapper.Arguments, source) || !MatchesVariables(following.Arguments, source) || !MatchesVariables(result.Items, first, second)
                || !new[] { produce, mapper, consume, following }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(produce, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(mapper, at);
            at = EmitBranchCall(consume, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(following, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
