using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPropertyListTail(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: var args, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.List { Tail: null, Items: { Count: > 0 } pairs } },
                        .., Expr.Call { Arguments: [Expr.Variable first, ..] } tail]
                    } sequence
                }]
                || !IndependentVariables(args, binding) || IsWildcard(binding) || first.Name != binding.Name
                || !TryResolveOrdinaryCallTarget(tail, out _) || sequence.Items.Count is not (2 or 3))
            {
                return false;
            }

            var parameters = args.Cast<Erlang.Pattern.Variable>().ToArray();
            var slots = parameters.Select((item, index) => (item, index)).Where(pair => !IsWildcard(pair.item))
                .ToDictionary(pair => pair.item.Name, pair => pair.index, StringComparer.Ordinal);
            var live = new HashSet<int>();
            var items = new List<(Term Key, int Value)>();
            foreach (var pair in pairs)
            {
                if (pair is not Expr.Tuple { Items: [Expr.Literal key, Expr.Variable value] }
                    || !slots.TryGetValue(value.Name, out int register) || !live.Add(register))
                {
                    return false;
                }

                items.Add((key.Value, register));
            }

            Expr.Tuple? tuple = null;
            int retained = tail.Arguments.Count - 1;
            if (sequence.Items.Count == 3)
            {
                if (sequence.Items[1] is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var record }
                    || tail.Arguments is not [_, Expr.Variable other] || other.Name != output.Name
                    || !DistinctBindings(binding, output) || slots.ContainsKey(output.Name))
                {
                    return false;
                }

                tuple = record switch
                {
                    Expr.RecordConstruction { Wildcard: null } construction => RecordExpressions.Create(construction),
                    Expr.Tuple direct => direct,
                    _ => null
                };
                if (tuple is null)
                {
                    return false;
                }

                bool dynamicField = false;
                foreach (var field in tuple.Items)
                {
                    if (field is Expr.Literal)
                    {
                        continue;
                    }
                    if (field is not Expr.Variable variable || !slots.TryGetValue(variable.Name, out int input) || !live.Add(input))
                    {
                        return false;
                    }

                    dynamicField = true;
                }
                if (!dynamicField || !live.Contains(0) || !live.Contains(1) || items.Any(pair => pair.Value < 2))
                {
                    return false;
                }
            }
            else
            {
                for (int i = 0; i < retained; i++)
                {
                    if (tail.Arguments[i + 1] is not Expr.Variable value || !slots.TryGetValue(value.Name, out int input)
                        || input != i || !live.Add(i))
                    {
                        return false;
                    }
                }
            }

            // Construct pure cons cells from the tail. Each new SSA value gets the lowest free X
            // after the last use of its inputs. A free outgoing register takes priority at a call.
            int heap = items.Count * (3 + ConsHeapWords) + (tuple is null ? 0 : tuple.Items.Count + 1);
            EmitOwnedRecordHeap(heap, live.Max() + 1);
            int? rest = null;
            foreach (var (key, input) in items.AsEnumerable().Reverse())
            {
                live.Remove(input);
                int pair = FirstFree();
                owner.EmitTupleHeader(XRegisterTag, 2, pair);
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, input);
                if (rest is int old)
                {
                    live.Remove(old);
                }

                int next = FirstFree();
                EmitBranchCons(() => owner.Operand(XRegisterTag, pair), rest, next);
                live.Add(next);
                rest = next;
            }

            int list = rest!.Value;
            if (tuple is not null)
            {
                owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 1);
                foreach (var field in tuple.Items)
                {
                    if (field is Expr.Literal literal)
                    {
                        owner.LiteralOperand(literal.Value);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, slots[((Expr.Variable)field).Name]);
                    }
                }

                owner.MoveToX0(XRegisterTag, list);
            }
            else
            {
                if (list != retained)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        list,
                        XRegisterTag,
                        retained
                    );
                }
                for (int i = retained; i > 0; i--)
                {
                    owner.Op(Swap, XRegisterTag, i - 1);
                    owner.Operand(XRegisterTag, i);
                }
            }

            EmitPreparedTail(tail, location);

            return true;

            int FirstFree()
            {
                int result = 0;
                while (live.Contains(result))
                {
                    result++;
                }

                return result;
            }
        }
    }
}
