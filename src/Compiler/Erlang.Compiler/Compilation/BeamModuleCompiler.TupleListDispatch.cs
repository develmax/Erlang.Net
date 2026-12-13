using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleListCall(
            Atom Tag,
            Expr.Call? Prefix,
            Expr.Call Call,
            Term Constant
        );

        private bool TryEmitTupleListDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable retained, Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable parameter, Expr.Literal literal,
                        Expr.List { Items: [Expr.Variable original], Tail: null }]
                    } fallback
                }]
                || !DistinctBindings(retained, input) || parameter.Name != retained.Name || original.Name != input.Name
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, TupleListCall>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] members }]
                    }
                    || !IndependentVariables(members.Skip(1), context) || IsWildcard(context) || members.Skip(1).Any(IsWildcard))
                {
                    return false;
                }

                var fields = members.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                Expr.Call? prefix = null;
                Expr body = clause.Body;
                if (body is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call transform }, var tail] })
                {
                    if (fields.Length < 2 || !DistinctBindings([context, result, .. fields])
                        || !MatchesVariables(transform.Arguments, fields[^1]) || !TryResolveOrdinaryCallTarget(transform, out _))
                    {
                        return false;
                    }
                    fields = [result, .. fields.SkipLast(1)];
                    prefix = transform;
                    body = tail;
                }

                if (body is not Expr.Call
                    {
                        Arguments: [Expr.Variable source, Expr.Literal format,
                        Expr.List { Items: var values, Tail: null }]
                    } call || source.Name != context.Name
                    || !MatchesVariables(values, fields) || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                if (!groups.TryGetValue(members.Count, out var alternatives))
                {
                    groups.Add(members.Count, alternatives = new(Comparer<Atom>.Create(CompareAtoms)));
                }
                if (!alternatives.TryAdd(tag, new(
                    tag,
                    prefix,
                    call,
                    format.Value
                )))
                {
                    return false;
                }
            }

            if (groups.Count < 2 || !groups.Values.Any(group => group.Count > 1))
            {
                return false;
            }

            var cases = groups.Reverse().Select(pair => (Arity: pair.Key, Start: Label(),
                Arms: pair.Value.Values.Reverse().Select(arm => (Action: arm, Target: pair.Value.Count == 1 ? 0 : Label())).ToArray()))
                .ToArray();
            int other = Label();
            owner.EmitTupleArityDispatch(other, cases.Reverse().Select(group => (group.Arity, group.Start)).ToArray(), register: 1);
            foreach (var group in cases)
            {
                Mark(group.Start);
                bool shared = group.Arms.Length > 1;
                owner.EmitTuplePart(1, 0, 2);
                if (shared)
                {
                    for (int i = 1; i < group.Arity; i++)
                    {
                        owner.EmitTuplePart(1, i, i + 2);
                    }
                    owner.EmitMembershipSelect(2, other, group.Arms.Reverse().Select(arm => ((Term)arm.Action.Tag, arm.Target)));
                }
                foreach (var (arm, target) in group.Arms)
                {
                    if (shared)
                    {
                        Mark(target);
                    }
                    else
                    {
                        owner.EmitAtomTest(2, arm.Tag.Name, other);
                    }
                    EmitTupleListBody(arm, group.Arity - 1, shared);
                }
            }
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 2);
            owner.EmitConstant(literal.Value, 1);
            EmitPreparedTail(fallback, location);

            return true;
        }

        private void EmitTupleListBody(TupleListCall arm, int count, bool shared)
        {
            int words = count * ConsHeapWords;
            if (arm.Prefix is null)
            {
                EmitOwnedRecordHeap(words, shared ? count + 3 : 2);
                if (!shared)
                {
                    for (int i = 1; i <= count; i++)
                    {
                        owner.EmitTuplePart(1, i, i == count ? 1 : i + 1);
                    }
                }
                for (int i = count; i > 0; i--)
                {
                    int register = shared ? i + 2 : i == count ? 1 : i + 1;
                    EmitBranchCons(() => owner.Operand(XRegisterTag, register), i == count ? null : 1, i == 1 ? 2 : 1);
                }
                owner.EmitConstant(arm.Constant, 1);
                EmitPreparedTail(arm.Call, location);

                return;
            }

            int slots = shared ? count : 2;
            if (shared)
            {
                EmitFrameAllocation(count + 3, slots);
                for (int i = 0; i < count - 1; i++)
                {
                    SaveOutgoingX(i + 3, i);
                }
                SaveOutgoingX(0, count - 1);
                owner.MoveToX0(XRegisterTag, count + 2);
            }
            else
            {
                EmitBranchFrame(2, 0);
                owner.EmitTuplePart(1, count, 0);
            }
            var at = EmitBranchCall(arm.Prefix, location);
            EmitOwnedRecordHeap(words, 1);
            if (!shared)
            {
                for (int i = 1; i < count; i++)
                {
                    owner.EmitTuplePart(
                        0,
                        i,
                        i,
                        YRegisterTag
                    );
                }
            }
            for (int i = count - 1; i > 0; i--)
            {
                int register = shared ? i - 1 : i;
                EmitBranchCons(() => owner.Operand(shared ? YRegisterTag : XRegisterTag, register),
                    i == count - 1 ? null : shared ? 1 : i + 1, shared ? 1 : i);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
            owner.EmitConstant(arm.Constant, 1);
            ReloadOutgoingY(slots - 1, 0);
            EmitBranchTail(arm.Call, slots, at);
        }
    }
}
