using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful take returns a pair, with a map in its second field.
        // The nested map lookup is common to both clauses. Its failure belongs
        // to case_end. A failed guard, including badmap from map_size, must
        // instead re-enter the unguarded clause with the extracted value.
        private bool TryEmitIndexedMapTake(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !owner.CoreMapCallsEnabled || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable state],
                        Body: Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.Take, DynamicRemote: false,
                                Arguments: [Expr.Variable request, Expr.RecordAccess { Value: Expr.Variable original } input]
                            } take, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable rest] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call effect,
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                                        {
                                            Value: Expr.Match
                                            {
                                                Pattern: Erlang.Pattern.Variable table,
                                                Value: Expr.RecordAccess { Value: Expr.Variable alias } source
                                            },
                                            Clauses: [
                                            {
                                                Guard: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Call
                                                    {
                                                        Function: AutoImportNames.MapSize, Arguments: [Expr.Variable measured]
                                                    } size,
                                                    Right: Expr.Literal { Value: Integer count }
                                                }, Patterns: [
                                            MapPattern { Fields: [{ Key: Expr.Variable a, Value: Erlang.Pattern.Variable first }] }],
                                                Body: Expr.Call
                                                {
                                                    Module: MapModuleNames.Module, Function: MapModuleNames.Remove,
                                                    DynamicRemote: false
                                                } remove
                                            },
                                            {
                                                Guard: null, Patterns: [MapPattern
                                                {
                                                    Fields: [
                                                    { Key: Expr.Variable b, Value: Erlang.Pattern.Variable second }]
                                                }],
                                                Body: Expr.Map
                                                {
                                                    Base: Expr.Variable baseMap, Fields: [
                                                        {
                                                            Exact: false, Key: Expr.Variable index,
                                                            Value: Expr.Call
                                                            {
                                                                Module: MapModuleNames.Module, Function: MapModuleNames.Remove,
                                                                DynamicRemote: false
                                                            } reduce
                                                        }]
                                                }
                                            }]
                                        } choice
                                    },
                                Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable before, Fields: [
                                        { Value: Expr.Variable changed } main, { Value: Expr.Variable retained } lookup]
                                    } update]
                                }
                            },
                            { Guard: null, Patterns: [var skip], Body: Expr.Variable same }]
                        }
                    }]
                || !DistinctBindings(
                    key,
                    state,
                    id,
                    rest,
                    table,
                    result,
                    first
                )
                || !DistinctBindings(
                    key,
                    state,
                    id,
                    rest,
                    table,
                    result,
                    second
                )
                || key.Name != request.Name || state.Name != original.Name || !MatchesVariables(effect.Arguments, key)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !owner.ResolvesErlangBif(size) || first.Name != measured.Name
                || state.Name != alias.Name || !MatchesVariables(remove.Arguments, id, table) || !MatchesVariables(reduce.Arguments, key, second)
                || id.Name != a.Name || id.Name != b.Name || baseMap.Name != table.Name || index.Name != id.Name
                || before.Name != state.Name || changed.Name != result.Name || retained.Name != rest.Name || !IsWildcard(skip)
                || same.Name != state.Name || source.Name != input.Name || update.Name != input.Name
                || source.Arity != input.Arity || update.Arity != input.Arity || source.Index < 1 || source.Index >= input.Index
                || input.Index >= input.Arity || main.Index != source.Index || lookup.Index != input.Index)
                return false;

            int bad = Label();
            int unchanged = Label();
            int missing = Label();
            int nested = Label();
            int merge = Label();
            EmitDetailRecordTest(
                1,
                input.Arity,
                Term.A(input.Name),
                bad
            );
            EmitFrameAllocation(2, 5);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.EmitTuplePart(1, input.Index, 1);
            var at = EmitBranchCall(take, location);
            SaveOutgoingX(0, 2);
            owner.Op(IsTuple, LabelTag, unchanged);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            SaveRequestField(0, 1, 1);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(effect, at);
            EmitStackProjection(3, source.Index, 0);
            owner.Op(IsMap, LabelTag, missing);
            owner.Operand(YRegisterTag, 0);
            EmitStackProjection(2, 0, 2);
            EmitVariableMapProjection(
                missing,
                YRegisterTag,
                0,
                YRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitMapCardinality(
                XRegisterTag,
                0,
                1,
                1,
                nested,
                false
            );
            TestMapCardinality(1, count, nested);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            ClearDetailSlots(0, 2, 4);
            EmitBranchCall(remove, at);
            owner.Op(Jump, LabelTag, merge);
            Mark(nested);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(4, 0);
            ClearDetailSlots(4);
            EmitBranchCall(reduce, at);
            EmitSavedMapPut(0, 2);
            Mark(merge);
            EmitOwnedRecordHeap(input.Arity + 1, 1);
            EmitStackRecordUpdate(
                input.Arity,
                3,
                false,
                (main.Index, XRegisterTag, 0, MapTypeBits),
                (lookup.Index, YRegisterTag, 1, MapTypeBits)
            );
            owner.EmitFrameReturn(5);
            Mark(unchanged);
            ReloadOutgoingY(3, 0);
            owner.EmitFrameReturn(5);
            Mark(missing);
            if (CaseSourceLocation(choice) is { } line)
                owner.EmitLine(line);

            owner.Op(CaseEnd, YRegisterTag, 0);
            Mark(bad);
            owner.EmitLine(input.SourceLine == 0 ? CallLocation(take, location) : new(input.PreprocessorFile ?? location.File, input.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private void EmitStackProjection(int source, int field, int destination)
        {
            owner.Op(GetTupleElement, YRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(YRegisterTag, destination);
        }
    }
}
