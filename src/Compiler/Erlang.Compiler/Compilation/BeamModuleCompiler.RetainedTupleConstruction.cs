using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedTupleConstruction(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null } or { CaptureCount: > 0 }
                || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            IReadOnlyList<Expr> body = clause.Body switch
            {
                Expr.Sequence sequence => sequence.Items,
                Expr.Tuple inline => FlattenCallArguments([], inline),
                _ => []
            };
            if (body is not
                [
                    Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                    Value: Expr.Call producer
                },
                    Expr.Tuple continuation
                ])
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal) { binding.Name };
            var parameters = new string[clause.Patterns.Count];
            int tupleInput = -1;
            int tupleArity = 0;
            for (int input = 0; input < parameters.Length; input++)
            {
                var pattern = clause.Patterns[input];
                if (pattern is Pattern.Variable parameter && Bind(parameter))
                {
                    parameters[input] = parameter.Name;
                    continue;
                }

                if (tupleInput >= 0 || pattern is not Pattern.Tuple tuple)
                {
                    return false;
                }

                tupleInput = input;
                tupleArity = tuple.Items.Count;
                parameters[input] = VariableScopeNames.Wildcard;
                for (int field = 0; field < tupleArity; field++)
                {
                    if (tuple.Items[field] is not Pattern.Variable variable || !Bind(variable))
                    {
                        return false;
                    }

                    if (variable.Name != VariableScopeNames.Wildcard)
                    {
                        fields.Add(variable.Name, field);
                    }
                }
            }

            if (tupleInput < 0)
            {
                return false;
            }

            string[] early = producer.Arguments.OfType<Expr.Variable>().Select(variable => variable.Name)
                .Where(fields.ContainsKey).Distinct(StringComparer.Ordinal).ToArray();
            var late = LocalFunctionEntries.Walk(continuation).OfType<Expr.Variable>().Select(variable => variable.Name)
                .ToHashSet(StringComparer.Ordinal);
            string? carried = early is [var firstRead] && late.Remove(firstRead) ? firstRead : null;
            if (early.Length > 1 || !late.Remove(binding.Name)
                || late.Count < 2 || late.Any(name => !fields.ContainsKey(name))
                || late.Count >= FirstReservedXRegister)
            {
                return false;
            }

            if (carried is null && early is [var read])
            {
                parameters[tupleInput] = read;
            }

            if (ReadEntryCall(producer, parameters, carried is null ? null : [carried]) is not { } call)
            {
                return false;
            }

            var ordered = late.OrderBy(name => fields[name]).ToArray();
            var inputs = ordered.Select((name, offset) => (name, register: offset + 1))
                .ToDictionary(input => input.name, input => input.register, StringComparer.Ordinal);
            inputs.Add(binding.Name, 0);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            if (carried is not null)
            {
                saved.Add(carried, 0);
            }

            if (ReadCallArgumentConstructions(
                [continuation],
                -1,
                saved,
                inputs: inputs
            ) is not { } constructor)
            {
                return false;
            }

            // Keep the checked carrier through the producer and retain any field that it consumes
            // when the result uses the same value again.
            owner.EmitTupleCheck(tupleInput, tupleArity, owner.nextLabel - 2);
            int carrier = saved.Count;
            int frame = carrier + 1;
            EmitFrameAllocation(Math.Max(tupleInput + 1, EntryCallLiveCount(call, parameters)), frame);
            owner.MoveRegister(
                XRegisterTag,
                tupleInput,
                YRegisterTag,
                carrier
            );
            if (carried is not null)
            {
                owner.Op(GetTupleElement, XRegisterTag, tupleInput);
                owner.Operand(BeamWire.UnsignedTag, fields[carried]);
                owner.Operand(YRegisterTag, saved[carried]);
            }
            else if (early is [var projected])
            {
                int destination = tupleInput;
                int[] uses = producer.Arguments.Select((argument, index) =>
                    argument is Expr.Variable variable && variable.Name == projected ? index : -1
                ).Where(index => index >= 0).ToArray();
                if (uses is [var outgoing] && outgoing != tupleInput
                    && call.Moves.All(move => move.Source != outgoing))
                {
                    // No outgoing move reads the argument displaced by the direct projection.
                    destination = outgoing;
                    call = call with { Moves = call.Moves.Where(move => move.Destination != outgoing).ToList() };
                }

                owner.EmitTuplePart(tupleInput, fields[projected], destination);
            }

            if (carried is null)
            {
                EmitEntryCall(call);
            }
            else
            {
                owner.EmitOrderedTailMoves(call.Moves, call.Constants, call.SavedInputs);
                owner.EmitCallLine(producer, location);
                Call(call.Module, producer.Function, producer.Arguments.Count);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, constructor.Constructions.Sum(item => item.HeapWords));
            owner.Operand(BeamWire.UnsignedTag, 1);
            foreach (string name in ordered)
            {
                owner.EmitTuplePart(
                    carrier,
                    fields[name],
                    inputs[name],
                    inputTag: YRegisterTag
                );
            }

            EmitCallArgumentConstructions(constructor, -1, heapChecked: true);
            owner.EmitFrameReturn(frame);

            return true;

            bool Bind(Pattern.Variable variable) => variable.Name == VariableScopeNames.Wildcard || names.Add(variable.Name);
        }
    }
}
