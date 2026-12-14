using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep the first constructor outside its eventual argument register
        // until the last consumer of that argument has read it. The second
        // tuple may overwrite its own input since put_tuple2 reads all fields
        // before writing the destination.
        private bool TryEmitOverlappingTupleTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity < 3 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [
                    Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable shared] },
                    var value, Expr.Tuple tuple, ..]
                    } tail
                } clause]
                || !IndependentVariables(clause.Patterns) || !TryResolveOrdinaryCallTarget(tail, out _)
                || !TryFoldSourceConstant(value, out var constant))
                return false;

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (shared.Name != inputs[0].Name || !DistinctBindings(inputs) || !MatchesVariables(tuple.Items, inputs))
                return false;

            var rest = new List<Term>();
            foreach (var extra in tail.Arguments.Skip(3))
            {
                if (!TryFoldSourceConstant(extra, out var literal))
                    return false;

                rest.Add(literal);
            }

            int scratch = inputs.Length;
            EmitOwnedRecordHeap(3 + tuple.Items.Count + 1, inputs.Length);
            owner.EmitTupleHeader(XRegisterTag, 2, scratch);
            owner.LiteralOperand(marker.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 2);
            for (int i = 0; i < inputs.Length; i++)
                owner.Operand(XRegisterTag, i);

            owner.EmitConstant(constant, 1);
            owner.MoveToX0(XRegisterTag, scratch);
            for (int i = 0; i < rest.Count; i++)
                owner.EmitConstant(rest[i], i + 3);

            EmitPreparedTail(tail, location);

            return true;
        }

        private sealed record CheckedMember(
            Expr.Call Call,
            Atom Method,
            int Index,
            IReadOnlyList<Expr> Arguments
        );

        private CheckedMember? ReadCheckedMember(Expr.Call call, EventRecord record)
        {
            if (ReadFixedApply(call) is not { Module: Expr.Variable receiver, Function: Expr.Literal { Value: Atom method } } apply
                || !record.Fields.TryGetValue(receiver.Name, out int index))
                return null;

            return new(
                call,
                method,
                index,
                apply.Arguments
            );
        }

        private static bool ReadsCheckedMember(Expr.RecordAccess read, EventRecord record) =>
            read is { Value: Expr.Variable source, Index: > 0 } && read.Index < record.Count && read.Arity == record.Count
                && read.Name == record.Tag.Name && source.Name == record.Alias?.Name;

        private bool TryEmitProjectedMemberResult(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [_, .., var head] } clause]
                || ReadEventRecord(head) is not { Alias: { } state } record
                || !IndependentVariables(clause.Patterns.SkipLast(1), state)
                || clause.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>().Any(p => record.Fields.ContainsKey(p.Name)))
                return false;

            if (function.Arity == 2 && clause.Body is Expr.Call tail
                && ReadCheckedMember(tail, record) is { Arguments: [Expr.RecordAccess field] } direct
                && ReadsCheckedMember(field, record) && direct.Index < field.Index)
            {
                EmitDetailRecordTest(
                    1,
                    record.Count,
                    record.Tag,
                    failure
                );
                EmitFrameAllocation(2, 0);
                owner.EmitTuplePart(1, direct.Index, 0);
                owner.EmitTuplePart(1, field.Index, 1);
                owner.EmitConstant(direct.Method, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitPreparedApply(
                    tail,
                    1,
                    0,
                    location
                );

                return true;
            }

            if (clause.Patterns is not [Erlang.Pattern.Variable input, Erlang.Pattern.Variable key, _]
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call call, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Variable value]
                        }], Body: Expr.Variable returned
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable payload], Body: Expr.Tuple
                        {
                            Items: [Expr.Literal marker, Expr.Call make, .., Expr.Variable item]
                        } wrap
                    }]
                }
                || ReadCheckedMember(call, record) is not
                {
                    Arguments: [Expr.RecordAccess source, Expr.Variable version,
                    Expr.Variable arg]
                } method || !ReadsCheckedMember(source, record) || method.Index >= source.Index
                || key.Name != version.Name || input.Name != arg.Name || !DistinctBindings(input, key, state)
                || value.Name != returned.Name || payload.Name != item.Name || !IsImmediateBif(make)
                || !DistinctBindings(
                    input,
                    key,
                    state,
                    value
                ) || !DistinctBindings(
                    input,
                    key,
                    state,
                    payload
                )
                || record.Fields.ContainsKey(value.Name) || record.Fields.ContainsKey(payload.Name)
                || wrap.Items.Count != 3 && !(wrap.Items is [_, _, Expr.Variable used, _] && used.Name == key.Name))
                return false;

            bool proven = HasProvenRecordInput(
                function,
                2,
                record.Tag.Name,
                record.Count
            ) || HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
                site.Arguments[2] is Expr.Variable actual && caller.Clauses.Any(row =>
                    row.Patterns.Any(pattern => ReadEventRecord(pattern) is { } from && from.Count == record.Count
                        && from.Tag.Equals(record.Tag) && from.Alias?.Name == actual.Name)
                    && row.Body is Expr.Sequence sequence && sequence.Items.Any(expr =>
                        expr is Expr.Match
                        {
                            Value: Expr.ListComprehension
                            {
                                Items: [Expr.Call outer], Qualifiers: [ComprehensionQualifier.MapGenerator generator]
                            }
                        }
                        && outer.Arguments.Any(nested => ReferenceEquals(nested, site))
                        && !Semantics.Variables(generator.Pattern).Contains(actual.Name)))
            );
            if (!proven)
                EmitDetailRecordTest(
                    2,
                    record.Count,
                    record.Tag,
                    failure
                );

            int slots = wrap.Items.Count - 3;
            int defaultArm = Label();
            EmitFrameAllocation(3, slots);
            if (slots != 0)
                SaveOutgoingX(1, 0);

            owner.EmitTuplePart(2, method.Index, slots == 0 ? 3 : 1);
            owner.EmitTuplePart(2, source.Index, 2);
            if (slots != 0)
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    3
                );

            owner.EmitConstant(method.Method, 4);
            if (slots != 0)
                ReloadOutgoingY(0, 1);

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedApply(
                call,
                3,
                null,
                location
            );
            EmitDetailRecordTest(
                0,
                2,
                tag,
                defaultArm
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(slots);
            Mark(defaultArm);
            EmitOwnedRecordHeap(wrap.Items.Count + 1, 1);
            EmitNullaryValue(make, 1);
            owner.EmitTupleHeader(XRegisterTag, wrap.Items.Count);
            owner.LiteralOperand(marker.Value);
            owner.Operand(XRegisterTag, 1);
            if (slots != 0)
                owner.Operand(YRegisterTag, 0);

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);

            return true;
        }
    }
}
