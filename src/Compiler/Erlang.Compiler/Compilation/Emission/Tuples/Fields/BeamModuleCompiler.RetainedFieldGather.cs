using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NamedGatherInput(
            Erlang.Pattern.Variable Output,
            Expr.Call Call,
            Term Key,
            Term? Default
        );

        private NamedGatherInput[]? ReadNamedGather(IEnumerable<Expr> statements, int index, Func<Expr, bool> receiver)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var plan = new List<NamedGatherInput>();
            foreach (var statement in statements)
            {
                if (statement is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call lookup }
                    || IsWildcard(name) || !names.Add(name.Name) || !TryResolveOrdinaryCallTarget(lookup, out _)
                    || lookup.Arguments.Count is not (2 or 3) || !receiver(lookup.Arguments[index])
                    || !TryFoldSourceConstant(lookup.Arguments[1 - index], out var key))
                    return null;

                Term? fallback = null;
                if (lookup.Arguments.Count > 2 && !TryFoldSourceConstant(lookup.Arguments[2], out fallback))
                    return null;

                plan.Add(new(
                    name,
                    lookup,
                    key,
                    fallback
                ));
            }

            return plan.Count >= 2 && plan.Count < FirstReservedXRegister ? plan.ToArray() : null;
        }

        private void SaveGatherAndRotate(int[] slots)
        {
            int last = slots.Length - 1;
            ReloadOutgoingY(slots[0], last);
            SaveOutgoingX(0, slots[last]);
            for (int i = 1; i < last; i++)
                ReloadOutgoingY(slots[i], i);

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, last);
        }

        private bool TryEmitRepeatedGatherCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable root],
                        Body: Expr.Sequence { Items: [.., Expr.Call effect, Expr.Call exit] } block
                    }]
                || ReadNamedGather(block.Items.SkipLast(2), 0, arg => arg is Expr.Variable v && v.Name == root.Name) is not { } plan
                || plan.Any(step => step.Output.Name == root.Name) || IsWildcard(root)
                || !MatchesVariables(effect.Arguments, plan.Select(step => step.Output).ToArray())
                || !MatchesVariables(exit.Arguments, plan.Select(step => step.Output).ToArray())
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(exit, out _))
                return false;

            int frame = plan.Length;
            int receiver = frame - 1;
            var slots = Enumerable.Range(1, frame - 2).Reverse().Concat([receiver, 0]).ToArray();
            EmitFrameAllocation(1, frame);
            EmitFrameInitialization(0, receiver);
            SaveOutgoingX(0, receiver);
            var at = location;
            for (int i = 0; i < plan.Length; i++)
            {
                if (i == receiver)
                {
                    owner.Op(Swap, YRegisterTag, receiver);
                    owner.Operand(XRegisterTag, 0);
                }
                else if (i != 0)
                {
                    SaveOutgoingX(0, slots[i - 1]);
                    ReloadOutgoingY(receiver, 0);
                }

                if (plan[i].Default is { } fallback)
                    owner.EmitConstant(fallback, 2);

                owner.EmitConstant(plan[i].Key, 1);
                at = EmitBranchCall(plan[i].Call, at);
            }

            SaveGatherAndRotate(slots);
            at = EmitBranchCall(effect, at);
            owner.EmitOrderedTailMoves([], [], slots.Select((slot, i) => (i, slot)).ToList());
            EmitProtectedProjectionTail(exit, frame, at);

            return true;
        }

        private sealed record CheckedFieldGather(
            Expr.Call Seed,
            Expr.RecordAccess[] Fields,
            Expr.Call Read,
            Expr.Match Check,
            Erlang.Pattern.Variable Value,
            Expr.RecordAccess Receiver,
            NamedGatherInput[] Steps
        );

        private CheckedFieldGather? ReadCheckedFieldGather(IEnumerable<Expr> statements, Erlang.Pattern.Variable input, Erlang.Pattern.Variable context)
        {
            if (statements.ToArray() is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable source, Value: Expr.Call
                    {
                        Arguments: [
                    Expr.RecordAccess { Value: Expr.Variable obj } record, ..]
                    } start
                },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [var unused, Erlang.Pattern.Variable value] },
                    Value: Expr.Call { Arguments: [Expr.Variable forwarded, Expr.RecordAccess receiver] } read
                } match, .. var lookups]
                || obj.Name != input.Name || source.Name != forwarded.Name || !SameRecord(record, receiver)
                || !DistinctBindings(
                    input,
                    context,
                    source,
                    value
                ) || !IndependentVariables(
                    [unused],
                    input,
                    context,
                    source,
                    value
                )
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || start.Arguments.Count >= FirstReservedXRegister || start.Arguments.Any(arg => arg is not Expr.RecordAccess field || !SameRecord(field, record))
                || ReadNamedGather(lookups, 0, arg => arg is Expr.RecordAccess field && SameField(field, receiver)) is not { } steps
                || !IndependentVariables(
                    steps.Select(step => (Erlang.Pattern)step.Output).Append(unused),
                    input,
                    context,
                    source,
                    value
                ))
                return null;

            return new(
                start,
                start.Arguments.Cast<Expr.RecordAccess>().ToArray(),
                read,
                match,
                value,
                receiver,
                steps
            );
        }

        private BeamSourceLocation EmitCheckedFieldGather(
            CheckedFieldGather plan,
            int receiver,
            int pair,
            int invalid,
            bool fresh,
            BeamSourceLocation previous
        )
        {
            for (int i = 0; i < plan.Fields.Length; i++)
            {
                if (fresh && i == 0)
                    owner.EmitTuplePart(0, plan.Fields[i].Index, i);
                else
                    owner.EmitTuplePart(
                        receiver,
                        plan.Fields[i].Index,
                        i,
                        YRegisterTag
                    );
            }

            var at = EmitBranchCall(plan.Seed, previous);
            owner.EmitTuplePart(
                receiver,
                plan.Receiver.Index,
                1,
                YRegisterTag
            );
            at = EmitBranchCall(plan.Read, at);
            SaveOutgoingX(0, pair);
            EmitTupleArityGuard(0, 2, invalid);
            for (int i = 0; i < plan.Steps.Length; i++)
            {
                var step = plan.Steps[i];
                owner.EmitTuplePart(
                    receiver,
                    plan.Receiver.Index,
                    i == 0 ? 0 : 1,
                    YRegisterTag
                );
                if (i != 0)
                    SaveOutgoingX(0, pair - i);

                if (step.Default is { } fallback)
                    owner.EmitConstant(fallback, 2);

                if (i != 0)
                    owner.MoveToX0(XRegisterTag, 1);

                owner.EmitConstant(step.Key, 1);
                at = EmitBranchCall(step.Call, at);
            }

            return at;
        }

        private bool TryEmitCheckedFieldGatherTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                        Body: Expr.Sequence { Items: [.., Expr.Call exit] } block
                    }]
                || ReadCheckedFieldGather(block.Items.SkipLast(1), input, context) is not { } plan
                || !HasDominatingRecordRead(function, 0, plan.Receiver)
                || !MatchesVariables(exit.Arguments, [input, .. plan.Steps.Select(step => step.Output), context, plan.Value])
                || !TryResolveOrdinaryCallTarget(exit, out _) || exit.Arguments.Count >= FirstReservedXRegister)
                return false;

            int invalid = Label();
            int count = plan.Steps.Length;
            int frame = count + function.Arity;
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(0, count);
            SaveOutgoingX(1, count);
            SaveOutgoingX(0, frame - 1);
            var at = EmitCheckedFieldGather(
                plan,
                frame - 1,
                count - 1,
                invalid,
                true,
                location
            );
            owner.EmitTuplePart(
                count - 1,
                1,
                exit.Arguments.Count - 1,
                YRegisterTag
            );
            var moves = new List<(int, int)> { (0, frame - 1), (count + 1, count) };
            for (int i = 1; i < count; i++)
                moves.Add((i, count - 1 - i));

            owner.EmitOrderedTailMoves([(count, 0)], [], moves);
            EmitProtectedProjectionTail(exit, frame, at);
            EmitBinaryDetailBadMatch(invalid, plan.Check, plan.Read);

            return true;
        }
    }
}
