using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The only dynamic operand occurs once. All remaining operands are
        // closed, so each constructor can consume the previous destination.
        private sealed record ValueLayer(Term?[]? Tuple)
        {
            internal int Words => Tuple is null ? ConsHeapWords : Tuple.Length + 1;
        }

        private static ValueLayer[]? ReadValueLayers(Expr expression, Erlang.Pattern.Variable input)
        {
            var layers = new List<ValueLayer>();
            if (expression is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable intermediate, Value: var first }, var rest
                ]
                })
            {
                if (!DistinctBindings(input, intermediate) || !Read(ExpandStackRecords(first), input.Name))
                {
                    return null;
                }

                input = intermediate;
                expression = rest;
            }

            return Read(ExpandStackRecords(expression), input.Name) && layers.Count > 0 ? layers.ToArray() : null;

            bool Read(Expr value, string name)
            {
                if (value is Expr.Variable variable)
                {
                    return variable.Name == name;
                }

                if (value is Expr.List { Items: [var item], Tail: null } && Read(item, name))
                {
                    layers.Add(new ValueLayer(Tuple: null));

                    return true;
                }

                if (value is not Expr.Tuple product)
                {
                    return false;
                }

                bool dynamicItem = false;
                Term?[] fields = new Term?[product.Items.Count];
                for (int i = 0; i < fields.Length; i++)
                {
                    if (TryFoldSourceConstant(product.Items[i], out var constant))
                    {
                        fields[i] = constant;
                    }
                    else if (!dynamicItem && Read(product.Items[i], name))
                    {
                        dynamicItem = true;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (!dynamicItem)
                {
                    return false;
                }

                layers.Add(new ValueLayer(fields));

                return true;
            }
        }

        private void EmitValueLayers(ValueLayer[] layers, int source, int destination)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                int target = i + 1 == layers.Length ? destination : 0;
                if (layers[i].Tuple is { } fields)
                {
                    owner.EmitTupleHeader(XRegisterTag, fields.Length, target);
                    foreach (var value in fields)
                    {
                        if (value is null)
                        {
                            owner.Operand(XRegisterTag, source);
                        }
                        else
                        {
                            owner.LiteralOperand(value);
                        }
                    }
                }
                else
                {
                    EmitFormatCons(
                        XRegisterTag,
                        source,
                        null,
                        0,
                        target
                    );
                }

                source = target;
            }
        }

        private sealed record ProjectedProduct(ValueLayer[] Layers, List<Atom> Tags, Expr.Call? Exit);

        private bool TryEmitProjectedProducts(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.Clauses.Count < 3 || !CanEmitClosedTryTuple(function))
            {
                return false;
            }

            var literals = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            var rows = new SortedDictionary<Atom, ProjectedProduct>(AtomDispatchOrder);
            bool constructed = false;
            foreach (var clause in function.Clauses)
            {
                if (clause.Guard is not null)
                {
                    return false;
                }

                if (clause.Patterns is [Erlang.Pattern.Literal { Value: Atom atom }]
                    && TryFoldSourceConstant(ExpandStackRecords(clause.Body), out var result) && literals.TryAdd(atom, result))
                {
                    continue;
                }

                if (clause.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var operand] }])
                {
                    return false;
                }

                Atom? nested = null;
                if (operand is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, var field] })
                {
                    nested = inner;
                    operand = field;
                }

                Expr body = clause.Body;
                Expr.Call? exit = null;
                if (body is Expr.Call { Function: AutoImportNames.Exit or AutoImportNames.Throw, Arguments: [var reason] } call
                    && owner.ResolvesErlangBif(call))
                {
                    body = reason;
                    exit = call;
                }

                if (operand is not Erlang.Pattern.Variable value || IsWildcard(value) || ReadValueLayers(body, value) is not { } layers)
                {
                    return false;
                }

                constructed |= body is Expr.RecordConstruction or Expr.Sequence;
                if (rows.TryGetValue(key, out var existing))
                {
                    if (nested is null || existing.Tags.Count == 0 || existing.Tags.Contains(nested)
                        || exit is not null || existing.Exit is not null || existing.Layers.Length != layers.Length
                        || existing.Layers.Where((old, i) => old.Tuple is { } fields
                            ? layers[i].Tuple is not { } next || !Enumerable.SequenceEqual(fields, next)
                            : layers[i].Tuple is not null).Any())
                    {
                        return false;
                    }

                    existing.Tags.Add(nested);
                }
                else
                {
                    rows.Add(key, new ProjectedProduct(layers, nested is null ? [] : [nested], exit));
                }
            }

            if (!constructed || rows.Count == 0 || literals.Count == 1 || rows.Values.All(r => r.Layers.Length < 2)
                || rows.Values.Any(r => r.Tags.Count == 1)
                || rows.Count == 1 && (literals.Count == 0 || rows.Values.First().Tags.Count != 0))
            {
                return false;
            }

            int scalar = literals.Count > 0 ? Label() : failure;
            EmitProjectionTest(IsTuple, 0, scalar);
            if (rows.Count == 1)
            {
                var entry = rows.First();
                EmitDetailRecordTest(
                    0,
                    2,
                    entry.Key,
                    failure,
                    TupleTypeBits
                );
                EmitProduct(entry.Value, 0);
            }
            else
            {
                EmitProjectionTest(TestArity, 0, failure);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                var blocks = rows.Reverse().Select(row => (row.Key, row.Value, Entry: Label())).ToArray();
                EmitLiteralBranches(1, failure, blocks.Select(item => ((Term)item.Key, item.Entry)).ToArray());
                foreach (var (_, row, entry) in blocks)
                {
                    Mark(entry);
                    EmitProduct(row, 2);
                }
            }

            if (literals.Count > 0)
            {
                Mark(scalar);
                var constants = literals.Reverse().Select(row => (row.Key, row.Value, Entry: Label())).ToArray();
                EmitLiteralBranches(0, failure, constants.Select(item => ((Term)item.Key, item.Entry)).ToArray());
                foreach (var (_, value, entry) in constants)
                {
                    Mark(entry);
                    owner.EmitLiteralReturn(value);
                }
            }

            return true;

            void EmitProduct(ProjectedProduct row, int source)
            {
                if (row.Tags.Count > 0)
                {
                    owner.EmitTupleCheck(source, 2, failure);
                    owner.EmitTuplePart(source, 0, 1);
                    int common = Label();
                    EmitLiteralBranches(1, failure, row.Tags.Select(tag => ((Term)tag, common)).ToArray());
                    Mark(common);
                }

                EmitOwnedRecordHeap(row.Layers.Sum(layer => layer.Words), source + 1);
                if (source == 0 || row.Tags.Count != 0)
                {
                    owner.EmitTuplePart(source, 1, 0);
                    source = 0;
                }

                EmitValueLayers(row.Layers, source, 0);
                if (row.Exit is { } exit)
                {
                    EmitPreparedTail(exit, default);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }
    }
}
