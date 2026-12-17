using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedMapTransition(
            Atom Key,
            Atom Accepted,
            Atom Rejected,
            Atom Record,
            int Arity,
            int Compare,
            int Measure,
            Integer Expected,
            Expr.Call Effect,
            Term Required
        );

        private CheckedMapTransition? ReadCheckedMapTransition(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !owner.CoreMapCallsEnabled || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [MapPattern left, var first], Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Literal { Value: Atom accepted }, Expr.Variable same]
                    }
                },
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Call
                        {
                            Function: AutoImportNames.MapSize, Arguments: [Expr.Variable measured]
                        } size,
                        Right: Expr.Literal { Value: Integer expected }
                    }, Patterns: [MapPattern right, var second],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Literal required, Value: Expr.Call effect },
                            Expr.Tuple
                        {
                            Items: [Expr.Literal result, Expr.RecordUpdate
                            {
                                Value: Expr.Variable previous,
                                Fields: [{ Value: Expr.Variable value } field]
                            } update]
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [MapPattern { Fields.Count: 0 }, var fallback],
                    Body: Expr.Literal { Value: Atom rejected }
                }]
                || ReadAtomMapFields(left) is not [{ Key: var key, Variable: var compared }]
                || ReadAtomMapFields(right) is not [{ Key: var other, Variable: var replacement }]
                || !key.Equals(other) || !owner.ResolvesErlangBif(size) || !accepted.Equals(result.Value)
                || ReadEventRecord(first) is not { Alias: { } original } a || original.Name != same.Name
                || !a.Fields.TryGetValue(compared.Name, out int checkIndex)
                || ReadEventRecord(second) is not { Alias: { } state } b || state.Name != previous.Name
                || !b.Fields.TryGetValue(measured.Name, out int sizeIndex)
                || !DistinctBindings(replacement, state) || b.Fields.ContainsKey(replacement.Name)
                || ReadEventRecord(fallback) is not { } c || !a.Tag.Equals(b.Tag) || !a.Tag.Equals(c.Tag)
                || a.Count != b.Count || b.Count != c.Count || update.Arity != a.Count || update.Name != a.Tag.Name
                || field.Index != checkIndex || value.Name != replacement.Name || !MatchesVariables(effect.Arguments, replacement)
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || !HasProvenRecordInput(
                    function,
                    1,
                    a.Tag.Name,
                    a.Count
                )
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) =>
                    call.Arguments[0] is Expr.Variable source && caller.Clauses.Any(row =>
                        HasUnshadowedInvocation(row, call) && row.Patterns.Any(pattern =>
                            pattern is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out var shape)
                            && bound.Name == source.Name && shape is MapPattern))
                ))
            {
                return null;
            }

            return new(
                key,
                accepted,
                rejected,
                a.Tag,
                a.Count,
                checkIndex,
                sizeIndex,
                expected,
                effect with { Module = module },
                required.Value
            );
        }

        private bool TryEmitCheckedMapTransition(FunctionDefinition function)
        {
            if (recursiveClosure is not null || ReadCheckedMapTransition(function) is not { } plan)
            {
                return false;
            }

            // Both arms fetch the same key. Keep the input pair intact until
            // the first equality succeeds or the second guard needs a call.
            int guard = Label();
            int reject = Label();
            int bad = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                reject,
                (plan.Key, XRegisterTag, 0)
            );
            owner.EmitTuplePart(1, plan.Compare, 2);
            owner.Op(ExactEqualTest, LabelTag, guard);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.Accepted.Name)), (XRegisterTag, 1));
            owner.instructions.WriteByte(Return);
            Mark(guard);
            owner.EmitTuplePart(1, plan.Measure, 2);
            EmitMapCardinality(
                XRegisterTag,
                2,
                2,
                3,
                reject,
                false
            );
            TestMapCardinality(2, plan.Expected, reject);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            EmitBranchCall(plan.Effect, location);
            owner.Op(ExactEqualTest, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Required);
            owner.Op(TestHeap, BeamWire.UnsignedTag, plan.Arity + 1 + 3);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitSingleRecordWrite(
                plan.Arity,
                plan.Compare,
                YRegisterTag,
                1,
                XRegisterTag,
                0,
                plan.Arity < RecordUpdateArityLimit ? "reuse" : "copy",
                () => owner.Operand(YRegisterTag, 0)
            );
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.Accepted.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(2);
            Mark(reject);
            owner.EmitLiteralReturn(plan.Rejected);
            Mark(bad);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private sealed record ContextComparison(
            Atom Key,
            Atom Accepted,
            Atom Rejected,
            Atom Record,
            int Arity,
            int Position,
            Expr.Call Transition,
            Expr.Call Compute
        );

        private ContextComparison? ReadContextComparison(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, var map, Erlang.Pattern.Variable old],
                    Body: Expr.Case
                    {
                        Value: Expr.Call transition, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal tag, var alias] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call compute, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable field], Body: Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal accepted, Expr.Variable returned]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable skip], Body: Expr.Literal mismatch }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal rejected], Body: Expr.Literal missing }]
                    }
                }]
                || ReadAliasedMapCell(map) is not { } cell
                || ReadEventRecord(alias) is not { Alias: { } state, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(field.Name, out int position)
                || !DistinctBindings(
                    input,
                    cell.Map,
                    cell.Value,
                    old,
                    state,
                    field
                ) || !IsWildcard(skip)
                || !MatchesVariables(transition.Arguments, cell.Map, old) || !MatchesVariables(compute.Arguments, input, cell.Value)
                || !TryResolveOrdinaryCallTarget(transition, out var target) || target is not null
                || !TryResolveOrdinaryCallTarget(compute, out var builder) || builder is not null
                || !localFunctions.TryGetValue((transition.Function, 2), out var update)
                || ReadCheckedMapTransition(update) is not { } outcome
                || !outcome.Record.Equals(record.Tag) || outcome.Arity != record.Count
                || !tag.Value.Equals(outcome.Accepted) || !accepted.Value.Equals(tag.Value) || returned.Name != state.Name
                || !outcome.Rejected.Equals(rejected.Value) || !missing.Value.Equals(rejected.Value)
                || !mismatch.Value.Equals(rejected.Value) || owner.IsDeclaredNative((compute.Function, 2))
                || !localFunctions.TryGetValue((compute.Function, 2), out var producer) || ReadMeasuredSuffix(producer) is null)
            {
                return null;
            }

            return new(
                cell.Key,
                outcome.Accepted,
                outcome.Rejected,
                record.Tag,
                record.Count,
                position,
                transition,
                compute
            );
        }

        private bool TryEmitContextComparison(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || ReadContextComparison(function) is not { } plan)
            {
                return false;
            }

            int reject = Label();
            EmitMapTest(1, failure);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (plan.Key, XRegisterTag, 3)
            );
            EmitFrameAllocation(4, 3);
            owner.EmitSlotKills([0]);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.Op(Move, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Transition, location);
            SaveOutgoingX(0, 0);
            owner.Op(IsTuple, LabelTag, reject);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([1, 2]);
            EmitBranchCall(plan.Compute, at);

            // Sink the projection past the call. On success the result pair
            // is exactly the one retained across that call.
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(1, plan.Position, 1);
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);
            Mark(reject);
            owner.EmitConstant(plan.Rejected, 0);
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
