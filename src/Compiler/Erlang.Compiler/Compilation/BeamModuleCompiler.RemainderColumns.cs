using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RegisterRemainder(
            Expr.Binary Operation,
            int Input,
            Integer Modulus,
            long Limit
        );

        private static RegisterRemainder? ReadRegisterRemainder(Clause row, Expr expression)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.Remainder, Left: Expr.Variable source,
                    Right: Expr.Literal { Value: Integer modulus }
                } operation || modulus.Value <= 1 || modulus.Value > long.MaxValue)
            {
                return null;
            }
            int register = Array.FindIndex(row.Patterns.ToArray(), item =>
                item is Erlang.Pattern.Variable variable && !IsWildcard(variable) && variable.Name == source.Name);

            return register < 0 ? null : new(
                operation,
                register,
                modulus,
                (long)modulus.Value - 1
            );
        }

        private void EmitRegisterRemainder(
            RegisterRemainder plan,
            int live,
            int destination,
            int failure = 0
        )
        {
            if (failure == 0)
            {
                var at = location;
                owner.EmitArithmeticLine(plan.Operation.SourceLine, ref at);
            }
            owner.Op(GcBifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Operation.Operator, 2));
            owner.Operand(XRegisterTag, plan.Input);
            owner.LiteralOperand(plan.Modulus);
            owner.Operand(XRegisterTag, destination);
        }

        private sealed record SwappedEffect(Expr.Call Call, Term Last);

        private bool TryEmitSwappedRemainderEffects(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Case { Clauses: [_, _, .., { Patterns: [var key] }] } choice
                } row
                ] || !DistinctBindings(a, b) || !IsEffectWildcard(key)
                || ReadRegisterRemainder(row, choice.Value) is not { } remainder)
            {
                return false;
            }

            var table = new SortedDictionary<long, SwappedEffect[]>();
            SwappedEffect[]? fallback = null;
            foreach (var branch in choice.Clauses)
            {
                if (branch.Guard is not null)
                {
                    return false;
                }
                var actions = new List<SwappedEffect>();
                Expr[] body = branch.Body is Expr.Sequence sequence ? sequence.Items.ToArray() : [branch.Body];
                foreach (var effect in body)
                {
                    if (effect is not Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, var last] } call
                        || x.Name != b.Name || y.Name != a.Name || !TryFoldSourceConstant(last, out var constant)
                        || !TryResolveOrdinaryCallTarget(call, out var module))
                    {
                        return false;
                    }
                    actions.Add(new(call with { Module = module }, constant));
                }
                if (actions.Count == 0 || fallback is not null)
                {
                    return false;
                }
                if (branch.Patterns is [Erlang.Pattern.Literal { Value: Integer number }]
                    && number.Value >= -remainder.Limit && number.Value <= remainder.Limit
                    && table.TryAdd((long)number.Value, actions.ToArray()))
                {
                    continue;
                }
                if (branch.Patterns is not [var otherwise] || !IsEffectWildcard(otherwise))
                {
                    return false;
                }
                fallback = actions.ToArray();
            }
            if (fallback is null)
            {
                return false;
            }

            int other = Label();
            var entries = table.Reverse().Select(p => (p.Key, p.Value, Entry: Label())).ToArray();
            EmitRegisterRemainder(remainder, 2, 2);
            owner.EmitMembershipSelect(
                2,
                other,
                entries.Reverse().Select(p => ((Term)Term.I(p.Key), p.Entry)),
                IntegerTypeBits,
                (-remainder.Limit, remainder.Limit)
            );
            foreach (var (selected, actions, entry) in entries)
            {
                Mark(entry);
                EmitEffects(actions, selected);
            }
            Mark(other);
            EmitEffects(fallback, null);

            return true;

            void EmitEffects(SwappedEffect[] effects, long? selected)
            {
                var at = location;
                bool framed = effects.Length > 1;
                if (framed)
                {
                    EmitBranchFrame(2, 0);
                }
                for (int i = 0; i < effects.Length; i++)
                {
                    var effect = effects[i];
                    if (i == 0)
                    {
                        // A two-live allocation invalidates the selector in X2.
                        if (framed || selected is null || effect.Last is not Integer known || known.Value != selected.Value)
                        {
                            owner.EmitConstant(effect.Last, 2);
                        }
                        owner.Op(Swap, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                    }
                    else
                    {
                        ReloadOutgoingY(1, 1);
                        owner.EmitConstant(effect.Last, 2);
                        ReloadOutgoingY(0, 0);
                    }
                    if (i + 1 < effects.Length)
                    {
                        at = EmitBranchCall(effect.Call, at);
                    }
                    else if (framed)
                    {
                        EmitPreparedFrameTail(new EntryCall(
                            effect.Call,
                            effect.Call.Module,
                            [],
                            []
                        ), at, 2);
                    }
                    else
                    {
                        EmitRegisterTailTarget(effect.Call, 3, at);
                    }
                }
            }
        }

        private sealed record RemainderAction(int Live, Action Emit);

        private RemainderAction? ReadRemainderAction(Clause row)
        {
            if (TryFoldSourceConstant(row.Body, out var literal))
            {
                return new(0, () => owner.EmitLiteralReturn(literal));
            }
            if (row.Body is Expr.Variable variable && Input(variable.Name) is int source && source > 0)
            {
                return new(source + 1, () =>
                {
                    owner.MoveToX0(XRegisterTag, source);
                    owner.instructions.WriteByte(Return);
                });
            }
            if (ReadRegisterRemainder(row, row.Body) is { } direct)
            {
                return new(direct.Input + 1, () =>
                {
                    EmitRegisterRemainder(direct, direct.Input + 1, 0);
                    owner.instructions.WriteByte(Return);
                });
            }
            if (row.Body is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: var prefix,
                    Right: Expr.Call { Arguments: [Expr.Variable value] } convert
                }
                && Input(value.Name) is int input && input >= 0 && TryResolveOrdinaryCallTarget(convert, out var target)
                && TryFoldSourceConstant(prefix, out var list))
            {
                var cells = new List<Term>();
                while (list is Cons cons)
                {
                    cells.Add(cons.Head);
                    list = cons.Tail;
                }
                if (list is not Nil || cells.Count is 0 or > MaximumFoldedLiteralAppendLength)
                {
                    return null;
                }

                return new(
                    input + 1,
                    () =>
                {
                    EmitFrameAllocation(input + 1, 0);
                    owner.MoveToX0(XRegisterTag, input);
                    EmitBranchCall(convert with { Module = target }, location);
                    EmitOwnedRecordHeap(ConsHeapWords * cells.Count, 1);
                    foreach (var head in cells.AsEnumerable().Reverse())
                    {
                        EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
                    }
                    owner.EmitFrameReturn(0);
                }
                );
            }
            if (row.Body is Expr.Call { Arguments: [Expr.Call { Arguments.Count: 0 } inner, var parameter] } outer
                && TryResolveOrdinaryCallTarget(inner, out var initial)
                && TryResolveOrdinaryCallTarget(outer, out var module) && TryFoldSourceConstant(parameter, out var argument))
            {
                return new(
                    0,
                    () =>
                {
                    EmitFrameAllocation(0, 0);
                    var at = EmitBranchCall(inner with { Module = initial }, location);
                    owner.EmitConstant(argument, 1);
                    EmitPreparedFrameTail(new EntryCall(
                        outer,
                        module,
                        [],
                        []
                    ), at, 0);
                }
                );
            }

            return null;

            int? Input(string name)
            {
                int register = Array.FindIndex(row.Patterns.ToArray(), item =>
                    item is Erlang.Pattern.Variable field && !IsWildcard(field) && field.Name == name);

                return register < 0 ? null : register;
            }
        }

        private sealed record RemainderAlternative(
            Integer? Key,
            RegisterRemainder? Check,
            Integer? Compare,
            RemainderAction Result
        );

        private bool TryEmitRemainderColumns(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Clauses.Count < 2 || function.Clauses[^1] is not { Guard: null } last
                || !IndependentVariables(last.Patterns) || ReadRemainderAction(last) is not { } defaultAction)
            {
                return false;
            }

            int column = -1;
            var alternatives = new List<RemainderAlternative>();
            bool arithmetic = false;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                var tests = row.Patterns.Select((field, index) => (field, index))
                    .Where(p => p.field is not Erlang.Pattern.Variable).ToArray();
                if (tests.Length > 1 || !IndependentVariables(row.Patterns.OfType<Erlang.Pattern.Variable>())
                    || ReadRemainderAction(row) is not { } result)
                {
                    return false;
                }

                Integer? key = null;
                if (tests is [(Erlang.Pattern.Literal { Value: Integer number }, var register)]
                    && (column < 0 || column == register) && alternatives.All(arm => !number.Equals(arm.Key)))
                {
                    key = number;
                    column = register;
                }
                else if (tests.Length != 0 || function.Clauses.Count != 2)
                {
                    return false;
                }

                RegisterRemainder? check = null;
                Integer? comparison = null;
                if (row.Guard is not null)
                {
                    if (row.Guard is not Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: var dividend,
                            Right: Expr.Literal { Value: Integer expected }
                        }
                        || ReadRegisterRemainder(row, dividend) is not { } plan || expected.Value < -plan.Limit || expected.Value > plan.Limit
                        || result.Live > 0 && row.Body is not Expr.Variable || defaultAction.Live != 0)
                    {
                        return false;
                    }
                    check = plan;
                    comparison = expected;
                }
                arithmetic |= check is not null || ReadRegisterRemainder(row, row.Body) is not null;
                alternatives.Add(new(
                    key,
                    check,
                    comparison,
                    result
                ));
            }
            if (!arithmetic)
            {
                return false;
            }

            int fail = Label();
            if (alternatives.Count > 1)
            {
                var table = alternatives.OrderByDescending(row => row.Key!.Value).Select(row => (row, Entry: Label())).ToArray();
                owner.EmitMembershipSelect(column, fail, table.Reverse().Select(p => ((Term)p.row.Key!, p.Entry)));
                foreach (var (arm, label) in table)
                {
                    Mark(label);
                    EmitArm(arm);
                }
            }
            else
            {
                if (alternatives[0].Key is { } key)
                {
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.Operand(XRegisterTag, column);
                    owner.LiteralOperand(key);
                }
                EmitArm(alternatives[0]);
            }
            Mark(fail);
            defaultAction.Emit();

            return true;

            void EmitArm(RemainderAlternative arm)
            {
                if (arm.Check is { } plan)
                {
                    EmitRegisterRemainder(
                        plan,
                        Math.Max(plan.Input + 1, arm.Result.Live),
                        0,
                        fail
                    );
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        -plan.Limit,
                        plan.Limit
                    );
                    owner.LiteralOperand(arm.Compare!);
                }
                arm.Result.Emit();
            }
        }
    }
}
