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
            (Expr.Call Call, string Source)? element = null;
            bool valid = true;

            Expr Scan(Expr value)
            {
                if (value is Expr.Variable variable)
                {
                    references[variable.Name] = references.GetValueOrDefault(variable.Name) + 1;

                    return value;
                }

                if (TryFoldSourceConstant(value, out var constant))
                {
                    return new Expr.Literal(constant);
                }

                if (value is Expr.Tuple tuple)
                {
                    return tuple with { Items = tuple.Items.Select(Scan).ToArray() };
                }

                if (value is Expr.List list)
                {
                    return list with
                    {
                        Items = list.Items.Select(Scan).ToArray(),
                        Tail = list.Tail is null ? null : Scan(list.Tail)
                    };
                }

                if (element is null && value is Expr.Call
                    {
                        Function: AutoImportNames.Element,
                        Arguments: [Expr.Literal { Value: Integer }, Expr.Variable source]
                    } call && owner.ResolvesErlangBif(call))
                {
                    element = (call, source.Name);

                    return Scan(source);
                }

                valid = false;

                return value;
            }

            var action = Scan(plan.Result);
            if (!valid || references.Count == 0 || references.Count + width >= FirstReservedXRegister
                || references.Keys.Except(plan.Values.Select(item => item.Name)).Any()
                || element is { } fieldRead && references[fieldRead.Source] != 1)
            {
                return null;
            }

            int size = plan.Values.Length;
            int tail = size == 1 ? plan.Key is null ? 3 : 1 : references.ContainsKey(plan.Values[0].Name) ? width : 2;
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
            // The next state, tag, remaining stack and unread input
            // stay live while nested constructors consume the matched
            // values. Their freed registers can be reused at the last use.
            var reserved = new List<int> { root, 1, size == 1 ? 2 : 0 };
            reserved.AddRange(Enumerable.Range(4, width - 4));
            var build = ReadCallArgumentConstructions(
                [action],
                -1,
                new Dictionary<string, int>(),
                inputs: inputs,
                reservedRegisters: reserved
            );
            if (build is not { Loads.Count: 0, Constants.Count: 0, Constructions.Count: > 0 })
            {
                return null;
            }

            int output = build.Constructions[^1].Register;
            int words = build.Constructions.Sum(item => item.HeapWords) + ConsHeapWords;

            return failure =>
            {
                for (int i = 0; i < size; i++)
                {
                    var read = reads[i];
                    if (i > 0 || !values)
                    {
                        owner.EmitNonemptyList(read.From, failure);
                    }

                    if (element is null && i == size - 1)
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

                if (element is { } project)
                {
                    int register = inputs[project.Source];
                    EmitStackElement(
                        project.Call,
                        XRegisterTag,
                        register,
                        register,
                        location
                    );
                    EmitOwnedRecordHeap(words, live);
                }

                EmitCallArgumentConstructions(build with { Moves = [] }, -1, heapChecked: true);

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
