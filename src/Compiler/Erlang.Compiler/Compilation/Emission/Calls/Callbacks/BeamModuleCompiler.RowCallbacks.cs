using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedRowCallback(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not { SelfName: null } closure || !CanUseEntryTypeFacts()
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return (closure.CaptureCount, function.Arity) switch
            {
                (0, 2) when closure.GuardFailure is null => TryEmitIndexedRowValue(function, failure),
                (1, 2) when closure.GuardFailure is not null => TryEmitSharedListFieldTest(function),
                (2, 3) when closure.GuardFailure is not null => TryEmitProjectedRowEffects(function),
                _ => false
            };
        }

        private bool TryEmitSharedListFieldTest(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable target],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable passed, var template, Expr.List { Items: [Expr.Variable value], Tail: null }]
                    } call
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple other, Erlang.Pattern.Variable], Body: var fallback
                } empty]
                || !TryReadPatternAlias(alias, out var whole, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || tuple.Items.Count != other.Items.Count || !DistinctBindings(whole, target)
                || whole.Name != value.Name || target.Name != passed.Name
                || !TryFoldSourceConstant(template, out var prefix) || !TryFoldSourceConstant(fallback, out var result)
                || !TryResolveOrdinaryCallTarget(call, out _))
                return false;

            int field = -1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail }
                    && IsWildcard(head) && IsWildcard(tail) && ReadClosedListPattern(other.Items[i]) is Nil && field < 0)
                    field = i;
            }

            if (field < 0 || !IndependentVariables(tuple.Items.Where((_, i) => i != field), whole, target)
                || !IndependentVariables(other.Items.Where((_, i) => i != field), (Erlang.Pattern.Variable)empty.Patterns[1]))
                return false;

            int next = Label();
            int reject = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, reject);
            owner.EmitTuplePart(0, field, 2);
            owner.EmitNonemptyList(2, next);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitConstant(prefix, 1);
            EmitPreparedTail(call, location);
            Mark(next);
            EmitProjectionTest(IsNil, 2, reject);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(reject);
            EmitClosureFailureCall(1);

            return true;
        }

        private bool TryEmitIndexedRowValue(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable map],
                    Body: Expr.Map
                    {
                        Base: Expr.Variable source,
                        Fields: [{ Key: Expr.Variable key, Value: Expr.Tuple value, Exact: false }]
                    } update
                }]
                || ReadEventRecord(pattern) is not { Alias: null } row || map.Name != source.Name || IsWildcard(map)
                || row.Fields.ContainsKey(map.Name) || !row.Fields.TryGetValue(key.Name, out int index)
                || value.Items.Count == 0 || value.Items.Count + 2 >= FirstReservedXRegister)
                return false;

            var fields = new List<int>();
            foreach (var item in value.Items)
            {
                if (item is not Expr.Variable variable || !row.Fields.TryGetValue(variable.Name, out int field)
                    || field >= index || fields.Count > 0 && fields[^1] >= field)
                    return false;

                fields.Add(field);
            }

            int invalid = Label();
            EmitDetailRecordTest(
                0,
                row.Count,
                row.Tag,
                failure
            );
            EmitMapTypeTest(1, invalid);
            EmitOwnedRecordHeap(fields.Count + 1, 2);
            for (int i = 0; i < fields.Count; i++)
                owner.EmitTuplePart(0, fields[i], 2 + i);

            owner.EmitTuplePart(0, index, 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 2);
            for (int i = 0; i < fields.Count; i++)
                owner.Operand(XRegisterTag, 2 + i);

            EmitMapInstruction(
                false,
                0,
                1,
                3,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(invalid);
            EmitBadMapTuple(1);
            if (update.FailureSourceLine > 0)
            {
                var at = new BeamSourceLocation(update.FailureSourceFile ?? location.File, update.FailureSourceLine);
                if (at != location)
                    owner.EmitLine(at);
            }

            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));

            return true;
        }

        private bool TryEmitProjectedRowEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable target, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Variable destination, var template, Expr.List { Tail: null } values] } effect,
                        Expr.Call
                        {
                            Arguments: [Expr.Variable again, Expr.Call { Arguments: [Expr.Variable field, Expr.Variable saved] } compute]
                        } finish]
                    }
                }]
                || !DistinctBindings(target, state) || target.Name != destination.Name || target.Name != again.Name
                || state.Name != saved.Name || ReadEventRecord(pattern) is not { Alias: null } row
                || row.Fields.ContainsKey(target.Name) || row.Fields.ContainsKey(state.Name)
                || !row.Fields.TryGetValue(field.Name, out int persisted)
                || values.Items.Count < 2 || values.Items.Count + 1 >= FirstReservedXRegister
                || !TryFoldSourceConstant(template, out var prefix) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(compute, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
                return false;

            var inputs = new List<int>();
            foreach (var item in values.Items)
            {
                if (item is not Expr.Variable variable || !row.Fields.TryGetValue(variable.Name, out int part)
                    || part >= persisted || inputs.Count > 0 && inputs[^1] >= part)
                    return false;

                inputs.Add(part);
            }

            int reject = Label();
            EmitDetailRecordTest(
                0,
                row.Count,
                row.Tag,
                reject
            );
            EmitFrameAllocation(3, 3, ConsHeapWords * inputs.Count);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            for (int i = 0; i < inputs.Count; i++)
                owner.EmitTuplePart(0, inputs[i], 1 + i);

            SaveRequestField(0, persisted, 0);
            for (int i = inputs.Count; i > 0; i--)
                EmitFormatCons(
                    XRegisterTag,
                    i,
                    i == inputs.Count ? null : XRegisterTag,
                    0,
                    i == 1 ? 2 : 0
                );

            owner.EmitConstant(prefix, 1);
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(effect, location);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(compute, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(finish, 1, at);
            Mark(reject);
            EmitClosureFailureCall(1);

            return true;
        }
    }
}
