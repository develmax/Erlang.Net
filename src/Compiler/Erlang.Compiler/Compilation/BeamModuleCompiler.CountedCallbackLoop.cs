using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedTailMatrix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: var inputs, Body: Expr.If
                        {
                            Clauses: [_, ..,
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Variable left, Right: Expr.Variable right
                                } append
                            }]
                        } decision
                    }]
                || !IndependentVariables(inputs) || inputs.Any(IsWildcard) || left.Name == right.Name)
                return false;

            var registers = inputs.Cast<Erlang.Pattern.Variable>().Select((p, i) => (p.Name, i)).ToDictionary(p => p.Name, p => p.i);
            if (!registers.TryGetValue(left.Name, out var a) || !registers.TryGetValue(right.Name, out var b))
                return false;

            var plans = new List<(List<Atom> Keys, Expr.Call Call, List<(int, int)> Moves)>();
            string? selector = null;
            foreach (var arm in decision.Clauses.SkipLast(1))
            {
                if (arm is not { Guard: { } guard, Body: Expr.Call call } || !TryResolveOrdinaryCallTarget(call, out _))
                    return false;

                var keys = new List<Atom>();
                selector ??= registers.Keys.FirstOrDefault(name => ReadAtomGuardKeys(guard, name, []));
                if (selector is null || !ReadAtomGuardKeys(guard, selector, keys) || keys.Count == 0)
                    return false;

                var moves = new List<(int, int)>();
                var sources = new HashSet<int>();
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (call.Arguments[i] is not Expr.Variable parameter || !registers.TryGetValue(parameter.Name, out int source) || !sources.Add(source))
                        return false;

                    if (i != source)
                        moves.Add((i, source));
                }

                plans.Add((keys, call, moves));
            }

            var labels = plans.SelectMany(plan => plan.Keys).ToArray();
            if (selector is null || labels.Length < 2 || labels.Distinct().Count() != labels.Length)
                return false;

            var paths = plans.AsEnumerable().Reverse().Select(plan => (Plan: plan, Label: Label())).ToArray();
            int fallback = Label();
            EmitAtomMatrixSelection(
                registers[selector],
                fallback,
                paths.SelectMany(p => p.Plan.Keys.Select(key => (key, p.Label)))
                .OrderBy(p => p.key, Comparer<Atom>.Create(CompareAtoms))
            );
            foreach (var (plan, label) in paths)
            {
                Mark(label);
                owner.EmitOrderedTailMoves(plan.Moves, []);
                EmitPreparedTail(plan.Call, location);
            }

            Mark(fallback);
            owner.EmitOrderedTailMoves(new[] { (0, a), (1, b) }.Where(pair => pair.Item1 != pair.Item2).ToList(), []);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));

            return true;
        }

        // The recursive edge keeps the callback and changes a number by an
        // integer. Each nonrecursive entry must supply a unary closure and
        // a successful arithmetic result on the straight-line prefix.
        private bool HasClosedCountedCallback(FunctionDefinition function, Expr.Call recursive)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recursive))
                    return true;

                if (call.Arguments is not [_, Expr.Variable callback, Expr.Variable count])
                    return false;

                foreach (var row in caller.Clauses)
                {
                    if (row.Body is not Expr.Sequence sequence)
                        continue;

                    bool knownCallback = false;
                    bool knownCount = false;
                    foreach (var node in sequence.Items)
                    {
                        if (ReferenceEquals(node, call) || node is Expr.Match hit && ReferenceEquals(hit.Value, call))
                        {
                            seeded = true;

                            return knownCallback && knownCount;
                        }

                        if (node is not Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: var producer })
                            continue;

                        if (target.Name == count.Name && producer is Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus
                            or ErlangOperators.Multiply or ErlangOperators.Divide
                            })
                            knownCount = true;

                        if (target.Name == callback.Name && (producer is Expr.Fun { Clauses: [{ Patterns.Count: 1 }, ..] }
                            || producer is Expr.Call { Module: null, DynamicRemote: false } local
                                && localFunctions.TryGetValue((local.Function, local.Arguments.Count), out var factory)
                                && !owner.IsDeclaredNative((factory.Name, factory.Arity))
                                && factory.Clauses.All(arm => arm.Body is Expr.Fun { Clauses: [{ Patterns.Count: 1 }, ..] })))
                            knownCallback = true;
                    }
                }

                return false;
            }
            ) && seeded;
        }

        private bool TryEmitCountedCallbackLoop(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable items, Erlang.Pattern.Variable ignored,
                        Erlang.Pattern.Literal { Value: Integer stop }], Body: Expr.Variable rest
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable callback, Erlang.Pattern.Variable count], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Apply { Function: Expr.Variable target, Arguments: [Expr.Variable item] } apply,
                            Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, Expr.Variable again,
                                Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step } } update]
                            } recur]
                        }
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable last], Body: var empty }]
                || !DistinctBindings(items) || !IndependentVariables([ignored], items) || rest.Name != items.Name
                || !DistinctBindings(
                    head,
                    tail,
                    callback,
                    count
                ) || target.Name != callback.Name || item.Name != head.Name || next.Name != tail.Name
                || again.Name != callback.Name || value.Name != count.Name || recur.Function != function.Name || !IsEmptyListPattern(nil)
                || !IsNilExpression(empty) || !IndependentVariables([unused, last]) || !TryResolveOrdinaryCallTarget(recur, out _)
                || !HasClosedCountedCallback(function, recur))
                return false;

            int exhausted = Label();
            int done = Label();
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.EmitTypedRegister(2, NumberTypeBits);
            owner.LiteralOperand(stop);
            owner.EmitNonemptyList(0, exhausted);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(1, FunTypeBits);
            owner.EmitArithmeticLine(update.SourceLine, ref at);
            EmitCheckedArithmetic(update.Operator, 0);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(recur, 3, at);
            Mark(exhausted);
            EmitProjectionTest(IsNil, 0, failure);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
