using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Lower constructed terms in evaluation order, with the original cons
        // as representative for an exact reconstruction of a matched head/tail.
        private sealed record CursorValue(int Id = -1, Term? Literal = null);

        private sealed record CursorBuild(CursorValue[] Arguments, bool Pair = false, Expr? Effect = null)
        {
            public int Words => Effect is not null ? 0 : Pair ? ConsHeapWords : Arguments.Length + 1;
        }

        private sealed record CursorExit(
            List<CursorBuild> Steps,
            CursorValue Result,
            Expr.Call? Tail,
            CursorValue? First
        )
        {
            public bool Shares(CursorExit other) =>
                First == other.First && Tail?.Function == other.Tail?.Function && Tail?.Module == other.Tail?.Module
                && Tail?.Module is null && Result == other.Result && Steps.Count == other.Steps.Count
                && Steps.Zip(other.Steps).All(pair => pair.First.Effect is null && pair.Second.Effect is null
                    && pair.First.Pair == pair.Second.Pair && pair.First.Arguments.SequenceEqual(pair.Second.Arguments));
        }

        private sealed class CursorBindings
        {
            public Dictionary<string, CursorValue> Names { get; } = new(StringComparer.Ordinal);

            public Dictionary<(CursorValue, CursorValue), CursorValue> Matched { get; } = [];

            public bool Bind(Erlang.Pattern.Variable variable, int index) =>
                !IsWildcard(variable) && Names.TryAdd(variable.Name, new(index));
        }

        private CursorExit? ReadCursorExit(
            Expr body,
            CursorBindings scope,
            string? selector = null,
            Integer? known = null
        )
        {
            List<CursorBuild> steps = [];

            CursorValue Build(CursorBuild step)
            {
                steps.Add(step);

                return new(-1 - steps.Count);
            }

            CursorValue? Pack(Expr item)
            {
                if (item is Expr.Variable variable)
                {
                    if (known is not null && variable.Name == selector)
                    {
                        return new(Literal: known);
                    }

                    return scope.Names.GetValueOrDefault(variable.Name);
                }
                if (AttributeLiteral.TryNormalizeConstant(item, out var constant))
                {
                    return new(Literal: constant);
                }
                if (item is Expr.Tuple tuple)
                {
                    var arguments = tuple.Items.Select(Pack).ToArray();

                    return arguments.Any(value => value is null) ? null : Build(new(arguments!));
                }
                if (item is Expr.List { Items: var items, Tail: var tail })
                {
                    return Chain(items, tail);
                }
                if (item is Expr.Binary { Operator: ErlangOperators.Append } append)
                {
                    if (AppendPrefix(append.Left) is { } prefix)
                    {
                        return Chain(prefix, append.Right);
                    }

                    return Pack(append.Left) is { } left && Pack(append.Right) is { } right
                        ? Build(new([left, right], Effect: append)) : null;
                }

                return item is Expr.Call { Arguments: [var arg] } call
                    && TryResolveOrdinaryCallTarget(call, out _) && Pack(arg) is { } input
                    ? Build(new([input], Effect: call)) : null;
            }

            CursorValue? Chain(IReadOnlyList<Expr> heads, Expr? tail)
            {
                var fields = heads.Select(Pack).ToArray();
                CursorValue? result = tail is null ? new(Literal: Nil.Value) : Pack(tail);
                if (result is null || fields.Any(value => value is null))
                {
                    return null;
                }

                foreach (var field in fields.Reverse())
                {
                    result = scope.Matched.TryGetValue((field!, result), out var source) ? source
                        : field!.Literal is { } first && result.Literal is { } rest ? new(Literal: new Cons(first, rest))
                        : Build(new([field!, result], Pair: true));
                }

                return result;
            }

            if (body is Expr.Call { Arguments: [var a, var b] } next)
            {
                return TryResolveOrdinaryCallTarget(next, out _) && Pack(a) is { } first && Pack(b) is { } second
                    ? new(
                        steps,
                        second,
                        next,
                        first
                    ) : null;
            }

            return body is Expr.Tuple && Pack(body) is { } value ? new(
                steps,
                value,
                null,
                null
            ) : null;
        }

        private Action? PlanCursorExit(CursorExit exit, Action? project = null)
        {
            // Number temporary results separately from physical X registers.
            // At each call boundary keep only values used by later groups.
            var code = new List<Action>();
            var last = new Dictionary<int, int>();
            int count = exit.Steps.Count;

            void Use(CursorValue value, int at)
            {
                if (value.Literal is null)
                {
                    last[value.Id] = at;
                }
            }

            for (int i = 0; i < count; ++i)
            {
                foreach (var argument in exit.Steps[i].Arguments)
                {
                    Use(argument, i);
                }
            }
            Use(exit.Result, count);
            if (exit.First is { } first)
            {
                Use(first, count);
            }

            if (last.ContainsKey(int.MaxValue))
            {
                return null;
            }
            var x = last.Keys.Where(id => id >= 0).ToDictionary(id => id);
            var y = new Dictionary<int, int>();
            var at = location;
            bool framed = false;

            Action Read(CursorValue value)
            {
                if (value.Literal is { } literal)
                {
                    return () => owner.LiteralOperand(literal);
                }
                if (!x.ContainsKey(value.Id) && y.TryGetValue(value.Id, out int saved))
                {
                    return () => owner.Operand(YRegisterTag, saved);
                }
                int register = x[value.Id];

                return () => owner.Operand(XRegisterTag, register);
            }

            bool MoveCursor(CursorValue value, int target, HashSet<int> protectedInputs)
            {
                if (value.Literal is null && x.TryGetValue(value.Id, out int source) && source == target)
                {
                    return true;
                }
                if (protectedInputs.Contains(target))
                {
                    return false;
                }

                var read = Read(value);
                code.Add(() =>
                {
                    owner.instructions.WriteByte(Move);
                    read();
                    owner.Operand(XRegisterTag, target);
                });

                return true;
            }

            int start = 0;
            while (start < count)
            {
                int end = exit.Steps.FindIndex(start, step => step.Effect is not null);
                bool call = end >= 0;
                end = call ? end : count;
                int heap = exit.Steps.Skip(start).Take(end - start).Sum(step => step.Words);
                int live = x.Values.DefaultIfEmpty(-1).Max() + 1;
                var untilCall = new Dictionary<int, int>();
                if (call && !framed)
                {
                    var saved = x.Keys.Where(id => last[id] > end).OrderBy(id => last[id]).ThenBy(id => id).ToArray();
                    // An entry argument may still serve as a call operand
                    // after a copy was made for the continuation.
                    for (int i = start; i <= end; ++i)
                    {
                        foreach (var argument in exit.Steps[i].Arguments)
                        {
                            if (saved.Contains(argument.Id))
                            {
                                untilCall[argument.Id] = i;
                            }
                        }
                    }
                    if (untilCall.Count > 0 && exit.Tail is null && exit.Steps.Skip(end + 1).All(step => step.Effect is null
                        || step.Arguments.All(value => !saved.Contains(value.Id))))
                    {
                        saved = saved.OrderDescending().ToArray();
                    }
                    code.Add(() => EmitFrameAllocation(live, saved.Length, heap));
                    for (int i = 0; i < saved.Length; ++i)
                    {
                        int slot = i;
                        int source = x[saved[i]];
                        y.Add(saved[i], slot);
                        code.Add(() => SaveOutgoingX(source, slot));
                        if (!untilCall.ContainsKey(saved[i]))
                        {
                            x.Remove(saved[i]);
                        }
                    }
                    framed = true;
                }
                else if (heap != 0)
                {
                    code.Add(() => EmitOwnedRecordHeap(heap, live));
                }

                if (start == 0 && project is not null)
                {
                    code.Add(project);
                }

                for (int i = start; i < end; ++i)
                {
                    var step = exit.Steps[i];
                    var fields = step.Arguments.Select(Read).ToArray();
                    foreach (int old in x.Keys.Where(id => untilCall.GetValueOrDefault(id, last[id]) <= i).ToArray())
                    {
                        x.Remove(old);
                    }
                    int result = -2 - i;
                    int target = exit.Tail is not null && result == exit.Result.Id ? 1 : 0;
                    while (x.ContainsValue(target))
                    {
                        ++target;
                    }
                    x.Add(result, target);
                    code.Add(() =>
                    {
                        if (step.Pair)
                        {
                            owner.instructions.WriteByte(PutList);
                            fields[0]();
                            fields[1]();
                            owner.Operand(XRegisterTag, target);
                        }
                        else
                        {
                            owner.EmitTupleHeader(XRegisterTag, fields.Length, target);
                            foreach (var field in fields)
                            {
                                field();
                            }
                        }
                    });
                }

                if (!call)
                {
                    break;
                }
                var operation = exit.Steps[end];
                var args = operation.Arguments;
                for (int i = args.Length - 1; i >= 0; --i)
                {
                    if (!MoveCursor(args[i], i, args.Take(i).Where(value => x.ContainsKey(value.Id))
                        .Select(value => x[value.Id]).ToHashSet()))
                    {
                        return null;
                    }
                }
                if (x.Keys.Any(id => last[id] > end && !y.ContainsKey(id)))
                {
                    return null;
                }
                x.Clear();
                x.Add(-2 - end, 0);
                var dead = y.Keys.Where(id => last[id] <= end).ToArray();
                if (dead.Any(id => y[id] >= dead.Length))
                {
                    return null;
                }
                if (dead.Length != 0)
                {
                    y = y.Where(kv => last[kv.Key] > end).ToDictionary(kv => kv.Key, kv => kv.Value - dead.Length);
                    int remaining = y.Count;
                    code.Add(() => EmitRangeTrim(dead.Length, remaining));
                }

                code.Add(() =>
                {
                    if (operation.Effect is Expr.Call inner)
                    {
                        at = EmitBranchCall(inner, at);
                    }
                    else
                    {
                        owner.EmitArithmeticLine(((Expr.Binary)operation.Effect!).SourceLine, ref at);
                        Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                    }
                });
                start = end + 1;
            }

            if (exit.Tail is { } tail)
            {
                if (!MoveCursor(exit.Result, 1, x.TryGetValue(exit.First!.Id, out int firstInput) ? [firstInput] : [])
                    || !MoveCursor(exit.First!, 0, []))
                {
                    return null;
                }
                code.Add(() =>
                {
                    if (framed)
                    {
                        EmitBranchTail(tail, y.Count, at);
                    }
                    else
                    {
                        EmitPreparedTail(tail, at);
                    }
                });
            }
            else
            {
                if (!MoveCursor(exit.Result, 0, []))
                {
                    return null;
                }
                code.Add(() =>
                {
                    if (framed)
                    {
                        owner.EmitFrameReturn(y.Count);
                    }
                    else
                    {
                        owner.instructions.WriteByte(Return);
                    }
                });
            }

            return () => code.ForEach(action => action());
        }
    }
}
