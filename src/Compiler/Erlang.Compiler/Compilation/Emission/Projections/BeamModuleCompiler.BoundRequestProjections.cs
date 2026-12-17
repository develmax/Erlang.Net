using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DeferredResultHead(
            int Input,
            Expr.Call Convert,
            string Capture,
            Expr.Fun Callback,
            Expr.Call Process,
            string Projection,
            Atom Tag,
            int Width,
            int Index,
            Stack<Atom> Wrappers,
            Term Fallback
        );

        // Only a fresh, single-carrier projection can cross the conversion.
        // Keep the checked tuple alive, sink its get_tuple_element to the call
        // using the field, and allocate the closure with the result still in X0.
        private DeferredResultHead? ReadDeferredResultHead(
            Expr[] tail,
            string[] inputs,
            HashSet<string> bindings
        )
        {
            if (tail is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable capture, Value: Expr.Call
                    {
                        Arguments: [
                    Expr.Variable input]
                    } convert
                },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable items, Value: Expr.Call
                    {
                        Arguments: [
                    Expr.Fun
                        {
                            SelfName: null, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Variable parameter], Body: Expr.Call callback }]
                        } closure,
                    Expr.Variable field]
                    } process
                },
                Expr.Case
                {
                    Value: Expr.Variable tested, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple record],
                            Tail: Erlang.Pattern.Variable rest
                        }], Body: var success
                    },
                    { Guard: null, Patterns: [var ignored], Body: var otherwise }]
                }]
                || tested.Name != items.Name || !IsEffectWildcard(ignored)
                || !DistinctBindings(parameter, capture) || !MatchesVariables(callback.Arguments, parameter, capture)
                || !HasOrdinaryClosedTryTarget(callback)
                || !TryResolveOrdinaryCallTarget(convert, out var producer) || producer != ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(process, out var consumer)
                || !TryFoldSourceConstant(otherwise, out var fallback))
            {
                return null;
            }

            int register = Array.IndexOf(inputs, input.Name);
            var wrappers = new Stack<Atom>();
            while (success is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, var nested] })
            {
                wrappers.Push(wrapper);
                success = nested;
            }
            if (register < 0 || success is not Expr.Variable selected
                || ReadTaggedProjection(record, selected.Name) is not [var step]
                || !DistinctBindings(capture, items)
                || !bindings.Add(capture.Name) || !bindings.Add(items.Name)
                || !bindings.Add(field.Name) || !bindings.Add(selected.Name)
                || !IsWildcard(rest) && !bindings.Add(rest.Name))
            {
                return null;
            }

            return new(
                register,
                convert with
                {
                    Module = producer
                },
                capture.Name,
                closure,
                process with
                {
                    Module = consumer
                },
                field.Name,
                step.Tag,
                step.Arity,
                step.Index,
                wrappers,
                fallback
            );
        }

        private void EmitDeferredResultHead(
            DeferredResultHead plan,
            int projection,
            int inputSlot,
            int slots,
            BeamSourceLocation previous
        )
        {
            int fallback = Label();
            ReloadOutgoingY(inputSlot, 0);
            EmitFrameInitialization(inputSlot, inputSlot + 1);
            var at = EmitBranchCall(plan.Convert, previous);
            EmitGeneralClosure(plan.Callback, captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [plan.Capture] = 0
            });
            EmitSavedRecordField(0, projection, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(plan.Process, at);
            owner.EmitNonemptyList(0, fallback);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                plan.Width,
                plan.Tag,
                fallback
            );
            if (plan.Wrappers.Count > 0)
            {
                EmitOwnedRecordHeap(3 * plan.Wrappers.Count, 1);
            }
            owner.EmitTuplePart(0, plan.Index, 0);
            foreach (var wrapper in plan.Wrappers)
            {
                EmitWrappingPair(wrapper, 0);
            }
            owner.EmitFrameReturn(slots);
            Mark(fallback);
            owner.EmitConstant(plan.Fallback, 0);
            owner.EmitFrameReturn(slots);
        }

        // Propagate closed assignments into a tuple built after a call. Save
        // only inputs live across that call. Keep the response in X0 on each
        // failed check, including failures inside the nested pattern.
        private bool TryEmitBoundRequestProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call lookup }, ..] and var body
                    }
                } clause] || body.Count < 5 || !clause.Patterns.All(item => item is Erlang.Pattern.Variable))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var inputs = parameters.Select(p => p.Name).ToArray();
            if (!DistinctBindings([.. parameters, context]) || ReadEntryCall(lookup, inputs) is not { } entry)
            {
                return false;
            }

            var names = new HashSet<string>(inputs, StringComparer.Ordinal) { context.Name };
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            int position = 1;
            while (position < body.Count && body[position] is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable binding, Value: var initializer
                }
                && initializer is not (Expr.RecordConstruction or Expr.Tuple)
                && TryFoldSourceConstant(initializer, out var value))
            {
                if (IsWildcard(binding) || !names.Add(binding.Name))
                {
                    return false;
                }
                constants.Add(binding.Name, value);
                position++;
            }
            if (body.Skip(position).ToArray() is not [
                Expr.Match { Pattern: Erlang.Pattern.Variable request, Value: var construction },
                Expr.Match { Pattern: Erlang.Pattern.Variable response, Value: Expr.Call transfer },
                Expr.Match { Pattern: Erlang.Pattern.Tuple shape, Value: Expr.Variable checkedValue } check,
                .. var tail]
                || ReadProviderTuple(construction) is not { Items: [Expr.Literal { Value: Atom }, ..] fields }
                || !DistinctBindings(request, response) || !names.Add(request.Name) || !names.Add(response.Name)
                || !MatchesVariables(transfer.Arguments, request, context) || response.Name != checkedValue.Name
                || !TryResolveOrdinaryCallTarget(transfer, out var receiver))
            {
                return false;
            }

            DeferredResultHead? deferred = null;
            string result;
            if (tail is [Expr.Variable returned] && names.Add(returned.Name))
            {
                result = returned.Name;
            }
            else if (ReadDeferredResultHead(tail, inputs, names) is { } continuation)
            {
                deferred = continuation;
                result = continuation.Projection;
            }
            else
            {
                return false;
            }

            if (ReadTaggedProjection(shape, result) is not { Count: > 0 } steps
                || deferred is not null && steps.Count != 1)
            {
                return false;
            }

            var operands = new List<(int Register, Term? Constant)>();
            foreach (var field in fields)
            {
                if (field is Expr.Variable variable)
                {
                    if (constants.TryGetValue(variable.Name, out var literal))
                    {
                        operands.Add((-1, literal));
                    }
                    else
                    {
                        int register = Array.IndexOf(inputs, variable.Name);
                        if (register < 0)
                        {
                            return false;
                        }
                        operands.Add((register, null));
                    }
                }
                else if (TryFoldSourceConstant(field, out var fixedValue))
                {
                    operands.Add((-1, fixedValue));
                }
                else
                {
                    return false;
                }
            }

            var retained = operands.Where(item => item.Register >= 0).Select(item => item.Register).ToHashSet();
            bool closed = retained.Count == 0;
            if (deferred is not null)
            {
                retained.Add(deferred.Input);
            }
            int spare = deferred is null ? 0 : 1;
            int slots = retained.Count + spare;
            var saved = new Dictionary<int, int>();
            int invalid = Label();
            EmitFrameAllocation(function.Arity, slots);
            EmitFrameInitialization(0, spare);
            foreach (int register in retained.OrderDescending())
            {
                int slot = saved.Count + spare;
                saved.Add(register, slot);
                SaveOutgoingX(register, slot);
            }
            EmitEntryCall(entry);
            if (!closed)
            {
                EmitOwnedRecordHeap(operands.Count + 1, 1);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            if (closed)
            {
                owner.EmitConstant(Term.Tuple(operands.Select(item => item.Constant!).ToArray()), 0);
            }
            else
            {
                owner.EmitTupleHeader(XRegisterTag, operands.Count);
                foreach (var operand in operands)
                {
                    if (operand.Constant is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, saved[operand.Register]);
                    }
                }
            }

            if (deferred is null && slots > 0)
            {
                EmitRangeTrim(slots, 0);
            }
            var at = EmitBranchCall(transfer with
            {
                Module = receiver
            }, CallLocation(lookup, location));
            if (deferred is not null)
            {
                SaveOutgoingX(0, 0);
                EmitDetailRecordTest(
                    0,
                    steps[0].Arity,
                    steps[0].Tag,
                    invalid
                );
                EmitDeferredResultHead(
                    deferred,
                    steps[0].Index,
                    saved[deferred.Input],
                    slots,
                    at
                );
            }
            else
            {
                int input = 0;
                for (int i = 0; i < steps.Count; i++)
                {
                    var step = steps[i];
                    EmitDetailRecordTest(
                        input,
                        step.Arity,
                        step.Tag,
                        invalid
                    );
                    int destination = i + 1 < steps.Count ? 1 : 0;
                    owner.EmitTuplePart(input, step.Index, destination);
                    input = destination;
                }
                owner.EmitFrameReturn();
            }
            EmitColumnMatchFailure(
                invalid,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
