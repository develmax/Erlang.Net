using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Inspect only the successful exits of a local, non-native
        // definition. The call itself must run even if its result is known.
        private Term? ReadCheckedArgumentConstant(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            Term? result = null;
            foreach (var row in localFunctions[(call.Function, call.Arguments.Count)].Clauses)
            {
                var expression = row.Body is Expr.Sequence { Items: [.., var last] } ? last : row.Body;
                if (owner.IsKnownNonreturningLocalResult(expression))
                {
                    continue;
                }

                var value = ReadResult(expression);
                if (value is not (Integer or Atom or Nil))
                {
                    return null;
                }

                if (result is not null && !result.Equals(value))
                {
                    return null;
                }

                result = value;
            }

            return result;
        }

        private bool TryEmitValidatedArgumentSeries(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Body: Expr.Call final } row]
                || final.Arguments.Count != function.Arity || !HasUnconditionalParameters(row)
                || !TryResolveOrdinaryCallTarget(final, out var module))
            {
                return false;
            }

            var calls = new List<Expr.Call>();
            var known = new Dictionary<int, Term>();
            for (int i = 0; i < function.Arity; i++)
            {
                if (row.Patterns[i] is not Erlang.Pattern.Variable input || IsWildcard(input))
                {
                    return false;
                }

                if (calls.Count == 0 && final.Arguments[i] is Expr.Variable pass && pass.Name == input.Name)
                {
                    continue;
                }

                if (final.Arguments[i] is not Expr.Call transform || !MatchesVariables(transform.Arguments, input)
                    || !TryResolveOrdinaryCallTarget(transform, out var target))
                {
                    return false;
                }

                calls.Add(transform with
                {
                    Module = target
                });
                if (ReadCheckedArgumentConstant(transform) is { } result)
                {
                    known.Add(i, result);
                }
            }

            if (known.Count == 0 || known.ContainsKey(function.Arity - 1))
            {
                return false;
            }

            var (frame, bindings, at) = EmitValidatedInputs(
                function.Arity,
                calls,
                known,
                retainLast: false
            );
            owner.EmitOrderedTailMoves(
                [(function.Arity - 1, 0)],
                known.Select(pair => (pair.Key, pair.Value)).ToList(),
                bindings.Select(pair => (pair.Key, pair.Value)).ToList()
            );
            EmitPreparedFrameTail(new EntryCall(
                final,
                module,
                [],
                []
            ), at, frame);

            return true;
        }

        // Save all inputs except the first to be transformed. With no
        // hole, swap the next input with the preceding call result. A
        // singleton result opens a hole that a later result can occupy.
        private (int Frame, Dictionary<int, int> Bindings, BeamSourceLocation At) EmitValidatedInputs(
            int arity,
            IReadOnlyList<Expr.Call> calls,
            Dictionary<int, Term> known,
            bool retainLast
        )
        {
            int first = arity - calls.Count;
            int frame = retainLast ? arity : arity - 1;
            EmitGeneralFrame(arity, initializedByMoves: arity - 1, slots: frame);
            var slots = new Dictionary<int, int>();
            for (int i = arity - 1; i >= 0; i--)
            {
                if (i != first)
                {
                    int slot = frame - arity + 1 + slots.Count;
                    slots.Add(i, slot);
                    SaveOutgoingX(i, slot);
                }
            }

            if (first > 0)
            {
                owner.MoveToX0(XRegisterTag, first);
            }
            var at = EmitBranchCall(calls[0], location);
            var holes = new Stack<int>();
            for (int i = first + 1; i < arity; i++)
            {
                int source = slots[i];
                slots.Remove(i);
                bool keep = !known.ContainsKey(i - 1);
                if (keep && holes.Count == 0)
                {
                    owner.Op(Swap, YRegisterTag, source);
                    owner.Operand(XRegisterTag, 0);
                    slots.Add(i - 1, source);
                }
                else
                {
                    if (keep)
                    {
                        int slot = holes.Pop();
                        SaveOutgoingX(0, slot);
                        slots.Add(i - 1, slot);
                    }

                    ReloadOutgoingY(source, 0);
                    if (i + 1 == arity && !retainLast)
                    {
                        int trim = source + 1;
                        EmitRangeTrim(trim, frame - trim);
                        frame -= trim;
                        foreach (int key in slots.Keys.ToArray())
                        {
                            slots[key] -= trim;
                        }
                    }
                    else
                    {
                        EmitFrameInitialization(source, source + 1);
                        holes.Push(source);
                    }
                }

                at = EmitBranchCall(calls[i - first], at);
            }

            if (retainLast)
            {
                SaveOutgoingX(0, 0);
                slots.Add(arity - 1, 0);
            }

            return (frame, slots, at);
        }

        private bool TryEmitValidatedEffectCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 3 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause]
                || sequence.Items.Count != function.Arity + 1 || !HasUnconditionalParameters(clause)
                || clause.Patterns.Any(IsWildcard) || clause.Patterns[0] is not Erlang.Pattern.Variable context
                || sequence.Items[^2] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable saved,
                    Value: Expr.Call { Arguments: [Expr.Variable initial, _, ..] } effect
                }
                || effect.Arguments.Count >= FirstReservedXRegister || initial.Name != context.Name
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule)
                || ReadConstantArguments(effect.Arguments.Skip(1)) is not { } extra
                || sequence.Items[^1] is not Expr.Case
                {
                    Value: Expr.Call check,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Call { Arguments: [Expr.Variable arg, var tag, Expr.Variable forwarded] } commit,
                                    Expr.Literal { Value: Atom literal }
                                ]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable result }
                    ]
                }
                || other.Name != result.Name || arg.Name != context.Name || forwarded.Name != saved.Name
                || !TryFoldSourceConstant(tag, out var marker) || !HasMandatoryLiteralReturn(commit, literal)
                || !HasOrdinaryClosedTryTarget(commit) || !TryResolveOrdinaryCallTarget(check, out var checkModule))
            {
                return false;
            }

            var variables = new List<Erlang.Pattern.Variable> { context };
            var transforms = new List<Expr.Call>();
            for (int i = 1; i < function.Arity; i++)
            {
                if (clause.Patterns[i] is not Erlang.Pattern.Variable parameter
                    || sequence.Items[i - 1] is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: Expr.Call transform }
                    || !MatchesVariables(transform.Arguments, parameter)
                    || !TryResolveOrdinaryCallTarget(transform, out var module))
                {
                    return false;
                }

                transforms.Add(transform with
                {
                    Module = module
                });
                variables.Add(variable);
            }

            if (!DistinctBindings([.. clause.Patterns.Cast<Erlang.Pattern.Variable>(), .. variables.Skip(1), saved, other])
                || !MatchesVariables(check.Arguments, variables.ToArray()))
            {
                return false;
            }

            var (frame, slots, at) = EmitValidatedInputs(
                function.Arity,
                transforms,
                [],
                retainLast: true
            );
            ReloadOutgoingY(slots[0], 1);
            owner.EmitOrderedTailMoves([(0, 1)], extra.Select((term, i) => (i + 1, term)).ToList());
            at = EmitBranchCall(effect with
            {
                Module = effectModule
            }, at);

            // Keep X0 until the first argument's saved slot becomes
            // available for the intermediate result. Stage the context
            // one register above the arguments of the checking call.
            int scratch = check.Arguments.Count;
            owner.EmitOrderedTailMoves([], [], [(1, slots[1]), (scratch, slots[0])]);
            SaveOutgoingX(0, slots[1]);
            var loads = slots.Where(item => item.Key >= 2).Select(item => (item.Key, item.Value)).ToList();
            owner.EmitOrderedTailMoves(
                [],
                [],
                loads,
                loads.Select(load => load.Value).Order().ToArray()
            );
            owner.MoveToX0(XRegisterTag, scratch);
            at = EmitBranchCall(check with
            {
                Module = checkModule
            }, at);
            int otherCase = Label();
            owner.EmitAtomTest(0, key.Name, otherCase);
            owner.EmitOrderedTailMoves([], [(1, marker)], [(0, slots[0]), (2, slots[1])]);
            EmitPreparedFrameTail(new EntryCall(
                commit,
                null,
                [],
                []
            ), at, frame);
            Mark(otherCase);
            owner.EmitFrameReturn(frame);

            return true;
        }
    }
}
