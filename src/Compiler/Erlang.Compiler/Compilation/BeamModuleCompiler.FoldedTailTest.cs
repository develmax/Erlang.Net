using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Move the construction of a constant list suffix into the
        // producing arms. Each result must fold without evaluating any
        // expression before its source guard.
        private Action<List<Action>>? PlanFoldedTailTest(Expr body, string input, int register)
        {
            if (body is not Expr.List
                {
                    Tail: null, Items: [.., Expr.If
                    {
                        Clauses: [
                        { Guard: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call test }, Body: var rejected },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var accepted }]
                    }]
                } list
                || !IsTotalTypeGuard(test) || test.Arguments is not [Expr.Variable value] || value.Name != input
                || !Leaf(rejected, out var other))
            {
                return null;
            }

            if (Leaf(accepted, out var direct))
            {
                return _ =>
                {
                    int invalid = Label();
                    EmitProjectionTest(TypeGuardOpcode(test), register, invalid);
                    owner.EmitLiteralReturn(direct);
                    Mark(invalid);
                    owner.EmitLiteralReturn(other);
                };
            }

            if (accepted is not Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable arg] } call } decision
                || arg.Name != input || !IsDirectExternal(call) || !IsBooleanCase(decision))
            {
                return null;
            }

            var first = (Erlang.Pattern.Literal)decision.Clauses[0].Patterns[0];
            int positive = first.Value.Equals(Term.A(ErlangBooleanAtoms.True)) ? 0 : 1;
            if (!Leaf(decision.Clauses[positive].Body, out var yes) || !Leaf(decision.Clauses[1 - positive].Body, out var no))
            {
                return null;
            }

            return failures =>
            {
                int skip = Label();
                int win = Label();
                int lose = Label();
                int bad = Label();
                EmitProjectionTest(TypeGuardOpcode(test), register, skip);
                EmitFrameAllocation(register + 1, 0);
                if (register != 0)
                {
                    owner.MoveToX0(XRegisterTag, register);
                }

                var at = EmitBranchCall(call, location);
                EmitBooleanSelector(win, lose, bad);
                owner.EmitConstant(yes, 0);
                owner.EmitFrameReturn(0);
                Mark(lose);
                owner.EmitConstant(no, 0);
                owner.EmitFrameReturn(0);
                Mark(skip);
                owner.EmitLiteralReturn(other);
                var source = CaseSourceLocation(decision);
                failures.Add(() => EmitBooleanCaseFailure(bad, source == at ? null : source));
            };

            bool Leaf(Expr leaf, out Term term) =>
                AttributeLiteral.TryNormalizeConstant(list with
                {
                    Items = [.. list.Items.SkipLast(1), leaf]
                }, out term);
        }

        private bool TryEmitFoldedTailTest(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)) || !CanUseEntryTypeFacts() || function.Clauses is not [{ Guard: null, Body: var body } row]
                || !IndependentVariables(row.Patterns) || row.Patterns.Any(IsWildcard))
            {
                return false;
            }

            var failures = new List<Action>();
            if (row.Patterns is [Erlang.Pattern.Variable item] && PlanFoldedTailTest(body, item.Name, 0) is { } direct)
            {
                direct(failures);
            }
            else if (row.Patterns is [Erlang.Pattern.Variable selector, Erlang.Pattern.Variable arg]
                && body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable saved,
                        Value: Expr.Case
                        {
                            Value: Expr.Variable subject, Clauses: [
                            .., { Guard: null, Patterns: [var missing], Body: var alternative }] choices
                        }
                    },
                    Expr.Case
                    {
                        Value: Expr.Variable check, Clauses: [
                        { Guard: null, Patterns: [var empty], Body: var success },
                        { Guard: null, Patterns: [var other], Body: var fallback }]
                    }]
                }
                && DistinctBindings(selector, arg, saved) && selector.Name == subject.Name && check.Name == saved.Name
                && IsWildcard(missing) && IsWildcard(other) && IsEmptyListPattern(empty)
                && choices.Count > 2 && choices.SkipLast(1).All(c => c is { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom }] }
                    && IsNilExpression(c.Body))
                && TryFoldSourceConstant(alternative, out var replacement) && replacement is not Nil
                && AttributeLiteral.TryNormalizeConstant(fallback, out var defaultValue,
                    new Dictionary<string, Term>(StringComparer.Ordinal) { [saved.Name] = replacement })
                && PlanFoldedTailTest(success, arg.Name, 1) is { } selected)
            {
                int hit = Label();
                int miss = Label();
                var keys = choices.SkipLast(1).Select(c => (Atom)((Erlang.Pattern.Literal)c.Patterns[0]).Value).Distinct()
                    .OrderBy(atom => atom, Comparer<Atom>.Create(CompareAtoms));
                owner.EmitMembershipSelect(0, miss, keys.Select(key => ((Term)key, hit)));
                Mark(hit);
                selected(failures);
                Mark(miss);
                owner.EmitLiteralReturn(defaultValue);
            }
            else
            {
                return false;
            }

            foreach (var emit in failures)
            {
                emit();
            }

            return true;
        }

        private bool TryEmitListCallbackDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                .., { Guard: null, Patterns: [var left, var right], Body: var otherwise }]
                || function.Clauses.Count < 3 || !IsWildcard(left) || !IsWildcard(right)
                || !TryFoldSourceConstant(otherwise, out var fallback))
            {
                return false;
            }

            int ordinal = 0;
            var actions = new SortedDictionary<Atom, Action<int, List<Action>>>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key },
                    Erlang.Pattern.List { Tail: null, Items: { Count: > 0 } fields }]
                    }
                    || fields.Count + 1 >= FirstReservedXRegister || !IndependentVariables(fields)
                    || fields.Any(IsWildcard) || actions.ContainsKey(key))
                {
                    return false;
                }

                var registers = fields.Cast<Erlang.Pattern.Variable>().Select((p, i) => (p.Name, Target: i == 0 ? 0 : i + 1))
                    .ToDictionary(p => p.Name, p => p.Target, StringComparer.Ordinal);
                Action<List<Action>> body;
                if (row.Body is Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Guard: null }] } closure] } call
                    && HasOrdinaryClosedTryTarget(call) && HasClosureInputs(closure, fields.Cast<Erlang.Pattern.Variable>().ToArray(), fields.Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    int sequence = ordinal++;
                    body = _ =>
                    {
                        EmitGeneralClosure(closure with
                        {
                            CoreOrdinal = closure.CoreOrdinal ?? sequence
                        }, captureRegisters: registers);
                        EmitPreparedTail(call, location);
                    };
                }
                else if (fields.Count == 1 && PlanFoldedTailTest(row.Body, registers.Keys.Single(), 0) is { } direct)
                {
                    body = direct;
                }
                else
                {
                    return false;
                }

                actions.Add(
                    key,
                    (miss, failures) =>
                {
                    for (int index = 0; index < fields.Count; index++)
                    {
                        EmitProjectList(
                            1,
                            index == 0 ? 0 : index + 1,
                            1,
                            miss
                        );
                    }
                    EmitProjectionTest(IsNil, 1, miss);
                    body(failures);
                }
                );
            }

            if (ordinal == 0)
            {
                return false;
            }

            int absent = Label();
            var schedule = actions.Reverse().Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            owner.EmitMembershipSelect(0, absent, schedule.Reverse().Select(pair => ((Term)pair.Key, pair.Entry)));
            variables = new(StringComparer.Ordinal);
            var failures = new List<Action>();
            foreach (var (_, action, label) in schedule)
            {
                Mark(label);
                action(absent, failures);
            }

            Mark(absent);
            owner.EmitLiteralReturn(fallback);
            foreach (var emit in failures)
            {
                emit();
            }

            return true;
        }
    }
}
