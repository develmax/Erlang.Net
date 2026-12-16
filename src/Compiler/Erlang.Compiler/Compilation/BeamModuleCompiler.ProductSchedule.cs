using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Build straight-line constructor blocks. Calls are ordered when
        // encountered, pure operands at their first demand. Named products
        // keep their value across the next call exactly when used beyond it.
        private sealed class ProductOperand
        {
            internal Term? Constant;
            internal int Input = -1;
            internal ProductOperand[] Parts = [];
            internal bool Cell;
            internal Expr.Call? Invoke;
            internal Expr.Apply? Apply;
            internal ProductLambda? Lambda;
            internal bool IsCall => Invoke is not null || Apply is not null;
            internal int Start = -1;
            internal int Last = -1;
            internal int Slot = -1;
            internal int Register = -1;
        }

        private sealed record ProductLambda(
            Expr.Fun Source,
            ProductOperand Capture,
            ProductSchedule Body,
            List<int> References
        );

        private sealed record ProductSchedule(
            List<ProductOperand> Inputs,
            List<ProductOperand> Steps,
            ProductOperand Result,
            int Slots
        );

        private bool TryEmitRecordProductColumns(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !owner.UsesAutomaticCoreInlining || function.Arity != 4
                || function.Clauses.Count < 3 || function.Clauses[^1] is not { Guard: null } last
                || last.Patterns.Any(p => !IsWildcard(p)) || !TryFoldSourceConstant(last.Body, out var otherwise))
            {
                return false;
            }

            var builders = new SortedDictionary<Atom, (int Length, ProductSchedule Schedule)>(AtomDispatchOrder);
            var lambdas = new List<ProductLambda>();
            Atom? test = null;
            (Atom Tag, int Width, int Field)? shape = null;
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [var pattern, Erlang.Pattern.Literal { Value: Atom discriminator },
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.List { Tail: null, Items.Count: > 0 } list],
                        Body: Expr.Sequence { Items: [.., Expr.RecordConstruction] }
                    }
                    || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 1 } record
                    || test is not null && !test.Equals(discriminator)
                    || shape is { } known && (!known.Tag.Equals(record.Tag)
                        || known.Width != record.Count || known.Field != record.Fields.Single().Value)
                    || list.Items.Any(p => p is not Erlang.Pattern.Variable)
                    || !DistinctBindings(list.Items.Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                var (name, field) = record.Fields.Single();
                var arguments = list.Items.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
                if (arguments.Contains(name))
                {
                    return false;
                }

                shape = (record.Tag, record.Count, field);
                test = discriminator;
                var source = new ProductOperand { Input = 3 };
                var context = new ProductOperand { Input = 0 };
                var bindings = new Dictionary<string, ProductOperand>(StringComparer.Ordinal) { [name] = context };
                if (ReadProductSchedule(
                    clause.Body,
                    bindings,
                    [source, context],
                    arguments,
                    lambdas
                ) is not { } schedule
                    || !builders.TryAdd(key, (arguments.Length, schedule)))
                {
                    return false;
                }
            }

            if (shape is not { } entry || test is null || lambdas.Count == 0)
            {
                return false;
            }

            var names = Enumerable.Range(0, lambdas.Count).Select(i =>
                FormattableString.Invariant($"-{function.Name}/{function.Arity}-anonymous-{i}-")).ToArray();
            if (names.Any(name => entries.Keys.Any(entry => entry.Name == name)))
            {
                return false;
            }

            int fallback = Label();
            EmitDetailRecordTest(
                0,
                entry.Width,
                entry.Tag,
                fallback
            );
            owner.EmitAtomTest(1, test.Name, fallback);
            owner.EmitTuplePart(0, entry.Field, 0);
            var labels = builders.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitMembershipSelect(2, fallback, builders.Keys.Select(key => ((Term)key, labels[key])));
            var at = location;
            foreach (var (key, plan) in builders.Reverse())
            {
                Mark(labels[key]);
                for (int i = 0; i < plan.Length; i++)
                {
                    int source = i == 0 ? 3 : 1;
                    owner.EmitNonemptyList(source, fallback);
                    owner.Op(GetTail, XRegisterTag, source);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.EmitNilTest(XRegisterTag, 1, fallback);
                at = EmitProductSchedule(plan.Schedule, function.Arity, at);
            }

            Mark(fallback);
            owner.EmitLiteralReturn(otherwise);

            int boundary = owner.closures.Count;
            if (!owner.directLambdaBodies.TryGetValue(boundary, out var bodies))
            {
                bodies = [];
                owner.directLambdaBodies.Add(boundary, bodies);
            }

            for (int i = 0; i < lambdas.Count; i++)
            {
                var lambda = lambdas[^(i + 1)];
                string name = names[i];
                var source = lambda.Source.DeclarationLine == 0 ? location
                    : new BeamSourceLocation(lambda.Source.DeclarationFile, lambda.Source.DeclarationLine);
                bodies.Add(() =>
                {
                    int arity = lambda.Body.Inputs.Count;
                    owner.StartFunction(
                        name,
                        arity,
                        source,
                        exported: false
                    );
                    foreach (var reference in lambda.References)
                    {
                        owner.deferredLabelOperands.Add((reference, owner.nextLabel - 1));
                    }

                    EmitProductSchedule(lambda.Body, arity, source);
                });
            }

            return true;
        }

        private ProductSchedule? ReadProductSchedule(
            Expr body,
            Dictionary<string, ProductOperand> bindings,
            List<ProductOperand> inputs,
            string[] listItems,
            List<ProductLambda>? lambdas
        )
        {
            var steps = new List<ProductOperand>();
            var callbacks = new Dictionary<string, ProductLambda>(StringComparer.Ordinal);
            var reserved = listItems.ToHashSet(StringComparer.Ordinal);
            int initial = lambdas?.Count ?? 0;
            if (Read(body) is not { } result || result.Constant is not null || result.IsCall
                || inputs.Contains(result) || !steps.Any(step => step.IsCall)
                || lambdas is not null && lambdas.Skip(initial).Any(lambda => !steps.Any(s => ReferenceEquals(s.Lambda, lambda))))
            {
                return null;
            }

            Demand(result);
            result.Last = steps.Count;
            var all = inputs.Concat(steps).ToArray();
            if (all.Any(value => value.Last <= value.Start) || steps.Count >= FirstReservedXRegister)
            {
                return null;
            }

            var active = new Dictionary<int, int>();
            int slots = 0;
            foreach (var value in all)
            {
                if (!steps.Any(call => call.IsCall && call.Start > value.Start && call.Start < value.Last))
                {
                    continue;
                }

                // A return value that must survive a second call needs a
                // spill. This path deals only with direct Y destinations.
                if (value.IsCall)
                {
                    return null;
                }

                int slot = 0;
                while (active.TryGetValue(slot, out int until) && until > value.Start)
                {
                    slot++;
                }

                active[slot] = value.Last;
                value.Slot = slot;
                slots = Math.Max(slot + 1, slots);
            }

            foreach (var value in all.Where(v => v.Slot >= 0))
            {
                value.Slot = slots - 1 - value.Slot;
            }

            return new ProductSchedule(
                inputs,
                steps,
                result,
                slots
            );

            void Demand(ProductOperand operand)
            {
                if (operand.Constant is not null || operand.Input >= 0 || operand.Start >= 0)
                {
                    return;
                }

                foreach (var part in operand.Parts)
                {
                    Demand(part);
                }

                operand.Start = steps.Count;
                foreach (var part in operand.Parts)
                {
                    part.Last = operand.Start;
                }

                steps.Add(operand);
            }

            ProductOperand? Read(Expr value)
            {
                switch (value)
                {
                    case Expr.Variable variable:
                        return bindings.GetValueOrDefault(variable.Name);
                    case Expr.Literal literal:
                        return new ProductOperand { Constant = literal.Value };
                    case Expr.RecordConstruction { Wildcard: null } record:
                        return Read(RecordExpressions.Create(record));
                    case Expr.Block block:
                        return Read(block.Body);
                    case Expr.Sequence sequence:
                        if (sequence.Items.Count < 1)
                        {
                            return null;
                        }

                        foreach (var part in sequence.Items.SkipLast(1))
                        {
                            if (part is not Expr.Match { Pattern: Erlang.Pattern.Variable local } match
                                || IsWildcard(local) || bindings.ContainsKey(local.Name) || reserved.Contains(local.Name)
                                || callbacks.ContainsKey(local.Name))
                            {
                                return null;
                            }

                            if (match.Value is Expr.Fun fun)
                            {
                                if (!Capture(local, fun))
                                {
                                    return null;
                                }
                            }
                            else if (Read(match.Value) is { } assigned && bindings.TryAdd(local.Name, assigned))
                            {
                                Demand(assigned);
                            }
                            else
                            {
                                return null;
                            }
                        }

                        return Read(sequence.Items[^1]);
                    case Expr.List { Tail: null } list when listItems.Length > 0 && list.Items.Count == listItems.Length
                        && list.Items.Select((arg, i) => arg is Expr.Variable column && column.Name == listItems[i]).All(x => x):
                        return inputs[0];
                    case Expr.List list:
                        if (ReadParts(list.Items) is not { } items || Read(list.Tail ?? new Expr.Literal(Nil.Value)) is not { } tail)
                        {
                            return null;
                        }

                        for (int i = items.Length - 1; i >= 0; i--)
                        {
                            tail = items[i].Constant is { } head && tail.Constant is { } end
                                ? new ProductOperand { Constant = new Cons(head, end) }
                                : new ProductOperand { Parts = [items[i], tail], Cell = true };
                        }

                        return tail;
                    case Expr.Tuple tuple when ReadParts(tuple.Items) is { } tupleItems:
                        return tupleItems.All(item => item.Constant is not null)
                            ? new ProductOperand { Constant = Term.Tuple(tupleItems.Select(item => item.Constant!).ToArray()) }
                            : new ProductOperand { Parts = tupleItems };
                    case Expr.Call { Module: not null, DynamicRemote: false } call
                        when call.Arguments.Count < FirstReservedXRegister && !owner.ResolvesErlangBif(call)
                        && ReadParts(call.Arguments) is { } parameters:
                        var invoke = new ProductOperand { Parts = parameters, Invoke = call };
                        Demand(invoke);

                        return invoke;
                    case Expr.Apply { Function: Expr.Variable target } apply
                        when callbacks.TryGetValue(target.Name, out var lambda)
                        && apply.Arguments.Count + 1 == lambda.Body.Inputs.Count
                        && ReadParts(apply.Arguments) is { } args:
                        var direct = new ProductOperand { Parts = [.. args, lambda.Capture], Apply = apply, Lambda = lambda };
                        Demand(direct);

                        return direct;
                    default:
                        return null;
                }
            }

            ProductOperand[]? ReadParts(IReadOnlyList<Expr> parts)
            {
                var values = new ProductOperand[parts.Count];
                for (int i = 0; i < values.Length; i++)
                {
                    if (Read(parts[i]) is not { } item)
                    {
                        return null;
                    }

                    values[i] = item;
                }

                return values;
            }

            bool Capture(Erlang.Pattern.Variable name, Expr.Fun closure)
            {
                if (lambdas is null || closure.SelfName is not null
                    || closure.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause]
                    || clause.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                    || !DistinctBindings(clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                    || clause.Patterns.Count + 1 >= FirstReservedXRegister)
                {
                    return false;
                }

                var env = new Dictionary<string, ProductOperand>(StringComparer.Ordinal);
                var parameters = new List<ProductOperand>();
                foreach (var variable in clause.Patterns.Cast<Erlang.Pattern.Variable>())
                {
                    var parameter = new ProductOperand { Input = parameters.Count };
                    env.Add(variable.Name, parameter);
                    parameters.Add(parameter);
                }

                ProductOperand? captured = null;
                foreach (var variable in LocalFunctionEntries.Walk(sequence).OfType<Expr.Variable>())
                {
                    if (env.ContainsKey(variable.Name) || !bindings.TryGetValue(variable.Name, out var outer))
                    {
                        continue;
                    }

                    if (outer.Constant is not null)
                    {
                        env.Add(variable.Name, outer);
                    }
                    else if (captured is null)
                    {
                        captured = outer;
                        var capture = new ProductOperand { Input = parameters.Count };
                        env.Add(variable.Name, capture);
                        parameters.Add(capture);
                    }
                    else
                    {
                        return false;
                    }
                }

                if (captured is null || ReadProductSchedule(
                    sequence,
                    env,
                    parameters,
                    [],
                    null
                ) is not { } child)
                {
                    return false;
                }

                var lambda = new ProductLambda(
                    closure,
                    captured,
                    child,
                    []
                );
                callbacks.Add(name.Name, lambda);
                lambdas.Add(lambda);

                return true;
            }
        }

        private BeamSourceLocation EmitProductSchedule(ProductSchedule plan, int arity, BeamSourceLocation previous)
        {
            var steps = plan.Steps;
            var current = new Dictionary<int, ProductOperand>();
            int heap = Heap(0);
            EmitFrameAllocation(arity, plan.Slots, heap);
            var initialized = plan.Inputs.Concat(steps.TakeWhile(s => !s.IsCall))
                .Where(s => s.Slot >= 0).Select(s => s.Slot).ToHashSet();
            var missing = Enumerable.Range(0, plan.Slots).Where(i => !initialized.Contains(i)).ToArray();
            if (missing.Length > 0)
            {
                owner.EmitSlotKills(missing);
            }

            foreach (var input in plan.Inputs.OrderBy(v => v.Slot))
            {
                if (input.Slot >= 0)
                {
                    SaveOutgoingX(input.Input, input.Slot);
                }

                current.Add(input.Input, input);
                input.Register = input.Input;
            }

            foreach (var step in steps)
            {
                if (step.IsCall)
                {
                    var moves = new List<(int, int)>();
                    var constants = new List<(int, Term)>();
                    var loads = new List<(int, int)>();
                    for (int i = 0; i < step.Parts.Length; i++)
                    {
                        var part = step.Parts[i];
                        if (part.Constant is { } literal)
                        {
                            constants.Add((i, literal));
                        }
                        else if (part.Register < 0)
                        {
                            loads.Add((i, part.Slot));
                        }
                        else if (i != part.Register)
                        {
                            moves.Add((i, part.Register));
                        }
                    }

                    owner.EmitOrderedTailMoves(moves, constants, loads);
                    if (step.Invoke is { } call)
                    {
                        previous = EmitBranchCall(call, previous);
                    }
                    else
                    {
                        owner.EmitArithmeticLine(step.Apply!.SourceLine, ref previous);
                        owner.Op(LocalCall, BeamWire.UnsignedTag, step.Parts.Length);
                        step.Lambda!.References.Add(checked((int)owner.instructions.Position));
                        owner.Operand(LabelTag, 0);
                    }

                    foreach (var v in current.Values)
                    {
                        v.Register = -1;
                    }

                    current.Clear();
                    step.Register = 0;
                    current.Add(0, step);
                    int words = Heap(step.Start + 1);
                    if (words > 0)
                    {
                        EmitOwnedRecordHeap(words, 1);
                    }

                    continue;
                }

                int tag = step.Slot < 0 ? XRegisterTag : YRegisterTag;
                int destination = step.Slot;
                if (destination < 0)
                {
                    destination = 0;
                    while (current.TryGetValue(destination, out var occupied) && occupied.Slot < 0 && occupied.Last > step.Start)
                    {
                        destination++;
                    }
                }

                if (step.Cell)
                {
                    owner.instructions.WriteByte(PutList);
                    Operand(step.Parts[0]);
                    Operand(step.Parts[1]);
                    owner.Operand(tag, destination);
                }
                else
                {
                    owner.EmitTupleHeader(tag, step.Parts.Length, destination);
                    foreach (var part in step.Parts)
                    {
                        Operand(part);
                    }
                }

                if (tag == XRegisterTag)
                {
                    if (current.TryGetValue(destination, out var prior))
                    {
                        prior.Register = -1;
                    }

                    current[destination] = step;
                    step.Register = destination;
                }
            }

            if (plan.Result.Register != 0)
            {
                owner.MoveToX0(XRegisterTag, plan.Result.Register);
            }

            owner.EmitFrameReturn(plan.Slots);

            return previous;

            void Operand(ProductOperand part)
            {
                if (part.Constant is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else if (part.Register < 0)
                {
                    owner.Operand(YRegisterTag, part.Slot);
                }
                else
                {
                    owner.Operand(XRegisterTag, part.Register);
                }
            }

            int Heap(int start)
            {
                int words = 0;
                for (int i = start; i < steps.Count && !steps[i].IsCall; i++)
                {
                    words += steps[i].Cell ? ConsHeapWords : steps[i].Parts.Length + 1;
                }

                return words;
            }
        }
    }
}
