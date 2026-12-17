using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_pre_codegen:find_yregs_is intersects uses with definitions
        // killed by calls. A map constructed before a nested call is one live
        // definition. Inputs consumed by the map and that call remain in X.
        private bool TryEmitRetainedMapCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Body: Expr.Call tail } row]
                || !HasUnconditionalParameters(row) || !TryResolveOrdinaryCallTarget(tail, out var module)
                || tail.Arguments.Count >= FirstReservedXRegister || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            if (row.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToArray();
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < names.Length; index++)
            {
                if (names[index] != VariableScopeNames.Wildcard && !inputs.TryAdd(names[index], index))
                {
                    return false;
                }
            }

            var constants = new List<(int Destination, Term Value)>();
            Expr.Map? map = null;
            EntryCall? operation = null;
            int mapPosition = -1;
            int resultPosition = -1;
            for (int index = 0; index < tail.Arguments.Count; index++)
            {
                var argument = tail.Arguments[index];
                if (TryFoldSourceConstant(argument, out var literal))
                {
                    constants.Add((index, literal));
                }
                else if (argument is Expr.Variable forwarded && index < names.Length && names[index] == forwarded.Name)
                {
                    continue;
                }
                else if (argument is Expr.Map { Base: null } construction && map is null && operation is null)
                {
                    map = construction;
                    mapPosition = index;
                }
                else if (argument is Expr.Call call && map is not null && operation is null
                    && ReadEntryCall(call, names) is { } entry)
                {
                    operation = entry;
                    resultPosition = index;
                }
                else
                {
                    return false;
                }
            }

            if (map is null)
            {
                return false;
            }

            if (operation is null)
            {
                return TryEmitMapCallbackArgument(
                    map,
                    mapPosition,
                    tail with
                    {
                        Module = module
                    },
                    constants,
                    function.Arity
                );
            }

            if (constants.Count + 2 != tail.Arguments.Count || ReadCallArgumentConstructions(
                [map],
                -1,
                new Dictionary<string, int>(),
                inputs: inputs,
                allowMap: true,
                reservedRegisters: Enumerable.Range(0, function.Arity).ToArray()
            ) is not { Constructions: [{ MapLive: not null }] } plan)
            {
                return false;
            }

            // The final put_map_assoc has its own GC point. Its result is
            // written directly to Y, so no X copy remains in the plan.
            EmitFrameAllocation(function.Arity, 1);
            EmitFrameInitialization(0, 1);
            EmitCallArgumentConstructions(plan with
            {
                Moves = []
            }, -1, finalMapSlot: 0);
            EmitEntryCall(operation);
            owner.EmitOrderedTailMoves([(resultPosition, 0)], constants, [(mapPosition, 0)]);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), CallLocation(operation.Call, location), 1);

            return true;
        }

        private bool TryEmitMapCallbackArgument(
            Expr.Map map,
            int destination,
            Expr.Call tail,
            List<(int Destination, Term Value)> constants,
            int arity
        )
        {
            if (map.Fields is not [{ Exact: false, Key: var key, Value: Expr.FunctionReference reference }]
                || !TryFoldSourceConstant(key, out var literal) || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || destination != arity)
            {
                return false;
            }

            owner.EmitClosureAllocation(0, arity, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, destination);
            EmitMapInstruction(
                false,
                0,
                null,
                arity + 1,
                1,
                destination
            );
            owner.LiteralOperand(literal);
            owner.Operand(XRegisterTag, destination);
            owner.EmitOrderedTailMoves([], constants);
            EmitPreparedTail(tail, location);

            return true;
        }

        // A successful projection of a private map argument can use
        // put_map_assoc without an intervening badmap block. Validate
        // both continuations and every call site before emitting the test.
        private bool TryEmitNestedMapAlternatives(FunctionDefinition function)
        {
            int arity = function.Arity;
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || arity < 2 || arity >= FirstReservedXRegister
                || function.Clauses is not
                [
                { Guard: null, Body: Expr.Map first } specialized,
                { Guard: null, Body: Expr.Call next } general
                ]
                || !HasUnconditionalParameters(general) || next.Arguments.Count != arity
                || next.Arguments[^1] is not Expr.Map second
                || !TryResolveOrdinaryCallTarget(next, out var target))
            {
                return false;
            }

            int selector = -1;
            Term? key = null;
            var left = new Dictionary<string, int>(StringComparer.Ordinal);
            var right = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < arity; i++)
            {
                if (general.Patterns[i] is not Erlang.Pattern.Variable input || IsWildcard(input)
                    || !right.TryAdd(input.Name, i)
                    || i < arity - 1 && (next.Arguments[i] is not Expr.Variable copy || copy.Name != input.Name))
                {
                    return false;
                }

                if (specialized.Patterns[i] is Erlang.Pattern.Literal literal && i != arity - 1
                    && selector < 0 && literal.Value is Atom or Integer)
                {
                    selector = i;
                    key = literal.Value;
                }
                else if (specialized.Patterns[i] is not Erlang.Pattern.Variable variable
                    || !IsWildcard(variable) && !left.TryAdd(variable.Name, i))
                {
                    return false;
                }
            }

            if (selector < 0 || Read(first, left, false) is not { } direct
                || Read(second, right, true) is not { } forward
                || !HasClosedCarrierColumn(function, arity - 1, MapTypeBits))
            {
                return false;
            }

            int fallback = Label();
            EmitColumnComparison(selector, key!, fallback);
            direct();
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            forward();
            EmitPreparedTail(next with
            {
                Module = target
            }, location);

            return true;

            Action? Read(Expr.Map update, Dictionary<string, int> inputs, bool forwarded)
            {
                if (update is not
                    {
                        Base: Expr.Variable source,
                        Fields: [{ Exact: false, Key: var index, Value: Expr.Map { Base: null } inner }]
                    }
                    || !inputs.TryGetValue(source.Name, out int register) || register != arity - 1
                    || !TryFoldSourceConstant(index, out var field)
                    || ReadCallArgumentConstructions(
                        [inner],
                        -1,
                        new Dictionary<string, int>(),
                        inputs: inputs,
                        allowMap: true,
                        reservedRegisters: Enumerable.Range(0, arity).ToArray()
                    ) is not { Constructions: [{ MapLive: not null } producer] } plan)
                {
                    return null;
                }

                // A terminal update may overwrite X0. When the other arguments
                // flow to the tail call, the nested result needs a fresh X.
                int temporary = forwarded ? arity : 0;

                return () =>
                {
                    EmitCallArgumentConstructions(plan with
                    {
                        Moves = [],
                        Constructions = [producer with { Register = temporary }]
                    }, -1);
                    EmitMapInstruction(
                        false,
                        0,
                        register,
                        forwarded ? arity + 1 : arity,
                        1,
                        forwarded ? register : 0
                    );
                    owner.LiteralOperand(field);
                    owner.Operand(XRegisterTag, temporary);
                };
            }
        }
    }
}
