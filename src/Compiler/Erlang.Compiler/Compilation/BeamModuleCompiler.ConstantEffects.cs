using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record EffectArm(
            Term? Constant,
            Expr.Call? First,
            Term? Argument,
            Expr.Call? Tail,
            Term? Last
        );

        private EffectArm? ReadConstantEffect(Expr body)
        {
            if (AttributeLiteral.TryNormalizeConstant(body, out var literal))
            {
                return new(
                    literal,
                    null,
                    null,
                    null,
                    null
                );
            }

            Expr.Call? effect = null;
            Term? value = null;
            if (body is Expr.Sequence { Items: [Expr.Call { Arguments: [var arg] } first, var next] }
                && AttributeLiteral.TryNormalizeConstant(arg, out var argument) && TryResolveOrdinaryCallTarget(first, out _))
            {
                effect = first;
                value = argument;
                body = next;
            }

            return body is Expr.Call { Arguments: [var input] } tail && AttributeLiteral.TryNormalizeConstant(input, out var last)
                && TryResolveOrdinaryCallTarget(tail, out _, allowControlTransfer: true)
                ? new(
                    null,
                    effect,
                    value,
                    tail,
                    last
                )
                : null;
        }

        private void EmitConstantEffect(EffectArm arm)
        {
            if (arm.Constant is not null)
            {
                owner.EmitConstant(arm.Constant, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

                return;
            }

            if (arm.First is null)
            {
                owner.EmitConstant(arm.Last!, 0);
                EmitPreparedTail(arm.Tail!, location);

                return;
            }

            EmitFrameAllocation(0, 0);
            owner.EmitConstant(arm.Argument!, 0);
            var at = EmitBranchCall(arm.First, location);
            owner.EmitConstant(arm.Last!, 0);
            EmitBranchTail(arm.Tail!, 0, at);
        }

        private bool TryEmitGroupedConstantEffects(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 3 || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable x,
                        Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable y] }, Expr.Variable z]
                    } fallback
                }
                || !DistinctBindings(a, b, c) || x.Name != b.Name || y.Name != a.Name || z.Name != c.Name
                || !entries.ContainsKey((fallback.Function, 3)))
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, EffectArm>(Comparer<Atom>.Create(CompareAtoms));
            Atom? pairKey = null;
            EffectArm? pair = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Guard is not null || !row.Patterns.Skip(1).All(IsWildcard) || ReadConstantEffect(row.Body) is not { } plan)
                {
                    return false;
                }

                if (row.Patterns[0] is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable] } && pair is null)
                {
                    pairKey = key;
                    pair = plan;
                }
                else if (row.Patterns[0] is not Erlang.Pattern.Literal { Value: Atom name } || !arms.TryAdd(name, plan))
                {
                    return false;
                }
            }

            if (pairKey is null || pair is null || arms.Count < 2)
            {
                return false;
            }

            int scalar = Label();
            var ordered = arms.Reverse().ToArray();
            var labels = new Dictionary<Atom, int>();
            for (int i = 0; i < ordered.Length; i++)
            {
                var (key, arm) = ordered[i];
                if (arm.Constant is not null && ordered.Skip(i + 1).Any(next => arm.Constant.Equals(next.Value.Constant)))
                {
                    continue;
                }

                int target = Label();
                labels.Add(key, target);
                if (arm.Constant is not null)
                {
                    foreach (var prior in ordered.Take(i).Where(x => arm.Constant.Equals(x.Value.Constant)))
                    {
                        labels.Add(prior.Key, target);
                    }
                }
            }

            int other = Label();
            EmitCheckedPairSelector(pairKey, scalar, other);
            EmitConstantEffect(pair);
            Mark(scalar);
            EmitAtomMatrixSelection(0, other, arms.Keys.Select(key => (key, labels[key])));
            foreach (var group in ordered.GroupBy(entry => labels[entry.Key]).OrderBy(g => g.Key))
            {
                Mark(group.Key);
                EmitConstantEffect(group.Last().Value);
            }

            Mark(other);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(fallback, location);

            return true;
        }
    }
}
