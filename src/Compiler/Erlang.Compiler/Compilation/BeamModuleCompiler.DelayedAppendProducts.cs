using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Source evaluation has completed before this region. Only pure
        // constructors may be delayed across creation of a suffix.
        private Action? PlanDelayedProducts(
            Expr body,
            Dictionary<string, ProductValue> bindings,
            Dictionary<Expr.Call, ProductValue> calls,
            bool prepend
        )
        {
            var nodes = new List<ProductValue>();
            var inputs = bindings.Values.Concat(calls.Values).ToArray();
            int first = prepend ? 1 : 0;
            var nil = new ProductValue { Literal = Nil.Value };
            if (Read(body) is not { } output || nodes.Count == 0 || output != nodes[^1]
                || inputs.Any(item => item.Last < 0))
            {
                return null;
            }

            output.Last = nodes.Count;
            var occupied = inputs.Where(item => item.X >= 0).ToList();
            foreach (var node in nodes)
            {
                occupied.RemoveAll(item => item.Last <= node.Start);
                int x = first;
                while (occupied.Any(item => item.X == x))
                {
                    x++;
                }
                if (x >= FirstReservedXRegister)
                {
                    return null;
                }
                node.X = x;
                occupied.Add(node);
            }
            if (output.X != first)
            {
                return null;
            }

            int words = nodes.Sum(value => value.Words) + (prepend ? ConsHeapWords : 0);
            int live = Math.Max(first, inputs.Select(item => item.X + 1).DefaultIfEmpty().Max());

            return () =>
            {
                EmitOwnedRecordHeap(words, live);
                foreach (var node in nodes)
                {
                    if (node.ConsCell)
                    {
                        owner.instructions.WriteByte(PutList);
                    }
                    else
                    {
                        owner.EmitTupleHeader(XRegisterTag, node.Uses.Length, node.X);
                    }

                    foreach (var source in node.Uses)
                    {
                        if (source.Literal is { } constant)
                        {
                            owner.LiteralOperand(constant);
                        }
                        else if (source.Y >= 0)
                        {
                            owner.Operand(YRegisterTag, source.Y);
                        }
                        else
                        {
                            owner.Operand(XRegisterTag, source.X);
                        }
                    }
                    if (node.ConsCell)
                    {
                        owner.Operand(XRegisterTag, node.X);
                    }
                }

                if (prepend)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, first), 0, 0);
                }
            };

            ProductValue Add(bool cons, params ProductValue[] uses)
            {
                var node = new ProductValue { Start = nodes.Count, ConsCell = cons, Uses = uses };
                foreach (var input in uses)
                {
                    input.Last = node.Start;
                }
                nodes.Add(node);

                return node;
            }

            ProductValue? Read(Expr expression)
            {
                if (expression is Expr.Variable name)
                {
                    return bindings.GetValueOrDefault(name.Name);
                }
                if (expression is Expr.Call call)
                {
                    return calls.GetValueOrDefault(call);
                }
                if (TryFoldSourceConstant(expression, out var literal))
                {
                    return new ProductValue { Literal = literal };
                }
                if (expression is Expr.Tuple tuple)
                {
                    return Fields(tuple) is { } items ? Add(false, items) : null;
                }
                if (expression is Expr.List list)
                {
                    return Chain(list.Items, list.Tail);
                }

                return expression is Expr.Binary { Operator: ErlangOperators.Append } append
                    && AppendPrefix(append.Left) is { } prefix ? Chain(prefix, append.Right) : null;
            }

            ProductValue[]? Fields(Expr.Tuple tuple)
            {
                var uses = new ProductValue[tuple.Items.Count];
                // A tuple field built from already available values may
                // stay in the parent constructor until an append operand
                // has been materialized. Preserve source order for all
                // nested work and delay only the allocation itself.
                var deferred = new List<(int Index, ProductValue[] Fields)>();
                bool append = ReferenceEquals(tuple, body) && calls.Count == 0
                    && tuple.Items.Any(field => field is Expr.Binary { Operator: ErlangOperators.Append });
                for (int i = 0; i < uses.Length; i++)
                {
                    if (append && tuple.Items[i] is Expr.Tuple nested && !TryFoldSourceConstant(nested, out _))
                    {
                        if (Fields(nested) is not { } fields)
                        {
                            return null;
                        }

                        deferred.Add((i, fields));
                    }
                    else if (Read(tuple.Items[i]) is { } item)
                    {
                        uses[i] = item;
                    }
                    else
                    {
                        return null;
                    }
                }

                foreach (var (index, fields) in deferred)
                {
                    uses[index] = Add(false, fields);
                }

                return uses;
            }

            ProductValue? Chain(IReadOnlyList<Expr> items, Expr? tail)
            {
                // Evaluate the fields of each tuple in source order but sink
                // the outer tuple allocation to its use by the cons cell.
                var pending = new List<(ProductValue? Ready, ProductValue[]? Deferred)>();
                foreach (var item in items)
                {
                    if (item is Expr.Tuple tuple && !TryFoldSourceConstant(tuple, out _))
                    {
                        if (Fields(tuple) is not { } fields)
                        {
                            return null;
                        }
                        pending.Add((null, fields));
                    }
                    else if (Read(item) is { } value)
                    {
                        pending.Add((value, null));
                    }
                    else
                    {
                        return null;
                    }
                }

                var result = tail is null ? nil : Read(tail);
                if (result is null)
                {
                    return null;
                }
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    var item = pending[i];
                    var head = item.Ready ?? Add(false, item.Deferred!);
                    result = head.Literal is { } h && result.Literal is { } t
                        ? new ProductValue { Literal = new Cons(h, t) }
                        : Add(true, head, result);
                }

                return result;
            }
        }

        private bool TryEmitDelayedAppendProducts(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Body: Expr.Tuple body } row]
                || !IndependentVariables(row.Patterns) || row.Patterns.Any(IsWildcard)
                || !LocalFunctionEntries.Walk(body).Any(expression => expression is Expr.Binary
                { Operator: ErlangOperators.Append, Left: Expr.List { Tail: null } }))
            {
                return false;
            }

            var bindings = row.Patterns.Cast<Erlang.Pattern.Variable>().Select((p, i) => (p.Name, Index: i))
                .ToDictionary(pair => pair.Name, pair => new ProductValue { X = pair.Index }, StringComparer.Ordinal);
            if (PlanDelayedProducts(
                body,
                bindings,
                [],
                false
            ) is not { } emit)
            {
                return false;
            }

            emit();
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
