using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A straight-line region between a record decision and a constructed result.
        // Values carry identity (including aliases). Only pure products and cons cells
        // may be scheduled from right to left or shared.
        private sealed class ProductValue
        {
            internal Term? Literal;
            internal bool ConsCell;
            internal Expr.Binary? Arithmetic;
            internal EntryCall? Call;
            internal int Projection = -1;
            internal ProductValue[] Uses = [];
            internal bool Numeric;
            internal int X = -1;
            internal int Y = -1;
            internal int Last = -1;
            internal int Start = -1;
            internal int Live;
            internal int Heap;
            internal int TrimInto = -1;
            internal int Words => ConsCell ? ConsHeapWords : Call is null && Arithmetic is null && Projection < 0 ? Uses.Length + 1 : 0;
            internal bool Boundary => Arithmetic is not null || Call is not null;
        }

        private bool TryEmitRecordProducts(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple first, Erlang.Pattern.Variable a],
                    Body: Expr.Sequence left
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple second, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence right
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y],
                    Body: Expr.Tuple { Items: [Expr.Variable outX, Expr.Variable outY] }
                }
            ] || !DistinctBindings(x, y) || outX.Name != x.Name || outY.Name != y.Name
                || !HasTupleTag(first, out var tag) || !HasTupleTag(second, out var next) || !tag.Equals(next)
                || first.Items.Count != second.Items.Count || IsWildcard(a) || IsWildcard(b))
            {
                return false;
            }

            var projected = new List<int>();
            int empty = -1;
            for (int index = 1; index < first.Items.Count; index++)
            {
                if (IsEffectWildcard(first.Items[index]) && IsEffectWildcard(second.Items[index]))
                {
                    continue;
                }

                if (second.Items[index] is not Erlang.Pattern.Variable field || IsWildcard(field))
                {
                    return false;
                }

                if (IsEmptyListPattern(first.Items[index]) && empty < 0)
                {
                    empty = projected.Count;
                }
                else if (first.Items[index] is not Erlang.Pattern.Variable variable || IsWildcard(variable))
                {
                    return false;
                }

                projected.Add(index);
            }

            int Register(int i) => i == projected.Count - 1 ? 0 : i + 2;

            if (empty < 0 || projected.Count + 1 > BeamWire.MaximumArity
                || PlanProductRegion(
                    first,
                    a,
                    projected,
                    Register,
                    left
                ) is not { } onEmpty
                || PlanProductRegion(
                    second,
                    b,
                    projected,
                    Register,
                    right
                ) is not { } onOther)
            {
                return false;
            }

            int other = Label();
            int identity = Label();
            owner.EmitRecordTest(
                identity,
                XRegisterTag,
                0,
                tag,
                first.Items.Count
            );
            for (int index = 0; index < projected.Count; index++)
            {
                owner.EmitTuplePart(0, projected[index], Register(index));
            }

            owner.EmitNilTest(XRegisterTag, Register(empty), other);
            onEmpty();
            Mark(other);
            onOther();
            Mark(identity);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Action? PlanProductRegion(
            Erlang.Pattern.Tuple pattern,
            Erlang.Pattern.Variable state,
            List<int> fields,
            Func<int, int> register,
            Expr.Sequence body
        )
        {
            var bindings = new Dictionary<string, ProductValue>(StringComparer.Ordinal);
            var inputs = new List<ProductValue>();
            var nodes = new List<ProductValue>();
            var nil = new ProductValue { Literal = Nil.Value };

            bool Bind(Pattern target, ProductValue? value) =>
                value is not null && target is Erlang.Pattern.Variable name && !IsWildcard(name)
                && bindings.TryAdd(name.Name, value);

            bool Input(Pattern name, int x)
            {
                var input = new ProductValue { X = x };
                inputs.Add(input);

                return Bind(name, input);
            }

            if (!Input(state, 1))
            {
                return null;
            }
            for (int index = fields.Count - 1; index >= 0; index--)
            {
                var field = pattern.Items[fields[index]];
                if (!IsEmptyListPattern(field) && !Input(field, register(index)))
                {
                    return null;
                }
            }

            ProductValue Append(ProductValue step)
            {
                step.Start = nodes.Count;
                foreach (var value in step.Uses)
                {
                    value.Last = step.Start;
                }

                nodes.Add(step);

                return step;
            }

            ProductValue Product(bool cons, params ProductValue[] args)
            {
                var reused = nodes.FirstOrDefault(step => step.Words > 0 && step.ConsCell == cons && step.Uses.SequenceEqual(args));

                return reused ?? Append(new ProductValue { Uses = args, ConsCell = cons });
            }

            ProductValue? Pure(Expr expression)
            {
                if (expression is Expr.Variable variable)
                {
                    return bindings.GetValueOrDefault(variable.Name);
                }
                if (AttributeLiteral.TryNormalizeConstant(
                    expression,
                    out var literal,
                    bindings.Where(item => item.Value.Literal is not null)
                    .ToDictionary(item => item.Key, item => item.Value.Literal!, StringComparer.Ordinal)
                ))
                {
                    return literal is Nil ? nil : new ProductValue { Literal = literal };
                }
                if (expression is Expr.RecordConstruction { Wildcard: null } record)
                {
                    expression = RecordExpressions.Create(record);
                }
                if (expression is Expr.Tuple tuple)
                {
                    var args = new ProductValue[tuple.Items.Count];
                    for (int index = args.Length - 1; index >= 0; index--)
                    {
                        if (Pure(tuple.Items[index]) is not { } value)
                        {
                            return null;
                        }
                        args[index] = value;
                    }

                    return Product(false, args);
                }
                if (expression is Expr.List list)
                {
                    var result = list.Tail is null ? nil : Pure(list.Tail);
                    if (result is null)
                    {
                        return null;
                    }
                    for (int index = list.Items.Count - 1; index >= 0; index--)
                    {
                        if (Pure(list.Items[index]) is not { } head)
                        {
                            return null;
                        }
                        result = Product(true, head, result);
                    }

                    return result;
                }

                return null;
            }

            ProductValue? Lower(Expr expression)
            {
                if (expression is Expr.Call { Arguments: [var operand] } call)
                {
                    if (!TryResolveOrdinaryCallTarget(call, out var module) || Pure(operand) is not { } argument)
                    {
                        return null;
                    }

                    return Append(new ProductValue
                    {
                        Uses = [argument],
                        Call = new EntryCall(
                            call,
                            module,
                            [],
                            []
                        )
                    });
                }

                if (expression is Expr.Binary operation)
                {
                    if (Pure(operation.Left) is not { } left || Pure(operation.Right) is not { } right)
                    {
                        return null;
                    }
                    if (operation.Operator == ErlangOperators.Append)
                    {
                        var append = new Expr.Call(ErlangModuleNames.Module, operation.Operator, [operation.Left, operation.Right])
                        {
                            SourceLine = operation.SourceLine
                        };

                        return Append(new ProductValue
                        {
                            Uses = [left, right],
                            Call = new EntryCall(
                                append,
                                ErlangModuleNames.Module,
                                [],
                                []
                            )
                        });
                    }
                    if (operation.Operator is ErlangOperators.Plus or ErlangOperators.Minus)
                    {
                        return Append(new ProductValue { Uses = [left, right], Arithmetic = operation, Numeric = true });
                    }

                    return null;
                }

                return Pure(expression);
            }

            bool NumericElement(Expr.Call call, int index)
            {
                if (call.Module is not null || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var local))
                {
                    return false;
                }

                return local.Clauses.All(clause =>
                {
                    var result = clause.Body is Expr.Sequence { Items.Count: > 0 } sequence ? sequence.Items[^1] : clause.Body;

                    return result is Expr.Tuple tuple && index < tuple.Items.Count && tuple.Items[index] is
                        (Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus } or Expr.Literal { Value: Integer });
                });
            }

            foreach (var expression in body.Items.SkipLast(1))
            {
                if (expression is not Expr.Match match)
                {
                    return null;
                }
                if (match.Pattern is Erlang.Pattern.Tuple { Items: [var left, var right] })
                {
                    if (match.Value is Expr.Tuple { Items: [var first, var second] })
                    {
                        // Only the right operand may raise. Build the left product after
                        // its checked computation (there are no intervening effects).
                        var rhs = Lower(second);
                        if (!Bind(left, Pure(first)) || !Bind(right, rhs))
                        {
                            return null;
                        }
                    }
                    else if (match.Value is Expr.Call { Module: null, DynamicRemote: false } pair
                        && HasFixedTupleCallResult(pair, 2) && Lower(pair) is { } result)
                    {
                        if (!Bind(left, Append(new ProductValue { Projection = 0, Uses = [result], Numeric = NumericElement(pair, 0) }))
                            || !Bind(right, Append(new ProductValue { Projection = 1, Uses = [result], Numeric = NumericElement(pair, 1) })))
                        {
                            return null;
                        }
                    }
                    else
                    {
                        return null;
                    }
                }
                else if (!Bind(match.Pattern, Lower(match.Value)))
                {
                    return null;
                }
            }

            if (body.Items.Count == 0 || Pure(body.Items[^1]) is not { } output || nodes.LastOrDefault() != output || output.Words <= 0)
            {
                return null;
            }
            output.Last = nodes.Count;

            return ScheduleProductRegion(inputs, nodes);
        }

        private Action? ScheduleProductRegion(List<ProductValue> inputs, List<ProductValue> nodes)
        {
            int firstCall = nodes.FindIndex(item => item.Call is not null);
            int allocate = nodes.FindIndex(item => item.Arithmetic is null);
            if (firstCall < 0 || allocate <= 0 || firstCall <= allocate || nodes.Any(item => item.Last < 0))
            {
                return null;
            }

            var all = inputs.Concat(nodes).ToArray();
            var saved = all.Where(item => nodes.Any(call => call.Call is not null
                && call.Start > item.Start && call.Start < item.Last)).ToArray();
            if (saved.Length == 0 || saved.Length > BeamWire.MaximumArity
                || saved.Any(item => item.Boundary || item.Start >= 0 && item.Start < allocate))
            {
                return null;
            }

            for (int index = 0; index < saved.Length; index++)
            {
                saved[index].Y = saved.Length - 1 - index;
            }

            int initialized = saved.Count(item => item.Start < firstCall);
            int slots = saved.Length;
            int dense = inputs.Max(item => item.X) + 1;

            foreach (var node in nodes)
            {
                int index = node.Start;

                bool InX(ProductValue item) => item.Start < index && item.Last >= index
                    && (item.Y < 0 || index <= allocate && item.Start < 0);

                var before = all.Where(InX).ToArray();
                node.Live = before.Select(value => value.X + 1).DefaultIfEmpty().Max();
                if (node.Live > dense || node.Live > BeamWire.MaximumArity)
                {
                    return null;
                }
                if (index == allocate || index > allocate && nodes[index - 1].Boundary && !node.Boundary)
                {
                    node.Heap = nodes.Skip(index).TakeWhile(value => !value.Boundary).Sum(value => value.Words);
                }

                if (node.Call is not null)
                {
                    if (node.Uses.Length == 1)
                    {
                        var argument = node.Uses[0];
                        if (argument.Literal is not null)
                        {
                            return null;
                        }
                        if (argument.Y > 0 && argument.Last == index && slots == saved.Length
                            && saved.All(slot => slot.Start < index) && saved[^1].Last > index)
                        {
                            node.TrimInto = argument.Y;
                            slots--;
                        }
                    }
                    else if (node.Uses.Where((arg, position) => arg.Y >= 0 || arg.X != position).Any())
                    {
                        return null;
                    }
                    node.X = 0;
                    dense = 1;

                    continue;
                }

                if (node.Arithmetic is not null)
                {
                    dense = node.Live;
                }
                if (node.Y < 0)
                {
                    int target = 0;
                    while (before.Any(item => item.Last > index && item.X == target
                        && (item.Y < 0 || index < allocate)))
                    {
                        target++;
                    }
                    if (target >= BeamWire.MaximumArity || target > dense)
                    {
                        return null;
                    }

                    node.X = target;
                    dense = Math.Max(dense, target + 1);
                }
            }

            if (nodes[^1].X != 0)
            {
                return null;
            }

            return () =>
            {
                int remaining = saved.Length;
                var previous = owner.lastEmittedLine;
                foreach (var step in nodes)
                {
                    if (step.Start == allocate)
                    {
                        EmitFrameAllocation(step.Live, remaining, step.Heap);
                        if (remaining > initialized)
                        {
                            EmitFrameInitialization(0, remaining - initialized);
                        }
                        foreach (var value in inputs.Where(item => item.Y >= 0).OrderBy(item => item.Y))
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                value.X,
                                YRegisterTag,
                                value.Y
                            );
                        }
                    }
                    else if (step.Heap > 0)
                    {
                        EmitOwnedRecordHeap(step.Heap, step.Live);
                    }

                    int Tag(ProductValue item) => item.Y >= 0 && step.Start >= allocate ? YRegisterTag : XRegisterTag;

                    int Register(ProductValue item) => Tag(item) == YRegisterTag ? item.Y : item.X;

                    void Operand(ProductValue item, bool typed = false)
                    {
                        if (item.Literal is { } literal)
                        {
                            owner.LiteralOperand(literal);
                        }
                        else if (typed && item.Numeric)
                        {
                            owner.EmitTypedRegister(Register(item), NumberTypeBits, registerTag: Tag(item));
                        }
                        else
                        {
                            owner.Operand(Tag(item), Register(item));
                        }
                    }

                    if (step.Call is { } call)
                    {
                        if (step.Uses.Length == 1)
                        {
                            var value = step.Uses[0];
                            if (value.Y >= 0 || value.X != 0)
                            {
                                owner.MoveToX0(Tag(value), Register(value));
                            }
                            if (step.TrimInto >= 0)
                            {
                                // The argument register now holds the last use of this
                                // stack slot. Move the lowest surviving slot into its hole.
                                owner.MoveRegister(
                                    YRegisterTag,
                                    0,
                                    YRegisterTag,
                                    step.TrimInto
                                );
                                saved[^1].Y = step.TrimInto;
                                foreach (var slot in saved)
                                {
                                    slot.Y--;
                                }

                                remaining--;
                                EmitRangeTrim(1, remaining);
                            }
                        }

                        EmitEntryCall(call, previous);
                        previous = CallLocation(call.Call, previous);
                    }
                    else if (step.Arithmetic is { } operation)
                    {
                        owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                        EmitCheckedArithmetic(operation.Operator, step.Live);
                        Operand(step.Uses[0], true);
                        Operand(step.Uses[1], true);
                        Operand(step);
                    }
                    else if (step.Projection >= 0)
                    {
                        owner.Op(GetTupleElement, Tag(step.Uses[0]), Register(step.Uses[0]));
                        owner.Operand(BeamWire.UnsignedTag, step.Projection);
                        Operand(step);
                    }
                    else if (step.ConsCell)
                    {
                        owner.instructions.WriteByte(PutList);
                        Operand(step.Uses[0]);
                        Operand(step.Uses[1]);
                        Operand(step);
                    }
                    else
                    {
                        owner.EmitTupleHeader(Tag(step), step.Uses.Length, Register(step));
                        foreach (var value in step.Uses)
                        {
                            Operand(value);
                        }
                    }
                }

                owner.EmitFrameReturn(remaining);
            };
        }
    }
}
