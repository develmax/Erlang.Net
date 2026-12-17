using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RowPayload(
            Atom Tag,
            int Width,
            int Index,
            Erlang.Pattern Pattern,
            Erlang.Pattern.Variable? Extra,
            int ExtraIndex
        );

        private static RowPayload? ReadRowPayload(Erlang.Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } row)
                return null;

            int payload = -1;
            int extra = -1;
            for (int i = 1; i < row.Items.Count; i++)
            {
                if (row.Items[i] is Erlang.Pattern.Tuple)
                {
                    if (payload >= 0)
                        return null;

                    payload = i;
                }
                else if (row.Items[i] is not Erlang.Pattern.Variable field)
                    return null;
                else if (!IsWildcard(field))
                {
                    if (extra >= 0)
                        return null;

                    extra = i;
                }
            }

            return payload < 0 ? null : new(
                tag,
                row.Items.Count,
                payload,
                row.Items[payload],
                extra < 0 ? null : (Erlang.Pattern.Variable)row.Items[extra],
                extra
            );
        }

        private sealed record CapturedRowEdit(
            Atom Tag,
            int Width,
            int Field,
            int Changed,
            Expr.Fun Closure,
            Erlang.Pattern.Variable Input,
            Erlang.Pattern.Variable? Captured,
            int CapturedField,
            Expr.Call Call,
            Term? Seed
        );

        private CapturedRowEdit? ReadCapturedRowEdit(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } closure },
                    .., Expr.RecordUpdate { Value: Expr.Variable output } update]
                    } body
                }]
                || !TryReadPatternAlias(alias, out var whole, out var pattern) || output.Name != whole.Name
                || !DistinctBindings(whole, input, callback))
                return null;

            if (body.Items.Count == 2 && ReadEventRecord(pattern) is { Alias: null, Fields.Count: 2 } row
                && row.Tag.Name == update.Name && row.Count == update.Arity
                && update.Fields is [{ Index: var index, Value: Expr.Call { Arguments: [Expr.Variable fn, Expr.Variable data] } call }]
                && fn.Name == callback.Name && row.Fields.TryGetValue(data.Name, out int source) && source == index
                && TryResolveOrdinaryCallTarget(call, out _))
            {
                var (name, field) = row.Fields.Single(pair => pair.Value != index);
                var capture = new Erlang.Pattern.Variable(name);
                Erlang.Pattern.Variable[] scope = [whole, input, capture, new Erlang.Pattern.Variable(data.Name)];
                if (!DistinctBindings([.. scope, callback]) || !HasClosureInputs(
                    closure,
                    scope,
                    input,
                    capture
                ))
                    return null;

                return new(
                    row.Tag,
                    row.Count,
                    index,
                    index,
                    closure,
                    input,
                    capture,
                    field,
                    call,
                    null
                );
            }

            if (body.Items is not [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable state] },
                    Value: Expr.Call { Arguments: [Expr.Variable bound, var seed, Expr.Variable passed] } fold
                }, _]
                || ReadRowPayload(pattern) is not
                {
                    Extra: null, Pattern: Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable child] }
                } pair
                || pair.Tag.Name != update.Name || pair.Width != update.Arity
                || !DistinctBindings(
                    whole,
                    input,
                    callback,
                    key,
                    child,
                    value,
                    state
                )
                || !HasClosureInputs(closure, [whole, input, key, child], input)
                || callback.Name != bound.Name || child.Name != passed.Name || !TryFoldSourceConstant(seed, out var initial)
                || !TryResolveOrdinaryCallTarget(fold, out _) || update.Fields is not [
                { Index: var first, Value: Expr.Tuple replacement }, { Index: var second, Value: Expr.Variable changed }]
                || first != pair.Index || first >= second || !MatchesVariables(replacement.Items, key, value)
                || changed.Name != state.Name)
                return null;

            return new(
                pair.Tag,
                pair.Width,
                first,
                second,
                closure,
                input,
                null,
                -1,
                fold,
                initial
            );
        }

        private bool TryEmitCapturedRecordEdit(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || ReadCapturedRowEdit(function) is not { } plan)
                return false;

            var saved = variables;
            var order = entryCaptureOrder;
            try
            {
                variables = new Dictionary<string, int>();
                var sources = new Dictionary<string, int> { [plan.Input.Name] = 1 };
                entryCaptureOrder = new Dictionary<string, int> { [plan.Input.Name] = 0 };
                EmitDetailRecordTest(
                    0,
                    plan.Width,
                    plan.Tag,
                    failure
                );
                if (plan.Captured is { } extra)
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
                    owner.EmitClosureHeap(2, 2, 1);
                    SaveOutgoingX(0, 0);
                    owner.EmitTuplePart(0, plan.CapturedField, 0);
                    sources[extra.Name] = 0;
                    entryCaptureOrder = new Dictionary<string, int> { [plan.Input.Name] = 0, [extra.Name] = 1 };
                    EmitGeneralClosure(plan.Closure, heapChecked: true, captureRegisters: sources);
                    owner.EmitTuplePart(
                        0,
                        plan.Field,
                        1,
                        YRegisterTag
                    );
                    EmitBranchCall(plan.Call, location);
                    EmitOwnedRecordHeap(plan.Width + 1, 1);
                    EmitStackRecordUpdate(
                        plan.Width,
                        0,
                        true,
                        (plan.Field, XRegisterTag, 0, 0)
                    );
                    owner.EmitFrameReturn(1);

                    return true;
                }

                int bad = Label();
                owner.EmitTuplePart(0, plan.Field, 2);
                EmitTupleArityGuard(2, 2, failure);
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
                owner.EmitClosureHeap(1, 3, 1);
                SaveOutgoingX(0, 1);
                SaveRequestField(2, 0, 0);
                EmitGeneralClosure(plan.Closure, heapChecked: true, captureRegisters: sources);
                owner.EmitTuplePart(2, 1, 2);
                owner.EmitConstant(plan.Seed!, 1);
                EmitBranchCall(plan.Call, location);
                EmitTupleArityGuard(0, 2, bad);
                EmitOwnedRecordHeap(plan.Width + 1 + 3, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (XRegisterTag, 1));
                owner.EmitTuplePart(0, 1, 0);
                EmitStackRecordUpdate(
                    plan.Width,
                    1,
                    false,
                    (plan.Field, XRegisterTag, 1, TupleTypeBits),
                    (plan.Changed, XRegisterTag, 0, 0)
                );
                owner.EmitFrameReturn(2);
                Mark(bad);
                owner.Op(BadMatch, XRegisterTag, 0);

                return true;
            }
            finally
            {
                variables = saved;
                entryCaptureOrder = order;
            }
        }
    }
}
