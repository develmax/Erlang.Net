using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairedKeyLookup(
            EventRecord Row,
            int[] Keys,
            Expr.Call Recur,
            Atom Absent
        );

        private static PairedKeyLookup? ReadPairedKeyLookup(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Arity + 1 >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.List { Items: [var record], Tail: Erlang.Pattern.Variable skip }],
                    Body: Expr.Variable returned
                } found,
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable next }],
                    Body: Expr.Call { DynamicRemote: false, Module: null } recur
                } advance,
                { Guard: null, Patterns: [.., var empty], Body: Expr.Literal { Value: Atom absent } } fallback]
                || !IsWildcard(skip) || !IsWildcard(ignored) || IsWildcard(next) || !IsEmptyListPattern(empty)
                || !IndependentVariables(fallback.Patterns.SkipLast(1)) || !IndependentVariables(advance.Patterns.SkipLast(1), next)
                || !IndependentVariables(found.Patterns.SkipLast(1)) || recur.Function != function.Name
                || ReadEventRecord(record) is not { Alias: { } whole } shape || whole.Name != returned.Name
                || shape.Fields.Count != function.Arity - 1)
                return null;

            var arguments = advance.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>().Append(next).ToArray();
            if (!DistinctBindings(arguments) || !MatchesVariables(recur.Arguments, arguments))
                return null;

            var keys = new List<int>();
            foreach (var input in found.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>())
            {
                if (!shape.Fields.TryGetValue(input.Name, out int index) || keys.Count != 0 && keys[^1] >= index)
                    return null;

                keys.Add(index);
            }

            return new(
                shape,
                keys.ToArray(),
                recur,
                absent
            );
        }

        private bool TryEmitRecordSearchRows(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (ReadPairedKeyLookup(function) is { } lookup)
            {
                int skip = Label();
                int end = Label();
                int head = function.Arity;
                EmitProjectList(
                    head - 1,
                    head,
                    head - 1,
                    end
                );
                EmitDetailRecordTest(
                    head,
                    lookup.Row.Count,
                    lookup.Row.Tag,
                    skip
                );
                for (int i = 0; i < lookup.Keys.Length; i++)
                {
                    // Each projected key dies at its equality test.
                    owner.EmitTuplePart(head, lookup.Keys[i], head + 1);
                    owner.Op(ExactEqualTest, LabelTag, skip);
                    owner.Operand(XRegisterTag, head + 1);
                    owner.Operand(XRegisterTag, i);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    0
                );
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
                Mark(skip);
                EmitPreparedTail(lookup.Recur, location);
                Mark(end);
                EmitProjectionTest(IsNil, head - 1, failure);
                owner.EmitConstant(lookup.Absent, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

                return true;
            }

            if (ReadIndexedRecordPredicate(function) is not { } branch)
                return false;

            int other = Label();
            EmitDetailRecordTest(
                0,
                branch.Row.Count,
                branch.Row.Tag,
                failure
            );
            owner.EmitTuplePart(0, branch.Test, 3);
            owner.Op(IsGreaterOrEqual, LabelTag, other);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.EmitConstant(branch.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(other);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTuplePart(0, branch.First, 1);
            owner.EmitTuplePart(0, branch.Second, 0);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitPreparedTail(branch.Call, location);

            return true;
        }

        private sealed record IndexedRecordPredicate(
            EventRecord Row,
            int Test,
            int First,
            int Second,
            Atom Value,
            Expr.Call Call
        );

        private IndexedRecordPredicate? ReadIndexedRecordPredicate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [var first, Erlang.Pattern.Variable threshold, Erlang.Pattern.Variable ignored],
                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable field, Right: Expr.Variable limit },
                    Body: Expr.Literal { Value: Atom value }
                },
                {
                    Guard: null, Patterns: [var second, Erlang.Pattern.Variable skip, Erlang.Pattern.Variable input],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }, Expr.Variable context] } call
                }]
                || ReadEventRecord(first) is not { Alias: null, Fields.Count: 1 } left
                || ReadEventRecord(second) is not { Alias: null, Fields.Count: 2 } right
                || !left.Tag.Equals(right.Tag) || left.Count != right.Count || threshold.Name != limit.Name || input.Name != context.Name
                || IsWildcard(threshold) || IsWildcard(input) || threshold.Name == ignored.Name || skip.Name == input.Name
                || left.Fields.ContainsKey(threshold.Name) || left.Fields.ContainsKey(ignored.Name)
                || right.Fields.ContainsKey(skip.Name) || right.Fields.ContainsKey(input.Name)
                || !left.Fields.TryGetValue(field.Name, out int test) || !right.Fields.TryGetValue(a.Name, out int x)
                || !right.Fields.TryGetValue(b.Name, out int y) || y <= x || !TryResolveOrdinaryCallTarget(call, out _))
                return null;

            return new(
                left,
                test,
                x,
                y,
                value,
                call
            );
        }
    }
}
