using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Give each operation a position, independent of the number of
        // source bindings. In particular nested calls are still sequenced
        // before constructing a list, in source order.
        private sealed class ConstructorValue(int start)
        {
            public int Start { get; } = start;
            public int Last { get; set; } = start;
            public int Slot { get; set; } = -1;
            public int Register { get; set; }

            public void Use(int index) => Last = Math.Max(Last, index);
        }

        private sealed record ConstructorOperand(ConstructorValue? Source, Term? Constant = null);

        private sealed record ConstructorCapture(Expr.Fun Body, Dictionary<string, ConstructorValue> Bindings);

        private sealed record ConstructorTable(
            List<Term> Keys,
            List<ConstructorCapture> Callbacks,
            List<Term> Prefix,
            List<(ConstructorValue Head, Term Tail)> Lists,
            List<int> References
        );

        private sealed record ConstructorStagePlan(
            ConstructorValue Result,
            ConstructorOperand[] Inputs,
            Expr.Call? Call = null,
            ConstructorCapture? Closure = null,
            ConstructorTable? Table = null
        );

        private bool TryEmitConstructorStages(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable parameter],
                    Body: Expr.Sequence
                    {
                        Items: [_, .., Expr.Tuple { Items: [Expr.Variable receiver, var product] }]
                    } sequence
                }
                ] || IsWildcard(parameter) || ReadProjectionFields(product) is not { Count: > 0 } fields
                || !sequence.Items.Any(item => item is Expr.Match { Value: Expr.List { Tail: null } })
                || !sequence.Items.Any(item => item is Expr.Match { Value: Expr.Fun }))
            {
                return false;
            }

            var input = new ConstructorValue(-1);
            var names = new Dictionary<string, ConstructorValue>(StringComparer.Ordinal) { [parameter.Name] = input };
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var stages = new List<ConstructorStagePlan>();
            foreach (var statement in sequence.Items.SkipLast(1))
            {
                if (statement is Expr.Call effect)
                {
                    if (ReadCall(effect) is null)
                    {
                        return false;
                    }
                    continue;
                }
                if (statement is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var source }
                    || IsWildcard(output) || names.ContainsKey(output.Name) || constants.ContainsKey(output.Name))
                {
                    return false;
                }
                if (AttributeLiteral.TryNormalizeConstant(source, out var literal, constants))
                {
                    constants.Add(output.Name, literal);
                    continue;
                }

                ConstructorValue? value = null;
                if (source is Expr.Call call)
                {
                    value = ReadCall(call);
                }
                else if (source is Expr.Fun fun && ReadCapture(fun) is { } capture)
                {
                    value = Add([], closure: capture);
                }
                else if (source is Expr.List { Tail: null, Items.Count: > 1 } list)
                {
                    value = ReadList(list);
                }
                if (value is null)
                {
                    return false;
                }
                names.Add(output.Name, value);
            }

            if (stages.LastOrDefault()?.Call is null || !names.TryGetValue(receiver.Name, out var ownerValue)
                || stages.All(stage => stage.Table is null))
            {
                return false;
            }
            var result = new List<ConstructorOperand>();
            ownerValue.Use(stages.Count);
            foreach (var field in fields)
            {
                if (ReadAtomic(field) is not { } operand)
                {
                    return false;
                }
                operand.Source?.Use(stages.Count);
                result.Add(operand);
            }

            int frame = ScheduleConstructorValues(input, stages);
            if (frame <= 0 || ownerValue.Slot < 0 || result.Any(part => part.Source is { Slot: < 0 }))
            {
                return false;
            }

            EmitConstructorStages(
                input,
                stages,
                frame,
                ownerValue,
                result
            );

            return true;

            ConstructorOperand? ReadAtomic(Expr source)
            {
                if (source is Expr.Variable variable && names.TryGetValue(variable.Name, out var value))
                {
                    return new(value);
                }

                return AttributeLiteral.TryNormalizeConstant(source, out var literal, constants)
                    ? new(null, literal) : null;
            }

            ConstructorValue? ReadCall(Expr.Call call)
            {
                if (!TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }
                var inputs = new List<ConstructorOperand>();
                foreach (var argument in call.Arguments)
                {
                    if (ReadAtomic(argument) is { } atomic)
                    {
                        inputs.Add(atomic);
                    }
                    else if (argument is Expr.Call inner && ReadCall(inner) is { } nested)
                    {
                        inputs.Add(new(nested));
                    }
                    else
                    {
                        return null;
                    }
                }

                return Add(inputs.ToArray(), call with { Module = module });
            }

            ConstructorCapture? ReadCapture(Expr.Fun fun)
            {
                if (fun is not { SelfName: null, Clauses.Count: > 0 })
                {
                    return null;
                }
                var scope = names.Keys.Concat(constants.Keys).ToDictionary(key => key, _ => (Term)Nil.Value);
                var free = ClosureCaptures.Capture(fun, scope);
                if (free.Count > 1 || free.Keys.Any(key => !names.ContainsKey(key))
                    || free.Count + fun.Clauses[0].Patterns.Count > BeamWire.MaximumArity)
                {
                    return null;
                }

                return new(fun, free.Keys.ToDictionary(key => key, key => names[key]));
            }

            ConstructorValue? ReadList(Expr.List list)
            {
                if (list.Items.Count >= BeamWire.MaximumArity)
                {
                    return null;
                }
                if (list.Items.All(item => item is Expr.Call))
                {
                    var results = new List<ConstructorOperand>();
                    foreach (var call in list.Items.Cast<Expr.Call>())
                    {
                        if (ReadCall(call) is not { } element)
                        {
                            return null;
                        }
                        results.Add(new(element));
                    }

                    return Add(results.ToArray());
                }

                var table = new ConstructorTable(
                    [],
                    [],
                    [],
                    [],
                    []
                );
                foreach (var item in list.Items)
                {
                    if (table.Keys.Count == 0 && AttributeLiteral.TryNormalizeConstant(item, out var constant, constants))
                    {
                        table.Prefix.Add(constant);
                        continue;
                    }
                    if (item is not Expr.Tuple { Items: [var key, var value] }
                        || !AttributeLiteral.TryNormalizeConstant(key, out var tag, constants))
                    {
                        return null;
                    }

                    table.Keys.Add(tag);
                    if (value is Expr.Fun fun && table.Lists.Count == 0 && ReadCapture(fun) is { } callback)
                    {
                        table.Callbacks.Add(callback);
                        continue;
                    }
                    if (table.Callbacks.Count != 0 || table.Prefix.Count != 0
                        || value is not Expr.List { Tail: null } parameters)
                    {
                        return null;
                    }

                    if (parameters.Items is [Expr.Variable head, ..] && names.TryGetValue(head.Name, out var binding))
                    {
                        var tail = new List<Term>();
                        foreach (var arg in parameters.Items.Skip(1))
                        {
                            if (!AttributeLiteral.TryNormalizeConstant(arg, out var token, constants))
                            {
                                return null;
                            }
                            tail.Add(token);
                        }
                        // Share exactly equal cons cells. The head identity is
                        // the reaching definition, the tail uses Erlang =:=.
                        var cell = (binding, Term.List(tail.ToArray()));
                        int index = table.Lists.IndexOf(cell);
                        if (index < 0)
                        {
                            index = table.Lists.Count;
                            table.Lists.Add(cell);
                        }
                        table.References.Add(index);
                    }
                    else if (table.Keys.Count == list.Items.Count && table.Lists.Count != 0
                        && parameters.Items is [Expr.Call left, Expr.Call right]
                        && ReadCall(left) is { } first && ReadCall(right) is { } second)
                    {
                        return Add([new(first), new(second)], table: table);
                    }
                    else
                    {
                        return null;
                    }
                }

                return table.Callbacks.Count > 0 ? Add([], table: table) : null;
            }

            ConstructorValue Add(
                ConstructorOperand[] operands,
                Expr.Call? call = null,
                ConstructorCapture? closure = null,
                ConstructorTable? table = null
            )
            {
                int index = stages.Count;
                foreach (var operand in operands)
                {
                    operand.Source?.Use(index);
                }
                foreach (var capture in table?.Callbacks ?? [])
                {
                    foreach (var value in capture.Bindings.Values)
                    {
                        value.Use(index);
                    }
                }
                foreach (var value in table?.Lists ?? [])
                {
                    value.Head.Use(index);
                }
                if (closure is not null)
                {
                    foreach (var value in closure.Bindings.Values)
                    {
                        value.Use(index);
                    }
                }

                var produced = new ConstructorValue(index);
                stages.Add(new(
                    produced,
                    operands,
                    call,
                    closure,
                    table
                ));

                return produced;
            }
        }


        // Slot numbers are reversed only after interval colouring. A projection
        // used directly at the next call never needs a stack location.
        private static int ScheduleConstructorValues(ConstructorValue input, List<ConstructorStagePlan> stages)
        {
            if (input.Last != stages.Count || stages[0].Call is null)
            {
                return -1;
            }
            var values = new List<ConstructorValue> { input };
            input.Slot = 0;
            int size = 1;
            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var value = stage.Result;
                var next = i + 1 < stages.Count ? stages[i + 1] : null;
                var incoming = i > 0 ? stages[i - 1].Result : input;
                if (stage.Table is { Callbacks.Count: > 0 } table)
                {
                    if (value.Last != i + 1 || next is not { Call: not null, Inputs: [{ Source: { Slot: >= 0 } }, var arg] }
                        || arg.Source != value || incoming.Last >= i
                        || table.Callbacks.Any(c => c.Bindings.Values.Any(v => v.Slot < 0)))
                    {
                        return -1;
                    }
                    value.Register = 1;
                    continue;
                }
                if (stage.Closure is { } capture && (capture.Bindings.Values.Any(v => v.Slot < 0)
                    || incoming.Last >= i && incoming.Slot < 0))
                {
                    return -1;
                }
                if (stage.Call is null && stage.Closure is null && (stage.Inputs.Length < 2
                    || stage.Inputs[^1].Source != incoming || incoming.Last != i || incoming.Slot >= 0
                    || stage.Inputs.SkipLast(1).Any(a => a.Source is not { Slot: >= 0 } v || v.Last != i)
                    || stage.Table?.Lists.Any(cell => cell.Head.Slot < 0) == true))
                {
                    return -1;
                }
                if (stage.Inputs.Any(a => a.Source is { Slot: < 0 } source && source != incoming)
                    || stage.Inputs.Count(a => a.Source == incoming) > 1)
                {
                    return -1;
                }
                if ((stage.Call is not null || stage.Closure is not null && next?.Call is not null) && value.Last <= i + 1)
                {
                    continue;
                }
                if (stage.Call is null && value.Last <= i)
                {
                    return -1;
                }

                // A result arriving in X0 may replace the final saved operand
                // after that operand is loaded into X1 for the following call.
                ConstructorValue? expired = null;
                if (stage.Call is not null
                    && next is { Call: not null, Inputs: [var first, { Source: { Slot: >= 0 } second }, ..] }
                    && first.Source == value && second.Last == i + 1
                    && next.Inputs.Skip(2).All(a => a.Constant is not null))
                {
                    expired = second;
                }
                int slot = 0;
                if (expired is not null)
                {
                    slot = expired.Slot;
                }
                else
                {
                    while (values.Any(v => v.Slot == slot && v.Last > i))
                    {
                        slot++;
                    }
                }
                value.Slot = slot;
                values.Add(value);
                size = Math.Max(size, slot + 1);
            }
            foreach (var value in values)
            {
                value.Slot = size - value.Slot - 1;
            }

            return size;
        }

        private void EmitConstructorStages(
            ConstructorValue input,
            List<ConstructorStagePlan> stages,
            int frame,
            ConstructorValue target,
            List<ConstructorOperand> product
        )
        {
            var at = location;
            var values = stages.Select(stage => stage.Result).Prepend(input).Where(v => v.Slot >= 0).ToArray();
            EmitBranchFrame(1, frame - 1);
            int lastCall = -1;
            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var incoming = i == 0 ? input : stages[i - 1].Result;
                if (stage.Call is { } call)
                {
                    bool spill = i != 0 && stages[i - 1].Call is not null && incoming.Slot >= 0;
                    bool exchange = spill && stage.Inputs is [_, { Source: { } old }, ..] && old != incoming && old.Slot == incoming.Slot;
                    bool prefetch = spill && stage.Inputs is [{ Source: { } first }, { Constant: not null }, { Constant: not null }]
                        && first != incoming;
                    if (exchange)
                    {
                        ReloadOutgoingY(incoming.Slot, 1);
                    }
                    if (spill)
                    {
                        SaveOutgoingX(0, incoming.Slot);
                    }

                    var registers = new List<(int, int)>();
                    var literals = new List<(int, Term)>();
                    var saved = new List<(int, int)>();
                    for (int j = 0; j < stage.Inputs.Length; j++)
                    {
                        var argument = stage.Inputs[j];
                        if (argument.Constant is not null)
                        {
                            literals.Add((j, argument.Constant));
                        }
                        else if (argument.Source == incoming && (i == 0 || stages[i - 1].Call is not null)
                            || argument.Source!.Slot < 0)
                        {
                            int register = argument.Source!.Register;
                            if (j != register)
                            {
                                registers.Add((j, register));
                            }
                        }
                        else if (prefetch && j == 0)
                        {
                            ReloadOutgoingY(argument.Source.Slot, 1);
                            registers.Add((0, 1));
                        }
                        else if (!exchange || j != 1)
                        {
                            saved.Add((j, argument.Source.Slot));
                        }
                    }

                    var expired = values.Where(v => v.Last > lastCall && v.Last <= i
                        && !values.Any(other => other.Slot == v.Slot && other.Start < i && other.Last > i))
                        .Select(v => v.Slot).Distinct().Order().ToList();
                    int deferred = saved.FindIndex(m => m.Item1 == 0 && !expired.Contains(m.Item2));
                    bool postpone = expired.Count > 0 && deferred >= 0;
                    owner.EmitOrderedTailMoves(
                        registers,
                        literals,
                        saved,
                        deferX0StackLoad: postpone
                    );
                    if (expired.Count > 0)
                    {
                        Compact(i, expired);
                    }
                    if (postpone)
                    {
                        ReloadOutgoingY(stage.Inputs[0].Source!.Slot, 0);
                    }

                    at = EmitBranchCall(call, at);
                    lastCall = i;
                    continue;
                }

                if (incoming.Slot >= 0 && i != 0 && stages[i - 1].Call is not null)
                {
                    SaveOutgoingX(0, incoming.Slot);
                }

                if (stage.Closure is { } fun)
                {
                    bool grouped = i != 0 && stages[i - 1].Table is { Lists.Count: > 0 };
                    if (!grouped)
                    {
                        owner.EmitClosureAllocation(fun.Bindings.Count, 0, 1);
                    }
                    EmitCallback(fun, stage.Result.Slot >= 0 ? stage.Result.Slot : 0,
                        stage.Result.Slot >= 0 ? YRegisterTag : XRegisterTag);
                }
                else if (stage.Table is { Callbacks.Count: > 0 } callbacks)
                {
                    EmitConstructorCallbacks(callbacks);
                }
                else if (stage.Table is { } descriptors)
                {
                    var following = i + 1 < stages.Count ? stages[i + 1].Closure : null;
                    EmitConstructorDescriptors(stage, descriptors, following);
                }
                else
                {
                    EmitOwnedRecordHeap(stage.Inputs.Length * ConsHeapWords, 1);
                    for (int j = stage.Inputs.Length - 1; j >= 0; j--)
                    {
                        EmitCell(
                            () => Operand(stage.Inputs[j]),
                            j == stage.Inputs.Length - 1 ? null : 0,
                            j == 0 ? stage.Result.Slot : 0,
                            j == 0 ? YRegisterTag : XRegisterTag
                        );
                    }
                }
            }

            EmitOwnedRecordHeap(product.Count + 1 + 3, 0);
            owner.EmitTupleHeader(XRegisterTag, product.Count);
            foreach (var part in product)
            {
                Operand(part);
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, target.Slot);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);

            void Operand(ConstructorOperand operand)
            {
                if (operand.Constant is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else if (operand.Source!.Slot >= 0)
                {
                    owner.Operand(YRegisterTag, operand.Source.Slot);
                }
                else
                {
                    owner.Operand(XRegisterTag, operand.Source.Register);
                }
            }

            void EmitCell(
                Action head,
                int? tail,
                int destination,
                int tag
            )
            {
                owner.instructions.WriteByte(PutList);
                head();
                if (tail is int register)
                {
                    owner.Operand(XRegisterTag, register);
                }
                else
                {
                    owner.LiteralOperand(Nil.Value);
                }
                owner.Operand(tag, destination);
            }

            void EmitCallback(ConstructorCapture closure, int destination, int tag)
            {
                var captures = closure.Bindings.ToDictionary(p => p.Key, p => p.Value.Slot);
                EmitStackBoundClosure(
                    closure.Body,
                    captures,
                    destination,
                    tag
                );
            }

            void EmitConstructorCallbacks(ConstructorTable table)
            {
                int count = table.Callbacks.Count;
                int words = count * (3 + ConsHeapWords) + table.Prefix.Count * ConsHeapWords
                    + table.Callbacks.Sum(closure => closure.Bindings.Count);
                owner.EmitClosureAllocation(words, 0, count);
                for (int n = 0; n < count; n++)
                {
                    EmitCallback(table.Callbacks[n], n, XRegisterTag);
                }
                int? tail = null;
                for (int n = count - 1; n >= 0; n--)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, n);
                    owner.LiteralOperand(table.Keys[n]);
                    owner.Operand(XRegisterTag, n);
                    int destination = n == 0 && table.Prefix.Count == 0 ? 1 : n;
                    EmitBranchCons(() => owner.Operand(XRegisterTag, n), tail, destination);
                    tail = destination;
                }
                for (int n = table.Prefix.Count - 1; n >= 0; n--)
                {
                    int destination = n == 0 ? 1 : 0;
                    EmitBranchCons(() => owner.LiteralOperand(table.Prefix[n]), tail, destination);
                    tail = destination;
                }
            }

            void EmitConstructorDescriptors(ConstructorStagePlan stage, ConstructorTable table, ConstructorCapture? following)
            {
                int words = table.Keys.Count * (3 + ConsHeapWords) + (table.Lists.Count + stage.Inputs.Length) * ConsHeapWords;
                if (following is not null)
                {
                    owner.EmitClosureAllocation(words + following.Bindings.Count, 1, 1);
                }
                else
                {
                    EmitOwnedRecordHeap(words, 1);
                }

                for (int n = 0; n < table.Lists.Count; n++)
                {
                    var (binding, suffix) = table.Lists[n];
                    owner.Op(PutList, YRegisterTag, binding.Slot);
                    owner.LiteralOperand(suffix);
                    owner.Operand(XRegisterTag, n + 1);
                }
                EmitBranchCons(() => Operand(stage.Inputs[1]), null, 0);
                EmitBranchCons(() => Operand(stage.Inputs[0]), 0, 0);

                var references = table.References.Select(index => index + 1).Append(0).ToArray();
                var available = new SortedSet<int>();
                for (int n = table.Keys.Count - 1; n >= 0; n--)
                {
                    int source = references[n];
                    if (Array.IndexOf(references, source) == n)
                    {
                        available.Add(source);
                    }
                    int temporary = available.Count > 0 ? available.Min : table.Lists.Count + 1;
                    owner.EmitTupleHeader(XRegisterTag, 2, temporary);
                    owner.LiteralOperand(table.Keys[n]);
                    owner.Operand(XRegisterTag, source);
                    EmitCell(
                        () => owner.Operand(XRegisterTag, temporary),
                        n == table.Keys.Count - 1 ? null : 0,
                        n == 0 ? stage.Result.Slot : 0,
                        n == 0 ? YRegisterTag : XRegisterTag
                    );
                    available.Remove(0);
                }
            }

            void Compact(int index, List<int> expired)
            {
                var pending = values.Where(v => v.Last > index).ToArray();
                int trim = pending.Select(v => v.Slot).DefaultIfEmpty(frame).Min();
                // Once all spill positions have been assigned and consumed,
                // move the remaining low cell into a hole above it.
                if (trim == 0 && expired.Count == 1 && pending.All(v => v.Start < index))
                {
                    var first = pending.Single(v => v.Slot == 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        expired[0]
                    );
                    first.Slot = expired[0];
                    trim = 1;
                    expired.Clear();
                }
                var kills = expired.Where(slot => slot >= trim).ToArray();
                if (kills.Length > 0)
                {
                    owner.EmitSlotKills(kills);
                }
                if (trim > 0)
                {
                    frame -= trim;
                    EmitRangeTrim(trim, frame);
                    foreach (var value in pending)
                    {
                        value.Slot -= trim;
                    }
                }
            }
        }
    }
}
