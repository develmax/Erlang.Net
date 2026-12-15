using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Retry edges carry the tail and all invariant arguments. The head
        // dies at its last use even though a later test may still retry.
        private bool TryEmitMaybeListLoop(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null } empty,
                {
                    Guard: null,
                    Body: Expr.Maybe
                    {
                        Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Call retry }]
                    } chain
                } step]
                || chain.Items.Count < 2 || !IsWildcard(ignored)
                || !HasOrdinaryClosedTryTarget(retry) || retry.Function != function.Name
                || retry.Arguments.Count != function.Arity || !AttributeLiteral.TryNormalizeConstant(empty.Body, out var result))
            {
                return false;
            }

            int column = -1;
            var fixedInputs = new Dictionary<string, int>(StringComparer.Ordinal);
            string? head = null;
            string? tail = null;
            for (int i = 0; i < function.Arity; i++)
            {
                if (retry.Arguments[i] is not Expr.Variable next)
                {
                    return false;
                }

                if (column < 0 && empty.Patterns[i] is Erlang.Pattern.List { Items.Count: 0, Tail: null }
                    && step.Patterns[i] is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t }
                    && !IsWildcard(h) && !IsWildcard(t) && h.Name != t.Name && next.Name == t.Name)
                {
                    column = i;
                    head = h.Name;
                    tail = t.Name;
                }
                else if (empty.Patterns[i] is not Erlang.Pattern.Variable unused || !IsWildcard(unused)
                    || step.Patterns[i] is not Erlang.Pattern.Variable input || IsWildcard(input)
                    || next.Name != input.Name || !fixedInputs.TryAdd(input.Name, i))
                {
                    return false;
                }
            }

            if (head is null || tail is null || fixedInputs.ContainsKey(head) || fixedInputs.ContainsKey(tail))
            {
                return false;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [tail] = 0, [head] = 1 };
            foreach (var input in fixedInputs.OrderByDescending(input => input.Value))
            {
                slots.Add(input.Key, slots.Count);
            }

            var tests = new List<(Expr.Call Call, Atom Expected, string[] Inputs)>();
            int lastHeadUse = -1;
            foreach (var operation in chain.Items)
            {
                if (operation is not Expr.MaybeMatch { Pattern: Erlang.Pattern.Literal { Value: Atom atom }, Value: Expr.Call call }
                    || !TryResolveOrdinaryCallTarget(call, out _) || call.Arguments.Count == 0
                    || call.Arguments.Any(arg => arg is not Expr.Variable v || !slots.ContainsKey(v.Name)))
                {
                    return false;
                }

                var inputs = call.Arguments.Cast<Expr.Variable>().Select(variable => variable.Name).ToArray();
                if (inputs.Contains(head))
                {
                    lastHeadUse = tests.Count;
                }

                tests.Add((call, atom, inputs));
            }

            if (lastHeadUse < 1)
            {
                return false;
            }

            int nil = Label();
            int again = Label();
            owner.Op(IsNonemptyList, LabelTag, nil);
            owner.Operand(XRegisterTag, column);
            EmitFrameAllocation(function.Arity, slots.Count);
            foreach (var input in fixedInputs.OrderByDescending(input => input.Value))
            {
                SaveOutgoingX(input.Value, slots[input.Key]);
            }

            owner.EmitListParts(
                column,
                YRegisterTag,
                slots[head],
                YRegisterTag,
                slots[tail]
            );
            var at = location;
            for (int i = 0; i < tests.Count; i++)
            {
                var (call, expected, inputs) = tests[i];
                foreach (int target in Enumerable.Range(1, inputs.Length - 1).OrderBy(x => slots[inputs[x]]))
                {
                    ReloadOutgoingY(slots[inputs[target]], target);
                }

                // An incoming X register is still valid before the first
                // call if no preceding argument move overwrote it.
                if (i == lastHeadUse && inputs[0] != head)
                {
                    owner.EmitSlotKills([slots[head]]);
                }

                if (i == 0 && fixedInputs.TryGetValue(inputs[0], out int source) && source >= inputs.Length)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        source,
                        XRegisterTag,
                        0
                    );
                }
                else
                {
                    ReloadOutgoingY(slots[inputs[0]], 0);
                }

                if (i == lastHeadUse && inputs[0] == head)
                {
                    owner.EmitSlotKills([slots[head]]);
                }

                at = EmitBranchCall(call, at);
                int type = ReadResultType(call, []) == AtomTypeBits ? AtomTypeBits : ReadCallResultUnion(call);
                owner.EmitAtomTest(
                    0,
                    expected.Name,
                    again,
                    type
                );
            }

            owner.EmitFrameReturn(slots.Count);
            Mark(again);
            ReloadOutgoingY(slots[tail], column);
            foreach (var input in fixedInputs.OrderByDescending(input => input.Value))
            {
                ReloadOutgoingY(slots[input.Key], input.Value);
            }

            EmitTerminalCallTail(
                retry,
                null,
                true,
                slots.Count
            );
            Mark(nil);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, column);
            owner.EmitLiteralReturn(result);

            return true;
        }

        private void EmitMaybe(Expr.Maybe conditional)
        {
            var incoming = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            bool hasMatch = conditional.Items.Any(item => item is Expr.MaybeMatch);
            int failure = hasMatch ? Label() : 0;
            int failedValue = hasMatch ? Slot() : 0;
            for (int index = 0; index < conditional.Items.Count; index++)
            {
                if (conditional.Items[index] is Expr.MaybeMatch match)
                {
                    Expression(match.Value);
                    int value = Save();
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        failedValue
                    );
                    Pattern(match.Pattern, value, failure);
                    if (index == conditional.Items.Count - 1)
                    {
                        Load(value);
                    }
                }
                else
                {
                    Expression(conditional.Items[index]);
                }
            }

            variables = incoming;
            if (!hasMatch)
            {
                return;
            }

            int done = Label();
            JumpTo(done);
            Mark(failure);
            if (conditional.Clauses.Count == 0)
            {
                Load(failedValue);
            }
            else
            {
                EmitCaseClauses(conditional.Clauses, failedValue, failureReason: ErlangErrorReasons.ElseClause);
            }

            Mark(done);
        }
    }
}
