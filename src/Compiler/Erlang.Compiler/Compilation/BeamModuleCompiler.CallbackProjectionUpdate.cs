using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A closed callback does not clobber X1 at make_fun3. Keep the
        // producer's X0 through the record check and exchange it with the
        // projection only after the access succeeds. The effect may throw,
        // so the update remains strictly after it.
        private bool TryEmitCallbackProjectionUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable input]
                            } producer
                        },
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.RecordAccess { Value: Expr.Variable source } projection,
                                    Expr.Variable value]
                        } effect,
                            Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [{ Value: Expr.Variable replacement } field]
                        } update]
                    }
                }]
                || !DistinctBindings(state, data, result) || source.Name != state.Name || target.Name != state.Name
                || input.Name != data.Name || replacement.Name != data.Name || value.Name != result.Name
                || projection.Name != update.Name || projection.Arity != update.Arity
                || projection.Index <= 0 || projection.Index >= update.Arity || field.Index <= 0 || field.Index >= update.Arity
                || !BindColumnCall(ref producer) || !BindColumnCall(ref effect) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var environment = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [state.Name] = Nil.Value,
                [data.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, environment).Count != 0)
            {
                return false;
            }

            int bad = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            EmitGeneralClosure(callback, heapChecked: true);
            var at = EmitBranchCall(producer, location);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                1,
                Term.A(projection.Name),
                projection.Arity
            );
            owner.EmitTuplePart(
                1,
                projection.Index,
                1,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(effect, at);
            EmitOwnedRecordHeap(update.Arity + 1, 0);
            EmitStackRecordUpdate(
                update.Arity,
                1,
                update.Arity < RecordUpdateArityLimit,
                (field.Index, YRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(2);
            Mark(bad);
            if (projection.SourceLine > 0 && projection.SourceLine != at.Line)
            {
                owner.EmitLine(new BeamSourceLocation(projection.PreprocessorFile ?? location.File, projection.SourceLine));
            }

            owner.Op(BadRecord, YRegisterTag, 1);

            return true;
        }
    }
}
