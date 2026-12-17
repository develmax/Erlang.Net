using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMonitoredRecordCall(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom request }, Erlang.Pattern.Variable payload] },
                    Erlang.Pattern.Variable caller, var pattern], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable arguments, Erlang.Pattern.Variable config] },
                            Value: Expr.Call decode
                        },
                    Expr.Case
                        {
                            Value: Expr.Call verify, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom yes }, Erlang.Pattern.Variable valid] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: MapPattern fields, Value: Expr.Variable supplied } project,
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable id, Value: Expr.Call
                                        {
                                            Arguments: [Expr.Fun
                                            {
                                                SelfName: null, Clauses: [
                                                {
                                                    Guard: null, Patterns: [], Body: Expr.Call
                                                    {
                                                        DynamicRemote: false, Arguments: [
                                        Expr.Call
                                                        {
                                                            DynamicRemote: false, Arguments: [Expr.Variable captured, Expr.Call
                                                            {
                                                                DynamicRemote: false, Arguments: [Expr.Variable source, Expr.Variable key]
                                                            }, Expr.Variable same]
                                                        }]
                                                    }
                                                }]
                                            } closure]
                                        } launch
                                    },
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable saved, Value: Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable prior,
                                            Fields: [
                                            {
                                                Value: Expr.Map
                                                {
                                                    Base: Expr.Variable baseMap, Fields: [
                                                        { Exact: false, Key: Expr.Variable entry, Value: Expr.Variable value }]
                                                } map
                                            } add]
                                        } update
                                    },
                                Expr.Tuple
                                    {
                                        Items: [Expr.Literal success, Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable modified,
                                            Fields: [{ Value: var fresh } write]
                                        } replace]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }], Body: Expr.Case
                                {
                                    Value: Expr.Call { Function: AutoImportNames.MapSize, Arguments: [Expr.Variable tested] } size,
                                    Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer empty }], Body: Expr.Call { Arguments: [] } terminate },
                                    {
                                        Guard: null, Patterns: [var ignored], Body: Expr.Tuple
                                        {
                                            Items: [var tag, var reason, Expr.RecordUpdate
                                            {
                                                Value: Expr.Variable original,
                                                Fields: [{ Value: var changed } assign]
                                            } rejected, var delay]
                                        }
                                    }]
                                }
                            }]
                        }]
                    }
                    }]
                || ReadEventRecord(pattern) is not { Alias: { } state } record || !record.Fields.TryGetValue(baseMap.Name, out int index)
                || !IsWildcard(ignored) || !owner.ResolvesErlangBif(size) || !TryResolveOrdinaryCallTarget(terminate, out _, allowControlTransfer: true)
                || !MatchesVariables(decode.Arguments, payload) || !HasOrdinaryClosedTryTarget(decode) || !HasFixedTupleCallResult(decode, 2)
                || !MatchesVariables(
                    verify.Arguments,
                    config,
                    payload,
                    state
                ) || !HasOrdinaryClosedTryTarget(verify)
                || verify.Module is not null || !localFunctions.TryGetValue((verify.Function, 3), out var validator)
                || owner.IsDeclaredNative((verify.Function, 3)) || ReadContextComparison(validator) is not { } comparison
                || !comparison.Accepted.Equals(yes) || !comparison.Rejected.Equals(no) || !comparison.Record.Equals(record.Tag)
                || comparison.Arity != record.Count || !TryResolveOrdinaryCallTarget(launch, out _)
                || payload.Name != supplied.Name || key.Name != same.Name || captured.Name != arguments.Name
                || source.Name == key.Name || ReadAtomMapFields(fields) is not { Length: 2 } projections
                || !projections.Select(field => field.Variable.Name).ToHashSet(StringComparer.Ordinal).SetEquals([source.Name, key.Name])
                || !DistinctBindings([state, payload, caller, arguments, config, valid, id, saved, .. projections.Select(pair => pair.Variable)])
                || new[] { payload, caller, arguments, config, valid, id, saved }.Concat(projections.Select(field => field.Variable))
                    .Any(variable => record.Fields.ContainsKey(variable.Name))
                || add.Index != index || id.Name != entry.Name || caller.Name != value.Name || prior.Name != valid.Name || modified.Name != saved.Name
                || tested.Name != baseMap.Name || original.Name != state.Name || new[] { update, replace, rejected }
                    .Any(change => change.Name != record.Tag.Name || change.Arity != record.Count || change.Fields[0].Index <= 0
                        || change.Fields[0].Index >= record.Count)
                || !TryFoldSourceConstant(fresh, out var scheduled) || !TryFoldSourceConstant(changed, out var timeout)
                || !TryFoldSourceConstant(tag, out var reply) || !TryFoldSourceConstant(reason, out var error)
                || !TryFoldSourceConstant(delay, out var interval))
                return false;

            int badMatch = Label();
            int badMap = Label();
            int decline = Label();
            int respond = Label();
            EmitDetailRecordTest(
                0,
                2,
                request,
                failure
            );
            EmitDetailRecordTest(
                2,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(3, 6);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(1, 5);
            SaveRequestField(0, 1, 3);
            ReloadOutgoingY(3, 0);
            var at = EmitBranchCall(decode, location);
            SaveRequestField(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 2);
            at = EmitBranchCall(verify, at);
            owner.Op(GetTupleElement, YRegisterTag, 4);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 0);
            owner.Op(IsTuple, LabelTag, decline);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(IsMap, LabelTag, badMatch);
            owner.Operand(YRegisterTag, 3);
            EmitKnownMapFields(
                YRegisterTag,
                3,
                badMatch,
                projections.Select(pair =>
                (pair.Key, XRegisterTag, pair.Variable.Name == key.Name ? 1 : 0)).ToArray()
            );
            owner.EmitClosureAllocation(3, 2, 1);
            EmitProjectedEnvironment(closure, [(arguments.Name, YRegisterTag, 2), (key.Name, XRegisterTag, 1), (source.Name, XRegisterTag, 0)]);
            ClearDetailSlots(2, 3, 4);
            var started = EmitBranchCall(launch, at);
            owner.Op(IsMap, LabelTag, badMap);
            owner.Operand(YRegisterTag, 1);
            EmitMapInstruction(
                false,
                0,
                1,
                1,
                1,
                sourceTag: YRegisterTag
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 5);
            EmitOwnedRecordHeap(2 * (record.Count + 1) + 3, 1);
            EmitSavedRecordField(0, 1, 1);
            // Force a fresh copy before the second update. The intermediate
            // tuple has no other use, even if the map association was a no-op.
            EmitSingleRecordWrite(
                record.Count,
                index,
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                RecordCopyHint,
                () => owner.EmitTypedRegister(0, MapTypeBits)
            );
            EmitSingleRecordWrite(
                record.Count,
                write.Index,
                XRegisterTag,
                0,
                XRegisterTag,
                0,
                UniqueRecordUpdateHint,
                () => owner.LiteralOperand(scheduled)
            );
            EmitMatchPair(success.Value);
            owner.EmitFrameReturn(6);
            Mark(badMap);
            EmitBadMapTuple(1, YRegisterTag);
            owner.EmitLine(map.FailureSourceLine != 0 ? new(map.FailureSourceFile ?? location.File, map.FailureSourceLine)
                : update.FailureSourceLine != 0 ? new(update.FailureSourceFile ?? location.File, update.FailureSourceLine) : started);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 6);
            Mark(decline);
            owner.EmitCallLine(size, at);
            EmitMapCardinality(
                YRegisterTag,
                1,
                0,
                0,
                0,
                false
            );
            TestMapCardinality(0, empty, respond);
            EmitProtectedProjectionTail(terminate, 6, CallLocation(size, at));
            Mark(respond);
            EmitOwnedRecordHeap(record.Count + 1 + 5, 0);
            EmitSingleRecordWrite(
                record.Count,
                assign.Index,
                YRegisterTag,
                4,
                XRegisterTag,
                0,
                record.Count < RecordUpdateArityLimit ? ReuseRecordUpdateHint : RecordCopyHint,
                () => owner.LiteralOperand(timeout)
            );
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(reply);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(interval);
            owner.EmitFrameReturn(6);
            Mark(badMatch);
            owner.EmitLine(project.SourceLine == 0 ? at : new(project.PreprocessorFile ?? location.File, project.SourceLine));
            owner.Op(BadMatch, YRegisterTag, 3);

            return true;
        }

        private bool TryEmitSharedConvertedArgument(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable raw],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Call
                            {
                                Arguments: [Expr.Variable first,
                        Expr.Call { Arguments: [Expr.Variable source, Expr.Variable shared] } convert,
                        Expr.Variable same]
                            } worker]
                        } finish
                    }]
                || !DistinctBindings(input, mode, raw) || first.Name != input.Name || raw.Name != source.Name
                || mode.Name != shared.Name || same.Name != mode.Name || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(worker, out _) || !TryResolveOrdinaryCallTarget(finish, out _, allowControlTransfer: true))
                return false;

            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(worker, at);
            EmitProtectedProjectionTail(finish, 0, at);

            return true;
        }
    }
}
