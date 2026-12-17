using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ExclusionColumn(int Position, Integer Key);
        private sealed record ExclusionRow(ExclusionColumn Head, ExclusionColumn[] Tail);

        private static ExclusionRow[]? ReadExclusionRows(
            Erlang.Pattern.Tuple tuple,
            Expr guard,
            Erlang.Pattern.Variable tail,
            Erlang.Pattern.Variable state
        )
        {
            var fields = new Dictionary<string, int>();
            var used = new HashSet<string>();
            if (!BindOnce(used, tail, state))
            {
                return null;
            }
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (IsEffectWildcard(tuple.Items[i]))
                {
                    continue;
                }
                if (tuple.Items[i] is not Erlang.Pattern.Variable field || !BindOnce(used, field))
                {
                    return null;
                }
                fields.Add(field.Name, i);
            }

            var rows = new List<ExclusionRow>();
            var labels = new HashSet<Integer>();
            if (!Collect(guard) || rows.Count < 2)
            {
                return null;
            }

            return rows.OrderBy(row => row.Head.Key.Value).ToArray();

            bool Collect(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } disjunction)
                {
                    return Collect(disjunction.Left) && Collect(disjunction.Right);
                }

                var tests = new List<ExclusionColumn>();
                foreach (var condition in FoldConjuncts(expression))
                {
                    if (condition is not Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual,
                            Left: Expr.Variable input, Right: Expr.Literal { Value: Integer value }
                        } || !fields.TryGetValue(input.Name, out int position))
                    {
                        return false;
                    }
                    tests.Add(new(position, value));
                }
                if (tests.Count == 0 || !labels.Add(tests[0].Key)
                    || rows.Count > 0 && rows[0].Head.Position != tests[0].Position)
                {
                    return false;
                }
                rows.Add(new(tests[0], tests.Skip(1).ToArray()));

                return true;
            }
        }

        private void EmitExclusionRows(ExclusionRow[] probes, int register, int next)
        {
            int accept = Label();
            var arms = probes.Select(row => (Row: row, Target: row.Tail.Length == 0 ? accept : Label())).ToArray();
            owner.EmitTuplePart(register, probes[0].Head.Position, register + 1);
            owner.EmitMembershipSelect(register + 1, next, arms.Select(pair => ((Term)pair.Row.Head.Key, pair.Target)));
            var secondary = arms.Where(arm => arm.Target != accept).Reverse().ToArray();
            foreach (var (row, target) in secondary)
            {
                Mark(target);
                foreach (var comparison in row.Tail)
                {
                    owner.EmitTuplePart(register, comparison.Position, register + 1);
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(XRegisterTag, register + 1);
                    owner.LiteralOperand(comparison.Key);
                }
                if (target != secondary[^1].Target)
                {
                    JumpTo(accept);
                }
            }
            Mark(accept);
        }

        private (Atom Selector, Action<int> Emit)? PlanNestedMapCursor(FunctionDefinition function, Clause skip, Clause take)
        {
            if (skip is not
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom selector }, Erlang.Pattern.List
                    {
                        Items: [MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom outer }, Value: MapPattern nested }] }],
                        Tail: Erlang.Pattern.Variable firstTail
                    }, Erlang.Pattern.Variable firstState],
                    Guard: { } guard
                }
                || ReadKeyedPattern(skip with { Patterns = [nested] }) is not { Target: Erlang.Pattern.Tuple tuple } split
                || ReadExclusionRows(
                    tuple,
                    guard,
                    firstTail,
                    firstState
                ) is not { } probes
                || take is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom second }, Erlang.Pattern.List
                    {
                        Items: [MapPattern
                        {
                            Fields: [
                            { Key: Expr.Literal { Value: Atom repeated }, Value: MapPattern inner },
                            { Key: Expr.Literal { Value: Atom auxiliary }, Value: Erlang.Pattern.Variable flags }]
                        }],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable state],
                    Body: Expr.Case decision
                }
                || ReadKeyedPattern(take with { Patterns = [inner] }) is not { Target: Erlang.Pattern.Variable value } full
                || !selector.Equals(second) || !outer.Equals(repeated) || auxiliary.Equals(outer)
                || !split.Key.Equals(full.Key) || !split.Value.Equals(full.Value) || !split.Payload.Equals(full.Payload)
                || !DistinctBindings(
                    value,
                    flags,
                    tail,
                    state
                )
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.List
                {
                    Items: [Expr.Tuple { Items: [var marker, Expr.Variable item] }], Tail: Expr.Variable output
                } || item.Name != value.Name || output.Name != state.Name || !TryFoldSourceConstant(marker, out var key)
                || !Recurs(
                    skip.Body,
                    selector,
                    firstTail,
                    firstState
                ) || !Recurs(
                    no,
                    selector,
                    tail,
                    state
                ))
            {
                return null;
            }

            var checks = new List<(ConstantMembership Test, bool Negate)>();
            foreach (var term in FoldConjuncts(decision.Value))
            {
                var negation = term as Expr.Unary;
                if (negation is { Operator: not ErlangOperators.Not }
                    || ReadConstantMembership(negation?.Operand ?? term, flags.Name) is not { } member)
                {
                    return null;
                }
                checks.Add((member, negation is not null));
            }

            return (selector, failure =>
            {
                int next = Label();
                int resume = Label();
                int entry = entries[(function.Name, function.Arity)];
                EmitProjectList(
                    1,
                    3,
                    4,
                    failure
                );
                EmitMapTest(3, failure);
                EmitKnownMapFields(
                    XRegisterTag,
                    3,
                    failure,
                    (outer, XRegisterTag, 5)
                );
                EmitMapTest(5, failure);
                EmitKnownMapFields(
                    XRegisterTag,
                    5,
                    failure,
                    (split.Key, XRegisterTag, 5),
                    (split.Payload, XRegisterTag, 6)
                );
                EmitTupleArityGuard(6, tuple.Items.Count, next);
                owner.EmitAtomTest(5, split.Value.Name, failure);
                EmitExclusionRows(probes, 6, next);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(selector, 0);
                EmitTailLocal(entry, 3, null);

                Mark(next);
                owner.EmitAtomTest(5, full.Value.Name, failure);
                EmitKnownMapFields(
                    XRegisterTag,
                    3,
                    failure,
                    (auxiliary, XRegisterTag, 3)
                );
                int offset = checks.Count > 1 ? 1 : 0;
                int frame = offset + 3;
                EmitFrameAllocation(7, frame);
                if (offset != 0)
                {
                    SaveOutgoingX(3, 0);
                }
                SaveOutgoingX(6, offset);
                SaveOutgoingX(4, offset + 1);
                SaveOutgoingX(2, offset + 2);
                var at = location;
                for (int i = 0; i < checks.Count; i++)
                {
                    var check = checks[i];
                    at = EmitConstantMembership(
                        check.Test,
                        at,
                        i == 0 ? XRegisterTag : YRegisterTag,
                        i == 0 ? 3 : 0,
                        retire: i != 0 && i == checks.Count - 1
                    );
                    owner.Op(check.Negate ? ExactNotEqualTest : ExactEqualTest, LabelTag, resume);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                }

                EmitOwnedRecordHeap(5, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(key);
                owner.Operand(YRegisterTag, offset);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, offset + 2);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
                Mark(resume);
                ReloadOutgoingY(offset + 1, 1);
                ReloadOutgoingY(offset + 2, 2);
                owner.EmitConstant(selector, 0);
                EmitTailLocal(entry, 3, frame);
            }
            );

            bool Recurs(
                Expr body,
                Atom expected,
                Erlang.Pattern.Variable rest,
                Erlang.Pattern.Variable kept
            ) =>
                body is Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Literal { Value: Atom literal }, Expr.Variable suffix, Expr.Variable pass]
                } call && call.Function == function.Name && expected.Equals(literal)
                && suffix.Name == rest.Name && pass.Name == kept.Name;
        }

        private bool TryEmitNestedMapCursor(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 3 || function.Clauses.Count < 3 || function.Clauses.Count % 2 != 1
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable domain, var pattern, Erlang.Pattern.Variable seed],
                    Body: Expr.Variable returned
                } || seed.Name != returned.Name || IsWildcard(seed) || !IndependentVariables([domain], seed))
            {
                return false;
            }

            var (shape, alias) = UnwrapTerminalPattern(pattern);
            if (!IsEmptyListPattern(shape) || alias is not null && alias != VariableScopeNames.Wildcard
                && (alias == domain.Name || alias == seed.Name))
            {
                return false;
            }

            var arms = new Dictionary<Atom, Action<int>>();
            for (int index = 1; index < function.Clauses.Count; index += 2)
            {
                if (PlanNestedMapCursor(function, function.Clauses[index], function.Clauses[index + 1]) is not { } arm
                    || !arms.TryAdd(arm.Selector, arm.Emit))
                {
                    return false;
                }
            }

            bool complete = ReadForwardedAtomDomain(function, 0) is { Count: > 0 } known && known.IsSubsetOf(arms.Keys);
            int first = Label();
            owner.EmitNilTest(XRegisterTag, 1, first);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(first);
            int remaining = arms.Count;
            foreach (var pair in arms.OrderByDescending(arm => arm.Key, AtomDispatchOrder))
            {
                bool last = --remaining == 0;
                int next = last ? failure : Label();
                if (!last || !complete)
                {
                    owner.EmitAtomTest(0, pair.Key.Name, next);
                }
                pair.Value(failure);
                if (!last)
                {
                    Mark(next);
                }
            }

            return true;
        }
    }
}
