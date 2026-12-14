using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedMapReplies(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !owner.CoreMapCallsEnabled || function.Clauses.Count < 2)
                return false;

            var arms = new Dictionary<Atom, Action>();
            bool hasNested = false;
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable item] },
                    var caller, var input]
                    } || IsWildcard(item))
                    return false;

                if (input is Erlang.Pattern.Variable state && IndependentVariables([caller], item, state)
                    && clause.Body is Expr.Tuple { Items: [Expr.Literal tag, Expr.Literal marker, Expr.Call forward] }
                    && MatchesVariables(forward.Arguments, item, state) && TryResolveOrdinaryCallTarget(forward, out _))
                {
                    if (!arms.TryAdd(
                        key,
                        () =>
                    {
                        EmitFrameAllocation(5, 0);
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            1
                        );
                        owner.MoveToX0(XRegisterTag, 4);
                        EmitBranchCall(forward, location);
                        EmitOwnedRecordHeap(4, 1);
                        owner.EmitTupleHeader(XRegisterTag, 3);
                        owner.LiteralOperand(tag.Value);
                        owner.LiteralOperand(marker.Value);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitFrameReturn(0);
                    }
                    ))
                        return false;
                }
                else if (ReadIndexedMapReply(clause, item, failure) is { } plan && arms.TryAdd(key, plan))
                    hasNested = true;
                else
                    return false;
            }

            if (!hasNested)
                return false;

            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 4);
            var rows = arms.OrderBy(pair => pair.Key, MapKeyOrder).Select(pair => (pair.Key, Emit: pair.Value, Target: Label())).ToArray();
            EmitLiteralBranches(3, failure, rows.Select(row => ((Term)row.Key, row.Target)).ToArray());
            foreach (var row in rows.Reverse())
            {
                Mark(row.Target);
                row.Emit();
            }

            return true;
        }

        private Action? ReadIndexedMapReply(Clause clause, Erlang.Pattern.Variable item, int failure)
        {
            if (clause is not
                {
                    Patterns: [_, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable caller, var ignored] }, var head],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call { Arguments: [var prefix, Expr.Variable pid, var suffix] } start },
                    Expr.Match { Pattern: Erlang.Pattern.Variable answer, Value: Expr.Call apply },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable changed, Value: Expr.Map
                            {
                                Base: Expr.Variable table,
                                Fields: [
                                    {
                                        Exact: false, Key: Expr.Variable group, Value: Expr.Map
                                        {
                                            Base: Expr.Call
                                            {
                                                DynamicRemote: false, IsCoreMapDefault: true, Module: MapModuleNames.Module, Function: MapModuleNames.Get,
                                                Arguments: [Expr.Variable lookup, Expr.Variable parent, var fallback]
                                            },
                                            Fields: [{ Exact: false, Key: Expr.Variable added, Value: Expr.Variable recipient }]
                                        } child
                                    }]
                            }
                        } first,
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable byKey, Value: Expr.Map
                            {
                                Base: Expr.RecordAccess index,
                                Fields: [{ Exact: false, Key: Expr.Variable refKey, Value: Expr.Variable refValue }]
                            } indexed
                        } second,
                    Expr.Tuple
                        {
                            Items: [Expr.Literal reply, Expr.Tuple { Items: [Expr.Variable reference, Expr.Variable result] },
                        Expr.RecordUpdate
                            {
                                Value: Expr.Variable prior, Fields: [
                                { Value: Expr.Variable updated } a, { Value: Expr.Variable keys } b]
                            } update]
                        }]
                    }
                }
                || ReadEventRecord(head) is not { Alias: { } state } record || !record.Fields.TryGetValue(table.Name, out int position)
                || !DistinctBindings(
                    item,
                    caller,
                    token,
                    answer,
                    changed,
                    byKey,
                    state
                )
                || !IndependentVariables(
                    [ignored],
                    item,
                    caller,
                    token,
                    answer,
                    changed,
                    byKey,
                    state
                )
                || new[] { item, caller, token, answer, changed, byKey }.Any(v => record.Fields.ContainsKey(v.Name))
                || ignored is Erlang.Pattern.Variable name && record.Fields.ContainsKey(name.Name)
                || !TryFoldSourceConstant(prefix, out var p) || !TryFoldSourceConstant(suffix, out var s)
                || pid.Name != caller.Name || !TryResolveOrdinaryCallTarget(start, out _)
                    && !(start.Function == AutoImportNames.Monitor && owner.ResolvesErlangBif(start))
                || ReadCheckedMember(apply, record) is not { Arguments: [Expr.Variable selected, Expr.RecordAccess read] } method
                || selected.Name != item.Name || !ReadsCheckedMember(read, record) || method.Index >= read.Index
                || group.Name != item.Name || lookup.Name != item.Name || parent.Name != table.Name || !TryFoldSourceConstant(fallback, out var initial)
                || added.Name != token.Name || recipient.Name != caller.Name || !ReadsCheckedMember(index, record)
                || refKey.Name != token.Name || refValue.Name != item.Name || reference.Name != token.Name || result.Name != answer.Name
                || prior.Name != state.Name || update.Arity != record.Count || update.Name != record.Tag.Name || position >= index.Index
                || a.Index != position || b.Index != index.Index || updated.Name != changed.Name || keys.Name != byKey.Name)
                return null;

            return () =>
            {
                int missing = Label();
                int common = Label();
                int badIndex = Label();
                int badChild = Label();
                int badRoot = Label();
                EmitTupleArityGuard(1, 2, failure);
                EmitDetailRecordTest(
                    2,
                    record.Count,
                    record.Tag,
                    failure
                );
                EmitFrameAllocation(5, 4);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(2, 3);
                SaveRequestField(1, 0, 1);
                ReloadOutgoingY(1, 1);
                owner.EmitConstant(s, 2);
                owner.EmitConstant(p, 0);
                var at = EmitBranchCall(start, location);
                EmitSavedRecordField(3, method.Index, 1);
                EmitSavedRecordField(3, read.Index, 2);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(2, 3);
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.MoveToX0(XRegisterTag, 3);
                owner.EmitConstant(method.Method, 3);
                EmitPreparedApply(
                    apply,
                    2,
                    null,
                    at
                );
                EmitSavedRecordField(3, position, 1);
                EmitMapTypeTest(1, badRoot);
                EmitVariableMapProjection(
                    missing,
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    2
                );
                owner.Op(Jump, LabelTag, common);
                Mark(missing);
                owner.EmitConstant(initial, 2);
                Mark(common);
                EmitMapTypeTest(2, badChild);
                Put(
                    2,
                    0,
                    YRegisterTag,
                    1
                );
                Put(
                    1,
                    2,
                    XRegisterTag,
                    2
                );
                EmitSavedRecordField(3, index.Index, 2);
                EmitMapTypeTest(2, badIndex);
                Put(
                    2,
                    0,
                    YRegisterTag,
                    2
                );
                EmitOwnedRecordHeap(record.Count + 1 + 3 + 4, 3);
                EmitStackRecordUpdateTo(
                    record.Count,
                    3,
                    1,
                    false,
                    (a.Index, XRegisterTag, 1, MapTypeBits),
                    (b.Index, XRegisterTag, 2, MapTypeBits)
                );
                owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(reply.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(4);
                Mark(badIndex);
                EmitIndexedBadMap(2, 4, OperationLine(indexed, second));
                Mark(badChild);
                EmitIndexedBadMap(2, 4, OperationLine(child, first));
                Mark(badRoot);
                EmitIndexedBadMap(1, 4, default);
            };

            void Put(
                int map,
                int slot,
                int valueTag,
                int value
            )
            {
                EmitMapInstruction(
                    false,
                    0,
                    map,
                    3,
                    1,
                    destination: map
                );
                owner.Operand(YRegisterTag, slot);
                owner.Operand(valueTag, value);
            }

            BeamSourceLocation OperationLine(Expr.Map change, Expr.Match binding) =>
                change.FailureSourceLine > 0 ? new(change.FailureSourceFile ?? location.File, change.FailureSourceLine)
                    : binding.SourceLine > 0 ? new(binding.PreprocessorFile ?? location.File, binding.SourceLine) : location;
        }

        private void EmitIndexedBadMap(int register, int? frame, BeamSourceLocation at)
        {
            EmitBadMapTuple(register);
            owner.EmitLine(at);
            owner.Op(frame.HasValue ? TailExternalCallWithFrame : TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            if (frame.HasValue)
                owner.Operand(BeamWire.UnsignedTag, frame.Value);
        }
    }
}
