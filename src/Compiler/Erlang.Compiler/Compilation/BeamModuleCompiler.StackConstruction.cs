using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A matched stack prefix is live on every mismatch edge. The last
        // extraction can finally reuse the stack register. Keep each captured
        // value until its final consumer, including nested tuple/list builders.
        private Action<int>? PlanStackConstruction(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is not (Expr.Tuple or Expr.List))
            {
                return null;
            }

            int width = plan.Target.Arguments.Count;
            var references = new Dictionary<string, int>(StringComparer.Ordinal);
            int words = ConsHeapWords;

            bool Scan(Expr value)
            {
                if (value is Expr.Variable variable)
                {
                    references[variable.Name] = references.GetValueOrDefault(variable.Name) + 1;

                    return true;
                }

                if (TryFoldSourceConstant(value, out _))
                {
                    return true;
                }

                if (value is Expr.Tuple tuple)
                {
                    words += tuple.Items.Count + 1;

                    return tuple.Items.All(Scan);
                }

                if (value is Expr.List list)
                {
                    words += list.Items.Count * ConsHeapWords;

                    return list.Items.All(Scan) && (list.Tail is null || Scan(list.Tail));
                }

                return false;
            }

            if (!Scan(plan.Result) || references.Count == 0 || references.Count + width >= FirstReservedXRegister
                || references.Keys.Except(plan.Values.Select(item => item.Name)).Any())
            {
                return null;
            }

            int size = plan.Values.Length;
            int tail = size == 1 ? 3 : references.ContainsKey(plan.Values[0].Name) ? width : 2;
            int output = tail == 2 ? 3 : size == 1 ? 0 : 2;
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            var reads = new List<(int From, int? Head, int Tail)>();
            int live = width;
            int from = 3;
            for (int i = 0; i < size; i++)
            {
                var variable = plan.Values[i];
                bool last = i + 1 == size;
                bool used = references.ContainsKey(variable.Name);
                int? field = null;
                if (used)
                {
                    field = size == 1 ? 0 : i == 0 ? 2 : last ? 3 : live++;
                    inputs.Add(variable.Name, field.Value);
                }

                if (i == 0 && !last && used)
                {
                    live++;
                }

                int rest = last && !used && tail == width ? 3 : tail;
                reads.Add((from, field, rest));
                from = rest;
            }

            var root = from;
            // Each constructor in a linear chain has at most one dynamic
            // child constructor. Do not clobber a value still needed outside it.
            var builders = new List<Action>();

            Action? Operand(Expr expression)
            {
                if (expression is Expr.Variable variable)
                {
                    int register = inputs[variable.Name];
                    references[variable.Name]--;

                    return () => owner.Operand(XRegisterTag, register);
                }

                return TryFoldSourceConstant(expression, out var term) ? () => owner.LiteralOperand(term) : null;
            }

            bool CanWrite() => inputs.All(pair => pair.Value != output || references[pair.Key] == 0);

            bool Construct(Expr expression)
            {
                if (expression is Expr.Tuple tuple)
                {
                    var args = new List<Action>();
                    bool nested = false;
                    foreach (var field in tuple.Items)
                    {
                        if (field is Expr.Variable variable && inputs[variable.Name] == output
                            && tuple.Items.Any(x => x is Expr.List or Expr.Tuple && !TryFoldSourceConstant(x, out _)))
                        {
                            return false;
                        }

                        if (Operand(field) is { } argument)
                        {
                            args.Add(argument);
                        }
                        else if (!nested && Construct(field))
                        {
                            nested = true;
                            args.Add(() => owner.Operand(XRegisterTag, output));
                        }
                        else
                        {
                            return false;
                        }
                    }

                    builders.Add(() =>
                    {
                        owner.EmitTupleHeader(XRegisterTag, args.Count, output);
                        foreach (var emit in args)
                        {
                            emit();
                        }
                    });

                    return CanWrite();
                }

                if (expression is not Expr.List { Items.Count: > 0 } list)
                {
                    return false;
                }

                Action? suffix = list.Tail is null ? () => owner.LiteralOperand(Nil.Value) : Operand(list.Tail);
                if (suffix is null)
                {
                    return false;
                }

                foreach (var x in list.Items.Reverse())
                {
                    var rest = suffix;
                    if (Operand(x) is not { } value || !CanWrite())
                    {
                        return false;
                    }

                    builders.Add(() =>
                    {
                        owner.instructions.WriteByte(PutList);
                        value();
                        rest();
                        owner.Operand(XRegisterTag, output);
                    });
                    suffix = () => owner.Operand(XRegisterTag, output);
                }

                return true;
            }

            if (!Construct(plan.Result))
            {
                return null;
            }

            return failure =>
            {
                for (int i = 0; i < size; i++)
                {
                    var read = reads[i];
                    if (i > 0 || !values)
                    {
                        owner.EmitNonemptyList(read.From, failure);
                    }

                    if (i == size - 1)
                    {
                        EmitOwnedRecordHeap(words, live);
                    }

                    if (read.Head is int item)
                    {
                        owner.EmitListParts(
                            read.From,
                            XRegisterTag,
                            item,
                            XRegisterTag,
                            read.Tail
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, read.From);
                        owner.Operand(XRegisterTag, read.Tail);
                    }
                }

                foreach (var build in builders)
                {
                    build();
                }

                owner.Op(PutList, XRegisterTag, output);
                owner.Operand(XRegisterTag, root);
                owner.Operand(XRegisterTag, 3);
                var head = (Expr.Call)plan.Target.Arguments[0];
                if (size > 1)
                {
                    owner.EmitCallLine(head, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }

                EmitStackHead(
                    head,
                    size == 1 ? 2 : 0,
                    states && size == 1,
                    size == 1
                );
                if (plan.Key is not null)
                {
                    owner.EmitConstant(plan.Key, 1);
                }

                EmitPreparedTail(plan.Target, location);
            };
        }
    }
}
