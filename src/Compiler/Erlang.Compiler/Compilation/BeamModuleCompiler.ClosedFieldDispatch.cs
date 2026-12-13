using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasFiniteChoice(Expr.Call selector, IReadOnlyList<Atom> alternatives, Atom? tag = null)
        {
            if (alternatives.Distinct().Count() != alternatives.Count)
            {
                return false;
            }

            var active = new HashSet<(string, int)>();

            return Check(selector);

            bool Check(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Literal { Value: Atom atom }:
                        return alternatives.Contains(atom);
                    case Expr.Tuple { Items: [Expr.Literal key, _] }:
                        return tag is not null && tag.Equals(key.Value);
                    case Expr.Sequence sequence:
                        return Check(sequence.Items[^1]);
                    case Expr.If conditional:
                        return conditional.Clauses.All(row => Check(row.Body));
                    case Expr.Case choice:
                        return choice.Clauses.All(row => Check(row.Body));
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var signature = (call.Function, call.Arguments.Count);
                        if (!active.Add(signature) || owner.IsDeclaredNative(signature) || !localFunctions.TryGetValue(signature, out var target))
                        {
                            return false;
                        }

                        bool ok = target.Clauses.All(row => Check(row.Body));
                        active.Remove(signature);

                        return ok;
                    default:
                        return false;
                }
            }
        }

        private static Term? ReadProjectedTriple(Expr body, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second) =>
            body is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable a, Expr.Variable b] }
            && a.Name == first.Name && b.Name == second.Name ? tag.Value : null;

        private void EmitProjectedTriple(
            Term tag,
            int info,
            int? value,
            int slots
        )
        {
            EmitOwnedRecordHeap(4, value is null ? 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, info);
            owner.Operand(value is null ? XRegisterTag : YRegisterTag, value ?? 0);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitClosedFieldDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable path, Erlang.Pattern.Variable info, Erlang.Pattern.Variable data], Body: var body }]
                || !DistinctBindings(path, info, data))
            {
                return false;
            }

            if (body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable arg, Expr.RecordAccess field, Expr.Literal key] } first,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom pass }], Body: Expr.Literal accepted },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom reject }], Body: var response },
                    { Guard: null, Patterns: [AliasPattern alias], Body: var malformed },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable other, Expr.RecordAccess same, Expr.Literal next] } second,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: var stale },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Literal preserved }]
                        }
                    }]
                }
                && arg.Name == info.Name && other.Name == info.Name && ReadsField(field, data) && SameField(field, same)
                && accepted.Value.Equals(preserved.Value) && IndependentVariables(
                    [ignored],
                    path,
                    info,
                    data
                )
                && TryReadPatternAlias(alias, out var value, out var shape) && DistinctBindings(
                    path,
                    info,
                    data,
                    value
                )
                && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom bad }, var discarded] } && IsWildcard(discarded)
                && ReadProjectedTriple(response, info, path) is { } denied && ReadProjectedTriple(stale, info, path) is { } changed
                && ReadProjectedTriple(malformed, info, value) is { } error && TryResolveOrdinaryCallTarget(first, out _)
                && TryResolveOrdinaryCallTarget(second, out _) && HasFiniteChoice(first, [pass, reject, missing], bad))
            {
                int classify = Label();
                int failed = Label();
                int retry = Label();
                int done = Label();
                int invalid = Label();
                owner.EmitRecordTest(
                    invalid,
                    XRegisterTag,
                    2,
                    Term.A(field.Name),
                    field.Arity
                );
                EmitBranchFrame(3, 0);
                owner.EmitTuplePart(2, field.Index, 1);
                owner.EmitConstant(key.Value, 2);
                ReloadOutgoingY(1, 0);
                var at = EmitBranchCall(first, location);
                owner.Op(IsTuple, LabelTag, classify);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                EmitProjectedTriple(
                    error,
                    1,
                    null,
                    3
                );
                Mark(classify);
                EmitTwoWaySelection(
                    AtomTypeBits,
                    done,
                    missing,
                    retry,
                    reject,
                    failed
                );
                Mark(failed);
                EmitProjectedTriple(
                    denied,
                    1,
                    2,
                    3
                );
                Mark(retry);
                owner.EmitTuplePart(
                    0,
                    field.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitConstant(next.Value, 2);
                owner.EmitSlotKills([0]);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(second, at);
                EmitInferredTest(second, marker.Value, done);
                EmitProjectedTriple(
                    changed,
                    1,
                    2,
                    3
                );
                Mark(done);
                owner.EmitConstant(accepted.Value, 0);
                owner.EmitFrameReturn(3);
                Mark(invalid);
                owner.EmitArithmeticLine(field.SourceLine, ref at);
                owner.Op(BadRecord, XRegisterTag, 2);

                return true;
            }

            return TryEmitDualFieldDispatch(
                function,
                body,
                path,
                info,
                data
            );
        }

        private bool TryEmitDualFieldDispatch(
            FunctionDefinition function,
            Expr body,
            Erlang.Pattern.Variable path,
            Erlang.Pattern.Variable info,
            Erlang.Pattern.Variable data
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable captured, Value: Expr.Call compute },
                    Expr.Case
                    {
                        Value: Expr.Call first, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: var denied },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom hit }], Body: Expr.Literal accepted },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom unknown }], Body: Expr.Case
                            {
                                Value: Expr.Call second, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal a], Body: Expr.Literal same },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal b], Body: Expr.Case
                                    {
                                        Value: Expr.RecordAccess field, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons { Head: Integer x } left }], Body: var reply },
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons { Head: Integer y } right }], Body: var duplicate },
                                        { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: var fallback }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal c], Body: Expr.Literal unchanged }]
                            }
                        }]
                    }]
                }
                || !DistinctBindings(
                    path,
                    info,
                    data,
                    captured
                ) || !IndependentVariables(
                    [any],
                    path,
                    info,
                    data,
                    captured
                )
                || !MatchesVariables(compute.Arguments, data) || !TryResolveOrdinaryCallTarget(compute, out _)
                || !miss.Equals(a.Value) || !hit.Equals(b.Value) || !unknown.Equals(c.Value) || !unknown.Equals(unchanged.Value)
                || !same.Value.Equals(accepted.Value) || x.Value >= y.Value || !ReadsField(field, info) || !HasCheckedFieldPath(function, 1, field)
                || ReadProjectedTriple(denied, info, path) is not { } bad || !bad.Equals(ReadProjectedTriple(fallback, info, path))
                || ReadProjectedTriple(reply, info, path) is not { } good || !good.Equals(ReadProjectedTriple(duplicate, info, path))
                || ReadOperand(first) is not { } selector || ReadOperand(second) is not { } other
                || !HasFiniteChoice(first, [miss, hit, unknown]) || !HasFiniteChoice(second, [miss, hit, unknown]))
            {
                return false;
            }

            int retry = Label();
            int absent = Label();
            int select = Label();
            int higher = Label();
            int lower = Label();
            int match = Label();
            int reject = Label();
            int done = Label();
            EmitBranchFrame(3, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(compute, location);
            ReloadOutgoingY(2, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(selector, 2);
            at = EmitBranchCall(first, at);
            EmitTwoWaySelection(
                AtomTypeBits,
                done,
                miss,
                reject,
                unknown,
                retry
            );
            Mark(retry);
            owner.EmitConstant(other, 2);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([0, 1]);
            ReloadOutgoingY(2, 0);
            EmitBranchCall(second, at);
            EmitTwoWaySelection(
                AtomTypeBits,
                select,
                miss,
                done,
                unknown,
                absent
            );
            Mark(absent);
            owner.EmitFrameReturn(4);
            Mark(select);
            owner.EmitTuplePart(
                2,
                field.Index,
                0,
                YRegisterTag
            );
            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.Operand(LabelTag, reject);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(x);
            owner.Operand(LabelTag, lower);
            owner.LiteralOperand(y);
            owner.Operand(LabelTag, higher);
            Mark(higher);
            EmitDecisionIndicator(0, right.Tail, reject);
            JumpTo(match);
            Mark(lower);
            EmitDecisionIndicator(0, left.Tail, reject);
            Mark(match);
            EmitProjectedTriple(
                good,
                2,
                3,
                4
            );
            Mark(reject);
            EmitProjectedTriple(
                bad,
                2,
                3,
                4
            );
            Mark(done);
            owner.EmitConstant(accepted.Value, 0);
            owner.EmitFrameReturn(4);

            return true;

            Term? ReadOperand(Expr.Call call) =>
                call.Arguments is [Expr.Variable record, Expr.Variable file, Expr.Literal key, Expr.Variable bound]
                    && record.Name == info.Name && file.Name == data.Name && bound.Name == captured.Name
                    && TryResolveOrdinaryCallTarget(call, out _) ? key.Value : null;
        }
    }
}
