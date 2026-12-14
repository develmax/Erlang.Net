using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSiblingFieldCalls(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    { Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable argument], Body: var body }]
                || ReadEventRecord(pattern) is not { } record || IsWildcard(argument)
                || record.Fields.ContainsKey(argument.Name) || record.Alias?.Name == argument.Name)
            {
                return false;
            }

            if (body is Expr.Binary
                {
                    Operator: ErlangOperators.OrElse or ErlangOperators.AndAlso, Left: Expr.Call test, Right: Expr.Call next
                } condition
                && ReadField(ref test, out int checkedField) && ReadField(ref next, out int pendingField)
                && checkedField != pendingField)
            {
                // The second field is the only projection spanning the
                // call. It and the common argument occupy separate slots.
                EmitDetailRecordTest(
                    0,
                    record.Count,
                    record.Tag,
                    failure
                );
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(1, 1);
                owner.EmitTuplePart(0, checkedField, 1);
                SaveRequestField(0, pendingField, 0);
                owner.MoveToX0(XRegisterTag, 1);
                ReloadOutgoingY(1, 1);
                var at = EmitBranchCall(test, location);
                int done = Label();
                int evaluate = Label();
                int invalid = Label();
                bool disjunction = condition.Operator == ErlangOperators.OrElse;
                EmitLiteralBranches(
                    0,
                    invalid,
                    (Term.A(ErlangBooleanAtoms.True), disjunction ? done : evaluate),
                    (Term.A(ErlangBooleanAtoms.False), disjunction ? evaluate : done)
                );
                Mark(done);
                owner.EmitFrameReturn(2);
                Mark(evaluate);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new EntryCall(
                    next,
                    next.Module,
                    [],
                    []
                ), at, 2);
                Mark(invalid);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(Term.A(ErlangErrorReasons.BadArgument), 0);
                int line = condition.PreprocessorLine > 0 ? condition.PreprocessorLine : condition.SourceLine;
                var badAt = line <= 0 ? at : new BeamSourceLocation(condition.PreprocessorFile ?? at.File, line);
                if (badAt != (next.Module is null ? at : CallLocation(next, at)))
                {
                    owner.EmitLine(badAt);
                }

                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 2);

                return true;
            }

            if (body is not Expr.RecordUpdate
                {
                    Value: Expr.Variable source,
                    Fields: [{ Value: Expr.Call first } left, { Value: Expr.Call second } right]
                } update
                || record.Alias?.Name != source.Name || update.Name != record.Tag.Name || update.Arity != record.Count
                || update.Arity >= RecordUpdateArityLimit || left.Index < 1 || left.Index >= right.Index || right.Index >= update.Arity
                || !ReadField(ref first, out int leading) || !ReadField(ref second, out int trailing) || leading == trailing)
            {
                return false;
            }

            // A record update needs the original tuple after both calls.
            // Delay projection until its use. Move the last shared input
            // out of Y0 before reusing that slot for the first result.
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                failure
            );
            EmitBranchFrame(2, 0);
            owner.EmitTuplePart(0, leading, 0);
            var start = EmitBranchCall(first, location);
            EmitSavedRecordField(1, trailing, 1);
            ReloadOutgoingY(0, 2);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBranchCall(second, start);
            EmitOwnedRecordHeap(record.Count + 1, 1);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                1,
                0,
                [(left.Index, YRegisterTag, 0, null), (right.Index, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(2);

            return true;

            bool ReadField(ref Expr.Call call, out int index)
            {
                index = -1;

                return call.Arguments is [Expr.Variable member, Expr.Variable shared]
                    && shared.Name == argument.Name && record.Fields.TryGetValue(member.Name, out index)
                    && BindActionCall(ref call);
            }
        }
    }
}
