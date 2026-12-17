using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Exact success already leaves the compared term in X0. The input
        // list survives only through its tail, which can be written to Y0.
        private bool TryEmitUnchangedCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable endValue, var empty], Body: Expr.Variable done },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Call step },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable updated], Body: Expr.Variable returned }]
                    }
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(endValue) || endValue.Name != done.Name
                || !DistinctBindings(
                    original,
                    head,
                    tail,
                    updated
                ) || same.Name != original.Name || updated.Name != returned.Name
                || !MatchesVariables(query.Arguments, original, head) || !TryResolveOrdinaryCallTarget(query, out var target)
                || !MatchesVariables(step.Arguments, original, tail) || !HasOrdinaryClosedTryTarget(step))
            {
                return false;
            }

            bool proper = owner.HasProperListEntryFact((function.Name, function.Arity), 1)
                || owner.HasListEntryFactWithCallResults((function.Name, function.Arity), 1);
            int failure = owner.nextLabel - 2;
            int changed = Label();
            int nil = Label();
            owner.EmitNonemptyList(1, nil);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 1);
            owner.EmitListParts(
                1,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(query with { Module = target }, location);
            owner.Op(ExactEqualTest, LabelTag, changed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            EmitPreparedFrameTail(new EntryCall(
                step,
                null,
                [],
                []
            ), at, 2);
            Mark(changed);
            owner.EmitFrameReturn(2);
            Mark(nil);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 1, failure);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitDelayedTupleAppend(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable suffix],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable receiver, var key]
                            } query
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable same, Expr.Variable field, Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Variable first, Right: Expr.Variable rest
                            } append]
                        } tail]
                    }
                }]
                || tuple.Items.Count < 2 || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings([input, suffix, value, .. tuple.Items.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v))])
                || receiver.Name != input.Name || same.Name != input.Name || value.Name != first.Name || suffix.Name != rest.Name
                || !TryFoldSourceConstant(key, out var constant) || !TryResolveOrdinaryCallTarget(query, out var probe)
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            int index = Array.FindIndex(tuple.Items.ToArray(),
                item => item is Erlang.Pattern.Variable bound && !IsWildcard(bound) && bound.Name == field.Name);
            if (index < 0)
            {
                return false;
            }

            owner.EmitTupleCheck(1, tuple.Items.Count, owner.nextLabel - 2);
            EmitBranchFrame(3, 0);
            owner.EmitConstant(constant, 1);
            var at = EmitBranchCall(query with { Module = probe }, location);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 2);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            owner.EmitTuplePart(
                0,
                index,
                1,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, 2);

            return true;
        }

        private bool TryEmitNestedAtomResults(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Call
                        {
                            Arguments: [var prefix, Expr.List
                            {
                                Items: [Expr.Variable data], Tail: null
                            }]
                        } format]
                    } tail
                }
                || IsWildcard(input) || data.Name != input.Name || !TryFoldSourceConstant(prefix, out var constant)
                || !TryResolveOrdinaryCallTarget(format, out var source)
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            var atoms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            Atom? common = null;
            (Atom Tag, int Width, Term Value)? nested = null;
            foreach (var arm in function.Clauses.SkipLast(1))
            {
                if (arm is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var item] }]
                    }
                    || common is not null && tag.Name != common.Name || !TryFoldSourceConstant(arm.Body, out var value))
                {
                    return false;
                }

                common = tag;
                if (item is Erlang.Pattern.Literal { Value: Atom key } && atoms.TryAdd(key, value))
                {
                    continue;
                }

                if (nested is not null || item is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, _, ..] } tuple
                    || !HasUnconditionalParameters(arm with { Patterns = tuple.Items.Skip(1).ToArray() }))
                {
                    return false;
                }

                nested = (inner, tuple.Items.Count, value);
            }

            if (nested is not { } pair || atoms.Count < 2)
            {
                return false;
            }

            int scalar = Label();
            var paths = atoms.Reverse().Select(item => (item.Key, item.Value, Entry: Label())).ToArray();
            int fallback = Label();
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                common!,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsTaggedTuple, LabelTag, fallback);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, pair.Width);
            owner.LiteralOperand(pair.Tag);
            owner.EmitLiteralReturn(pair.Value);
            Mark(scalar);
            EmitAtomMatrixSelection(1, fallback, paths.Reverse().Select(path => (path.Key, path.Entry)));
            foreach (var path in paths)
            {
                Mark(path.Entry);
                owner.EmitLiteralReturn(path.Value);
            }

            Mark(fallback);
            EmitFrameAllocation(1, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(constant, 0);
            var at = EmitBranchCall(format with { Module = source }, location);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, 0);

            return true;
        }
    }
}
