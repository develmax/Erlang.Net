using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ClampedProjection(Expr.Call Operation, bool First, Term Constant);

        // A binding lives in X0 until the next call. Allocate a Y slot only
        // if a continuation reads it later. For a checked pair followed by
        // independent min/max operations both elements can stay in X instead.
        private bool TryEmitProjectedConstructorReturn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable initial], Body: Expr.Sequence
                    {
                        Items: [
                        _, .., Expr.Tuple { Items: [Expr.Variable output, Expr.RecordConstruction { Wildcard: null } record] }]
                    } body
                }]
                || IsWildcard(initial) || RecordExpressions.Create(record) is not Expr.Tuple result)
            {
                return false;
            }

            var bindings = new Dictionary<string, LinearBinding>(StringComparer.Ordinal) { [initial.Name] = new(0) };
            var calls = new List<ProtectedConstructionStage>();
            var checks = new Dictionary<int, (Expr.Match Match, Expr.Call Call, ClampedProjection A, ClampedProjection B)>();
            bool nested = false;
            for (int index = 0; index < body.Items.Count - 1; index++)
            {
                var item = body.Items[index];
                if (item is Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable first,
                        Erlang.Pattern.Variable last]
                        }, Value: Expr.Call get
                    } check)
                {
                    if (!DistinctBindings(first, last) || bindings.ContainsKey(first.Name) || bindings.ContainsKey(last.Name)
                        || index + 2 >= body.Items.Count || body.Items[index + 1] is not Expr.Match
                        { Pattern: Erlang.Pattern.Variable target, Value: Expr.Call { Arguments: [var a, var b] } consume }
                        || IsWildcard(target) || target.Name == first.Name || target.Name == last.Name
                        || ReadClamp(a, first) is not { } left || ReadClamp(b, last) is not { } right
                        || !TryResolveOrdinaryCallTarget(consume, out _) || Visit(get) is null || checks.Count != 0)
                    {
                        return false;
                    }

                    // The projected fields have no independent binding after
                    // the user of the pair. Reject any further reference.
                    if (body.Items.Skip(index + 2).SelectMany(LocalFunctionEntries.Walk).Any(node =>
                        node is Expr.Variable read && (read.Name == first.Name || read.Name == last.Name)
                        || node is Expr.Match match && Semantics.Variables(match.Pattern)
                            .Any(name => name == first.Name || name == last.Name)))
                    {
                        return false;
                    }

                    var value = new LinearBinding(calls.Count + 1);
                    if (!bindings.TryAdd(target.Name, value))
                    {
                        return false;
                    }

                    checks.Add(calls.Count, (check, get, left, right));
                    calls.Add(new(consume, [], value));
                    index++;
                }
                else if (item is Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call make })
                {
                    if (IsWildcard(binding) || Visit(make) is not { } value || !bindings.TryAdd(binding.Name, value))
                    {
                        return false;
                    }
                }
                else if (item is not Expr.Call step || Visit(step) is null)
                {
                    return false;
                }
            }

            if (!bindings.TryGetValue(output.Name, out var returned))
            {
                return false;
            }

            var fields = new List<LinearOperand>();
            bool deferred = false;
            foreach (var expression in result.Items)
            {
                if (expression is Expr.Variable read && bindings.TryGetValue(read.Name, out var member))
                {
                    fields.Add(new(Value: member));
                }
                else if (expression is Expr.Call { Arguments.Count: 0 } finish && !deferred && Visit(finish) is { } final)
                {
                    fields.Add(new(Value: final));
                    deferred = true;
                }
                else if (TryFoldSourceConstant(expression, out var literal))
                {
                    fields.Add(new(Literal: literal));
                }
                else
                {
                    return false;
                }
            }

            if (checks.Count == 0 && (!nested || deferred) || !fields.Any(item => item.Value == returned))
            {
                return false;
            }

            returned.Read(calls.Count);
            foreach (var field in fields)
            {
                field.Read(calls.Count);
            }

            var values = calls.Select(stage => stage.Output).Prepend(bindings[initial.Name]).ToArray();
            int frame = 0;
            foreach (var value in values)
            {
                if (value.Last <= value.Start)
                {
                    continue;
                }

                // A dying second argument can be reloaded before saving
                // the new result. Leave this interval to the linear planner,
                // which can coalesce both values into the same Y register.
                if (checks.Count == 0 && value.Start < calls.Count
                    && calls[value.Start].Operands is [_, { Value: { Slot: >= 0 } second }, ..]
                    && second.Last == value.Start)
                {
                    return false;
                }

                var occupied = values.Where(other => other.Slot >= 0 && other.Last >= value.Start)
                    .Select(other => other.Slot).ToHashSet();
                int slot = 0;
                while (occupied.Contains(slot))
                {
                    slot++;
                }

                value.Slot = slot;
                frame = Math.Max(frame, slot + 1);
            }

            if (frame >= FirstReservedXRegister || returned.Slot < 0 || values[0].Slot < 0
                || fields.Any(field => field.Value is { Slot: < 0 } v && v != values[^1]))
            {
                return false;
            }

            foreach (var value in values.Where(value => value.Slot >= 0))
            {
                value.Slot = frame - 1 - value.Slot;
            }

            owner.checkedLinearPlans.Add((function.Name, function.Arity));
            EmitFrameAllocation(1, frame);
            EmitFrameInitialization(0, frame - 1);
            var at = location;
            int failure = checks.Count == 0 ? 0 : Label();
            for (int i = 0; i < calls.Count; i++)
            {
                var stage = calls[i];
                if (checks.TryGetValue(i, out var projection))
                {
                    EmitTupleArityGuard(0, 2, failure);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    Clamp(projection.A, 1);
                    Clamp(projection.B, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    at = EmitBranchCall(stage.Call, at);
                    continue;
                }

                var incoming = values[i];
                var x = new List<(int Destination, int Source)>();
                var y = new List<(int Destination, int Source)>();
                var constants = new List<(int Destination, Term Value)>();
                for (int j = 0; j < stage.Operands.Length; j++)
                {
                    var argument = stage.Operands[j];
                    if (argument.Value == incoming)
                    {
                        if (j != 0)
                        {
                            x.Add((j, 0));
                        }
                    }
                    else if (argument.Value is { } value)
                    {
                        y.Add((j, value.Slot));
                    }
                    else
                    {
                        constants.Add((j, argument.Literal!));
                    }
                }

                if (incoming.Slot >= 0)
                {
                    // When X0 holds a live result, a pending receiver may
                    // initially use a free argument register before constants.
                    if (i > 0 && y is [(0, var firstSlot), (1, _)] && constants is [(2, _)])
                    {
                        ReloadOutgoingY(firstSlot, 2);
                        y.RemoveAt(0);
                        x.Add((0, 2));
                    }

                    SaveOutgoingX(0, incoming.Slot);
                    if (i > 0 && y is [(0, var receiver)] && x.Count == 0 && constants.Count > 0)
                    {
                        int temp = constants.Count == 1 ? 0 : 1;
                        ReloadOutgoingY(receiver, temp);
                        y.Clear();
                        if (temp != 0)
                        {
                            x.Add((0, temp));
                        }
                    }
                }

                int[] dead = values.Where(value => value.Slot >= 0 && value.Last == i)
                    .Select(value => value.Slot).Order().ToArray();
                owner.EmitOrderedTailMoves(
                    x,
                    constants,
                    y,
                    dead
                );
                at = EmitBranchCall(stage.Call, at);
            }

            EmitOwnedRecordHeap(fields.Count + 4, fields.Any(field => field.Value == values[^1]) ? 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var field in fields)
            {
                if (field.Value == values[^1])
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else if (field.Value is { } saved)
                {
                    owner.Operand(YRegisterTag, saved.Slot);
                }
                else
                {
                    owner.LiteralOperand(field.Literal!);
                }
            }

            owner.EmitTagMatchTuple(0, (YRegisterTag, returned.Slot), (XRegisterTag, 0));
            owner.EmitFrameReturn(frame);
            if (checks.Count != 0)
            {
                var check = checks.Values.Single();
                EmitBinaryDetailBadMatch(failure, check.Match, check.Call);
            }

            return true;

            LinearBinding? Visit(Expr.Call call)
            {
                if (!TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                var arguments = new List<LinearOperand>();
                bool hasCall = false;
                foreach (var operand in call.Arguments)
                {
                    if (operand is Expr.Variable read && bindings.TryGetValue(read.Name, out var value))
                    {
                        arguments.Add(new(Value: value));
                    }
                    else if (operand is Expr.Call inner && !hasCall && Visit(inner) is { } immediate)
                    {
                        hasCall = nested = true;
                        arguments.Add(new(Value: immediate));
                    }
                    else if (TryFoldSourceConstant(operand, out var constant))
                    {
                        arguments.Add(new(Literal: constant));
                    }
                    else
                    {
                        return null;
                    }
                }

                foreach (var argument in arguments)
                {
                    argument.Read(calls.Count);
                }

                var outputValue = new LinearBinding(calls.Count + 1);
                calls.Add(new(call, arguments.ToArray(), outputValue));

                return outputValue;
            }

            ClampedProjection? ReadClamp(Expr expression, Erlang.Pattern.Variable parameter)
            {
                if (expression is not Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.Min or AutoImportNames.Max,
                        Arguments: [var a, var b]
                    } call || !owner.ResolvesErlangBif(call))
                {
                    return null;
                }

                if (a is Expr.Variable left && left.Name == parameter.Name && TryFoldSourceConstant(b, out var high))
                {
                    return new(call, true, high);
                }

                return b is Expr.Variable right && right.Name == parameter.Name && TryFoldSourceConstant(a, out var low)
                    ? new(call, false, low) : null;
            }

            void Clamp(ClampedProjection projection, int x)
            {
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, projection.Operation.Function, 2));
                if (projection.First)
                {
                    owner.Operand(XRegisterTag, x);
                }

                owner.LiteralOperand(projection.Constant);
                if (!projection.First)
                {
                    owner.Operand(XRegisterTag, x);
                }

                owner.Operand(XRegisterTag, x);
            }
        }
    }
}
