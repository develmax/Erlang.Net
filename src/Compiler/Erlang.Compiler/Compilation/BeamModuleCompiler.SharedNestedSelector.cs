using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedSelector(
            Atom Tag,
            int Size,
            int Child,
            Atom ChildTag,
            int ChildSize,
            int Column,
            Atom Key,
            int Payload
        );

        private static NestedSelector? ReadNestedSelector(Erlang.Pattern pattern, string payload)
        {
            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } head
                || payload == VariableScopeNames.Wildcard)
            {
                return null;
            }

            int payloadAt = -1;
            int childAt = -1;
            int column = -1;
            int size = 0;
            Atom? child = null;
            Atom? key = null;
            for (int index = 1; index < head.Items.Count; index++)
            {
                var current = head.Items[index];
                if (IsWildcard(current))
                {
                    continue;
                }

                if (current is Erlang.Pattern.Variable value && value.Name == payload && payloadAt < 0)
                {
                    payloadAt = index;
                    continue;
                }

                if (childAt >= 0 || current is not Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom childTag }, ..] } nested)
                {
                    return null;
                }

                childAt = index;
                child = childTag;
                size = nested.Items.Count;
                for (int field = 1; field < size; field++)
                {
                    if (IsWildcard(nested.Items[field]))
                    {
                        continue;
                    }

                    if (column >= 0 || nested.Items[field] is not Erlang.Pattern.Literal { Value: Atom marker })
                    {
                        return null;
                    }
                    column = field;
                    key = marker;
                }
            }

            return child is null || key is null || payloadAt < 0 ? null
                : new(
                    tag,
                    head.Items.Count,
                    childAt,
                    child,
                    size,
                    column,
                    key,
                    payloadAt
                );
        }

        // Factor a common nested constructor before destructuring the state.
        // Keep the full event until the last edge to the broad fallback.
        private bool TryEmitSharedNestedSelector(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var first, var primary], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [Expr.Variable collection] } consume,
                    Expr.Tuple { Items: [Expr.Literal firstTag, Expr.Variable firstResult] }]
                    }
                },
                {
                    Guard: null, Patterns: [var second, var secondary], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable value] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                Arguments: [Expr.Variable query, Expr.Literal index, Expr.Call
                                {
                                    Arguments: [
                                Expr.Variable parallel, Expr.Variable data]
                                } combine]
                            } lookup
                        } match,
                    Expr.Call action,
                    Expr.Tuple { Items: [Expr.Literal secondTag, Expr.Variable secondResult] }]
                    }
                },
                {
                    Guard: null, Patterns: [var other, var fallback], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call
                        {
                            Arguments: [
                        Expr.RecordAccess { Value: Expr.Variable context } access, Expr.Literal text,
                        Expr.List { Tail: null, Items: [Expr.Variable argument] }]
                        } effect,
                    Expr.Tuple { Items: [Expr.Literal otherTag, Expr.Variable otherResult] }]
                    }
                }]
                || ReadEventRecord(primary) is not { Alias: { } left, Fields.Count: 2 } common
                || ReadEventRecord(secondary) is not { Alias: { } right, Fields.Count: 2 } alternative
                || ReadEventRecord(fallback) is not { Alias: { } last, Fields.Count: 0 } final
                || ReadEventRecord(other) is not { Alias: { } eventValue, Fields.Count: 0 } outer
                || !common.Tag.Equals(alternative.Tag) || common.Count != alternative.Count
                || !common.Tag.Equals(final.Tag) || common.Count != final.Count
                || !common.Fields.TryGetValue(collection.Name, out int shared)
                || !alternative.Fields.TryGetValue(data.Name, out int linked) || linked != shared
                || !alternative.Fields.TryGetValue(parallel.Name, out int extra) || extra == shared
                || !IsWildcard(ignored) || IsWildcard(value) || query.Name == right.Name || alternative.Fields.ContainsKey(query.Name)
                || alternative.Fields.ContainsKey(value.Name) || value.Name == right.Name || value.Name == query.Name
                || !MatchesVariables(action.Arguments, value) || firstResult.Name != left.Name || secondResult.Name != right.Name
                || !DistinctBindings(last, eventValue) || last.Name != context.Name || last.Name != otherResult.Name
                || argument.Name != eventValue.Name || access.Name != final.Tag.Name || access.Arity != final.Count
                || access.Index < 1 || access.Index >= final.Count
                || !BindColumnCall(ref consume) || !BindColumnCall(ref combine) || !BindColumnCall(ref action) || !BindColumnCall(ref effect))
            {
                return false;
            }

            var repeated = common.Fields.Single(field => field.Value != shared);
            if (ReadNestedSelector(first, repeated.Key) is not { } selector
                || ReadNestedSelector(second, query.Name) != selector
                || selector.Size != outer.Count || !selector.Tag.Equals(outer.Tag))
            {
                return false;
            }

            int mismatch = Label();
            int generic = Label();
            int bad = Label();
            EmitDetailRecordTest(
                0,
                outer.Count,
                outer.Tag,
                failure
            );
            owner.EmitTuplePart(0, selector.Child, 2);
            EmitDetailRecordTest(
                2,
                selector.ChildSize,
                selector.ChildTag,
                generic
            );
            owner.EmitTuplePart(2, selector.Column, 2);
            owner.EmitAtomTest(2, selector.Key.Name, generic);
            EmitDetailRecordTest(
                1,
                common.Count,
                common.Tag,
                failure
            );
            owner.EmitTuplePart(1, repeated.Value, 2);
            owner.EmitTuplePart(1, shared, 3);
            owner.EmitTuplePart(0, selector.Payload, 0);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(consume, location);
            EmitProjectedReturn(firstTag.Value, 1, 0);
            Mark(mismatch);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(1, extra, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(combine, location);
            owner.EmitOrderedTailMoves([(2, 0)], [(1, index.Value)], [(0, 0)]);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(lookup, at);
            owner.Op(IsTuple, LabelTag, bad);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(action, at);
            EmitProjectedReturn(secondTag.Value, 1, 0);
            Mark(generic);
            EmitDetailRecordTest(
                1,
                final.Count,
                final.Tag,
                failure
            );
            EmitFrameAllocation(2, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            owner.EmitTuplePart(1, access.Index, 0);
            owner.EmitConstant(text.Value, 1);
            EmitBranchCall(effect, location);
            EmitProjectedReturn(otherTag.Value, 1, 0);
            EmitBinaryDetailBadMatch(bad, match, lookup);

            return true;
        }
    }
}
