using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A private filter can return the empty list or prepend an alias
        // whose defining pattern already checked the tag and arity. Reject
        // unknown tails, transformed heads and unverified native entries.
        private bool ProvesFilteredRecordElements(Expr.Call call, EventRecord result)
        {
            if (!CanUseEntryTypeFacts() || !HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }
            var producer = localFunctions[(call.Function, call.Arguments.Count)];
            bool empty = false;
            bool item = false;
            foreach (var row in producer.Clauses)
            {
                if (TryFoldSourceConstant(row.Body, out var literal) && literal is Nil)
                {
                    empty = true;
                    continue;
                }
                if (Self(row.Body))
                {
                    continue;
                }
                if (row.Body is not Expr.List { Items: [Expr.Variable head], Tail: { } tail } || !Self(tail)
                    || !row.Patterns.OfType<Erlang.Pattern.List>().Any(list =>
                        list.Items is [var member] && ReadEventRecord(member) is { Alias: { } alias } record
                        && head.Name == alias.Name && record.Tag.Equals(result.Tag) && record.Count == result.Count))
                {
                    return false;
                }
                item = true;
            }

            return empty && item;

            bool Self(Expr value) => value is Expr.Call { Module: null, DynamicRemote: false } nested
                && nested.Function == producer.Name && nested.Arguments.Count == producer.Arity;
        }

        private bool TryEmitFilteredRecordElement(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, var source],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable selector, Expr.Variable input] } producer,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items: [var member], Tail: null }],
                                Body: Expr.Variable returned
                            },
                            { Guard: null, Patterns: [var nil], Body: var fallback }]
                        } decision
                    }]
                || IsWildcard(key) || selector.Name != key.Name
                || ReadEventRecord(source) is not { Alias: null, Fields.Count: 1 } outer
                || key.Name == input.Name || !outer.Fields.TryGetValue(input.Name, out int sourceIndex)
                || ReadEventRecord(member) is not { Alias: null, Fields.Count: 1 } inner
                || !inner.Fields.TryGetValue(returned.Name, out int resultIndex)
                || returned.Name == key.Name || returned.Name == input.Name
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(fallback, out var empty) || empty is not Nil
                || !ProvesFilteredRecordElements(producer, inner))
            {
                return false;
            }

            int absent = Label();
            int many = Label();
            EmitDetailRecordTest(
                1,
                outer.Count,
                outer.Tag,
                failure
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, sourceIndex, 1);
            var at = EmitBranchCall(producer, location);
            EmitProjectList(
                0,
                1,
                2,
                absent
            );
            owner.Op(IsNil, LabelTag, many);
            owner.EmitTypedRegister(2, ProperListTypeBits);
            owner.EmitTuplePart(1, resultIndex, 0);
            owner.EmitFrameReturn();
            Mark(absent);
            owner.EmitFrameReturn();
            EmitBooleanCaseFailure(many, CaseSourceLocation(decision) is { } sourceLine && sourceLine != at ? sourceLine : null);

            return true;
        }

        // Strip plain alias assignments before planning a discarded
        // comparison. Only data needed by the effect survives the tests.
        private bool TryEmitExcludedHeadEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable other, Erlang.Pattern.Variable info],
                        Body: Expr.Sequence
                        {
                            Items: [.., Expr.Case
                            {
                                Value: Expr.Variable subject, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal head], Tail: { } rest }],
                                    Body: var skip
                                },
                                {
                                    Guard: null, Patterns: [var any], Body: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.ExactNotEqual,
                                                Left: Expr.Variable left, Right: Expr.Variable right
                                            },
                                            Body: Expr.Call
                                            {
                                                Arguments: [var format, Expr.List
                                                {
                                                    Tail: null, Items: [Expr.Variable context, Expr.Variable original]
                                                }]
                                            } report
                                        },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var ignored }]
                                    }
                                }]
                            }, var result]
                        } sequence
                    }]
                || !DistinctBindings(first, other, info) || !IsEffectWildcard(rest) || !IsEffectWildcard(any)
                || !TryFoldSourceConstant(skip, out _) || !TryFoldSourceConstant(ignored, out _)
                || !TryFoldSourceConstant(result, out var value) || !TryFoldSourceConstant(format, out var literal)
                || !BindColumnCall(ref report))
            {
                return false;
            }

            var aliases = new Dictionary<string, int> { [first.Name] = 0, [other.Name] = 1, [info.Name] = 2 };
            foreach (var assignment in sequence.Items.SkipLast(2))
            {
                if (assignment is not Expr.Match { Pattern: Erlang.Pattern.Variable alias, Value: Expr.Variable source }
                    || IsWildcard(alias) || !aliases.TryGetValue(source.Name, out int register)
                    || !aliases.TryAdd(alias.Name, register))
                {
                    return false;
                }
            }
            if (aliases.GetValueOrDefault(subject.Name, -1) != 0 || aliases.GetValueOrDefault(left.Name, -1) != 0
                || aliases.GetValueOrDefault(right.Name, -1) != 1 || aliases.GetValueOrDefault(context.Name, -1) != 2
                || aliases.GetValueOrDefault(original.Name, -1) != 0)
            {
                return false;
            }

            int compare = Label();
            int finish = Label();
            EmitFrameAllocation(3, 0);
            owner.EmitNonemptyList(0, compare);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Op(ExactNotEqualTest, LabelTag, finish);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(head.Value);
            Mark(compare);
            owner.Op(ExactNotEqualTest, LabelTag, finish);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(4, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 1);
            owner.EmitConstant(literal, 0);
            EmitBranchCall(report, location);
            Mark(finish);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn();

            return true;
        }
    }
}
