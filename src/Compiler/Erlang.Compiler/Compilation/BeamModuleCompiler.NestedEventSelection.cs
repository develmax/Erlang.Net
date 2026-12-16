using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedEventArm(
            Erlang.Pattern.Tuple Input,
            Atom Selector,
            Expr.Call Effect,
            Atom Reply
        );

        private NestedEventArm? ReadNestedEventArm(
            Clause row,
            Atom tag,
            int width,
            int eventIndex,
            Atom kind,
            int eventWidth,
            int keyIndex
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom label }, ..] } input,
                    Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.Variable result] }] }
                }
                || !tag.Equals(label) || input.Items.Count != width || IsWildcard(state) || state.Name != result.Name
                || !TryResolveOrdinaryCallTarget(effect, out _)
                || input.Items[eventIndex] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom nested }, ..] } detail
                || !kind.Equals(nested) || detail.Items.Count != eventWidth
                || detail.Items[keyIndex] is not Erlang.Pattern.Literal { Value: Atom key }
                || detail.Items.Where((_, i) => i != 0 && i != keyIndex).Any(pattern => !IsWildcard(pattern)))
                return null;

            return new(
                input,
                key,
                effect,
                reply
            );
        }

        private bool TryEmitNestedEventSelection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple,
                        Erlang.Pattern.Variable state]
                } first, var second, _, _, .., var other]
                || ReadLoggedStateFallback(other) is not { } fallback
                || tuple.Items.Count >= FirstReservedXRegister)
                return false;

            var fields = Enumerable.Range(1, tuple.Items.Count - 1).Where(i => !IsWildcard(tuple.Items[i])).ToArray();
            if (fields is not [int handle, int payload, int code]
                || tuple.Items[handle] is not Erlang.Pattern.Variable subject
                || tuple.Items[payload] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom token }, Erlang.Pattern.Variable content] }
                || tuple.Items[code] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, ..] } detail
                || !DistinctBindings(subject, content, state))
                return false;

            int key = Enumerable.Range(1, detail.Items.Count - 1).FirstOrDefault(i => !IsWildcard(detail.Items[i]));
            if (key == 0)
                return false;

            NestedEventArm? Parse(Clause row) => ReadNestedEventArm(
                row,
                tag,
                tuple.Items.Count,
                code,
                kind,
                detail.Items.Count,
                key
            );
            if (Parse(first) is not { } primary || Parse(second) is not { } simple
                || !MatchesVariables(primary.Effect.Arguments, subject, content) || !primary.Selector.Equals(simple.Selector))
                return false;

            var arms = new List<(NestedEventArm Arm, bool Payload, Term? Constant, Expr.Call? Compute)>();
            foreach (var clause in function.Clauses.Skip(1).SkipLast(1))
            {
                bool data = arms.Count == 0;
                int source = data ? payload : handle;
                if (Parse(clause) is not { } arm || arms.Any(entry => entry.Arm.Selector.Equals(arm.Selector))
                    || arm.Input.Items[source] is not Erlang.Pattern.Variable binding
                    || clause.Patterns[1] is not Erlang.Pattern.Variable accumulator || !DistinctBindings(binding, accumulator)
                    || arm.Input.Items.Where((_, i) => i != 0 && i != code && i != source).Any(p => !IsWildcard(p)))
                    return false;

                if (arm.Effect.Arguments is [Expr.Variable variable] && variable.Name == binding.Name)
                    arms.Add((arm, data, null, null));
                else if (arm.Effect.Arguments is [Expr.Variable argument, var option] && argument.Name == binding.Name)
                {
                    if (TryFoldSourceConstant(option, out var value))
                        arms.Add((arm, data, value, null));
                    else if (option is Expr.Call { Arguments: [var operand] } compute
                        && TryResolveOrdinaryCallTarget(compute, out _) && TryFoldSourceConstant(operand, out var literal))
                        arms.Add((arm, data, literal, compute));
                    else
                        return false;
                }
                else
                    return false;
            }

            int next = Label();
            var ordered = arms.OrderBy(a => a.Arm.Selector, MapKeyOrder).ToArray();
            int[] labels = ordered.Select(_ => Label()).Reverse().ToArray();
            int fallbackLabel = Label();
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                fallbackLabel
            );
            for (int i = 0; i < fields.Length; i++)
                owner.EmitTuplePart(0, fields[i], i + 2);

            // Mismatch on the more specific payload continues to the
            // shared selector. A malformed common event rejects all rows.
            EmitDetailRecordTest(
                3,
                2,
                token,
                next
            );
            EmitDetailRecordTest(
                4,
                detail.Items.Count,
                kind,
                fallbackLabel
            );
            owner.EmitTuplePart(4, key, 5);
            owner.EmitAtomTest(5, primary.Selector.Name, next);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.EmitTuplePart(3, 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitBranchCall(primary.Effect, location);
            EmitRetainedRecordReply([primary.Reply]);
            Mark(next);
            EmitDetailRecordTest(
                4,
                detail.Items.Count,
                kind,
                fallbackLabel
            );
            owner.EmitTuplePart(4, key, 4);
            EmitAtomMatrixSelection(4, fallbackLabel, ordered.Select((arm, i) => (arm.Arm.Selector, labels[i])));
            for (int i = ordered.Length - 1; i >= 0; i--)
            {
                Mark(labels[i]);
                var (arm, data, option, compute) = ordered[i];
                int source = data ? 3 : 2;
                var at = location;
                if (compute is not null)
                {
                    EmitFrameAllocation(source + 1, 2);
                    SaveOutgoingX(source, 0);
                    SaveOutgoingX(1, 1);
                    owner.EmitConstant(option!, 0);
                    at = EmitBranchCall(compute, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 1);
                }
                else
                {
                    EmitFrameAllocation(source + 1, 1);
                    SaveOutgoingX(1, 0);
                    if (option is not null)
                        owner.EmitConstant(option, 1);

                    owner.MoveRegister(
                        XRegisterTag,
                        source,
                        XRegisterTag,
                        0
                    );
                }

                EmitBranchCall(arm.Effect, at);
                EmitRetainedRecordReply([arm.Reply]);
            }

            Mark(fallbackLabel);
            EmitLoggedStateFallback(fallback);

            return true;
        }
    }
}
