using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedKeyColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity is not (2 or 3))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable prefix, var column], Body: Expr.Case
                    {
                        Value: Expr.Variable discriminator, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }], Body: Expr.Case choice }]
                    } outer
                }]
                && prefix.Name == discriminator.Name && !IsWildcard(prefix))
            {
                if (column is Erlang.Pattern.Variable text && DistinctBindings(prefix, text)
                    && choice.Value is Expr.Variable key && key.Name == text.Name
                    && ReadPrefixAlternatives(
                        choice,
                        null,
                        0,
                        2
                    ) is { } words)
                {
                    int invalid = Label();
                    int wrong = Label();
                    owner.EmitAtomTest(
                        0,
                        accepted.Name,
                        wrong,
                        ReadForwardedKeyShape(function, 0)
                    );
                    words(invalid);
                    EmitBinaryCaseFailure(choice, invalid, 1);
                    EmitBinaryCaseFailure(outer, wrong, 0);

                    return true;
                }

                if (column is Erlang.Pattern.List list && list is { Items: [Erlang.Pattern.Variable hi, Erlang.Pattern.Variable lo], Tail: null }
                    && DistinctBindings(prefix, hi, lo)
                    && ReadNestedKeyColumns(
                        choice,
                        hi,
                        lo,
                        null
                    ) is { } columns)
                {
                    EmitProjectList(
                        1,
                        2,
                        3,
                        failure
                    );
                    EmitProjectList(
                        3,
                        4,
                        3,
                        failure
                    );
                    EmitProjectionTest(IsNil, 3, failure);
                    int wrong = Label();
                    owner.EmitAtomTest(
                        0,
                        accepted.Name,
                        wrong,
                        ReadForwardedKeyShape(function, 0)
                    );
                    EmitNestedKeyColumns(
                        columns,
                        choice,
                        2,
                        4
                    );
                    EmitBinaryCaseFailure(outer, wrong, 0);

                    return true;
                }
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [_, _, var cutoff] fields, Body: var early },
                { Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable name, Erlang.Pattern.Variable payload] } rest]
                && IndependentVariables(fields.Take(2)) && ReadClosedPattern(cutoff) is Cons special
                && TryFoldSourceConstant(early, out var answer) && DistinctBindings(context, name, payload)
                && SkipDiscardedRegisterCaseLiterals(rest.Body) is Expr.Case { Value: Expr.Variable selected } dispatch
                && name.Name == selected.Name && ReadPrefixAlternatives(
                    dispatch,
                    [context, payload],
                    3,
                    4
                ) is { } alternatives)
            {
                int regular = Label();
                int invalid = Label();
                EmitColumnComparison(2, special, regular);
                owner.EmitLiteralReturn(answer);
                Mark(regular);
                alternatives(invalid);
                EmitBinaryCaseFailure(dispatch, invalid, 1);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: null },
                        Erlang.Pattern.Variable data]
                } row]
                || !DistinctBindings(
                    input,
                    first,
                    second,
                    data
                )
                || SkipDiscardedRegisterCaseLiterals(row.Body) is not Expr.Case matrix
                || ReadNestedKeyColumns(
                    matrix,
                    first,
                    second,
                    [input, data]
                ) is not { } plan)
            {
                return false;
            }

            // Never infer the first cons from a pattern that can fail.
            // Each incoming construction proves a nonempty proper list,
            // but its exact length is deliberately not part of that fact.
            bool known = owner.SourceModule?.DeclaredNifs is not { Count: > 0 }
                && HasOnlyLocalCalls(function, function.Arity, (_, site) =>
                    site.Arguments[1] is Expr.List { Items.Count: > 0, Tail: null });
            if (!known)
            {
                owner.EmitNonemptyList(1, failure);
            }

            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitProjectList(
                4,
                5,
                4,
                failure
            );
            owner.Op(IsNil, LabelTag, failure);
            if (known)
            {
                owner.EmitTypedRegister(4, ProperListTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 4);
            }

            EmitNestedKeyColumns(
                plan,
                matrix,
                3,
                5
            );

            return true;
        }

        private int ReadForwardedKeyShape(
            FunctionDefinition function,
            int position,
            bool requireTaggedPair = false,
            bool allowKeyGuards = false
        )
        {
            if (owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return 0;
            }

            var active = new HashSet<(string, int, int)>();

            return Shape(function, position);

            int Shape(FunctionDefinition target, int index)
            {
                var signature = (target.Name, target.Arity, index);
                if (!active.Add(signature))
                {
                    return 0;
                }

                int combined = 0;
                bool all = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    var value = call.Arguments[index];
                    if (value is Expr.Tuple or Expr.Literal { Value: TupleTerm })
                    {
                        // The union bit alone cannot justify two unchecked
                        // projections. A tag must also be an atom on every edge.
                        if (requireTaggedPair && !(value is Expr.Tuple { Items: [var tag, _] }
                            && (tag is Expr.Literal { Value: Atom } || tag is Expr.Variable name
                                && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                                    && IsUnaryBif(row.Guard, AutoImportNames.IsAtom, new Erlang.Pattern.Variable(name.Name))))))
                        {
                            return false;
                        }

                        combined |= TupleTypeBits;

                        return true;
                    }

                    if (value is Expr.Literal { Value: Atom })
                    {
                        combined |= AtomTypeBits;

                        return true;
                    }

                    if (value is not Expr.Variable arg || arg.Name == VariableScopeNames.Wildcard
                        || caller.Clauses.FirstOrDefault(c => HasUnshadowedInvocation(c, call)) is not { } source)
                    {
                        return false;
                    }

                    if (IsUnaryBif(source.Guard, AutoImportNames.IsAtom, new Erlang.Pattern.Variable(arg.Name)))
                    {
                        combined |= AtomTypeBits;

                        return true;
                    }

                    int next = Array.FindIndex(source.Patterns.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == arg.Name);
                    if (next < 0 || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                    {
                        return false;
                    }

                    if (allowKeyGuards && !requireTaggedPair)
                    {
                        // A tail edge forwarding the same entry value adds
                        // no type. A non-recursive seed must still establish it.
                        if (caller.Name == target.Name && caller.Arity == target.Arity && next == index)
                        {
                            return true;
                        }
                        if (source.Body is Expr.If choice && choice.Clauses.FirstOrDefault(
                            arm => ReferenceEquals(arm.Body, call)) is { Guard: { } guard })
                        {
                            if (IsUnaryBif(guard, AutoImportNames.IsAtom, new Erlang.Pattern.Variable(arg.Name)))
                            {
                                combined |= AtomTypeBits;

                                return true;
                            }
                            if (IsTupleKeySize(guard, arg.Name))
                            {
                                combined |= TupleTypeBits;

                                return true;
                            }
                        }
                    }

                    int shape = Shape(caller, next);
                    combined |= shape;

                    return shape != 0;
                }
                );
                active.Remove(signature);

                return all ? combined : 0;
            }
        }

        private Action? ReadKeyOutcome(Expr body, Erlang.Pattern.Variable[]? forwarded)
        {
            if (TryFoldSourceConstant(body, out var value))
            {
                return () => owner.EmitLiteralReturn(value);
            }

            if (forwarded is null || body is not Expr.Call target
                || !HasOrdinaryClosedTryTarget(target) || !MatchesVariables(target.Arguments, forwarded))
            {
                return null;
            }

            return () =>
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                EmitPreparedTail(target, location);
            };
        }

        private sealed record NumericKeyArm(Integer Key, Term? Test, Action Emit);

        private sealed record NumericKeyColumn(Integer Key, Expr.Case Choice, NumericKeyArm[] Arms);

        private NumericKeyColumn[]? ReadNestedKeyColumns(
            Expr.Case matrix,
            Erlang.Pattern.Variable first,
            Erlang.Pattern.Variable second,
            Erlang.Pattern.Variable[]? forwarded
        )
        {
            if (matrix.Value is not Expr.Variable selector || selector.Name != first.Name || matrix.Clauses.Count < 2)
            {
                return null;
            }

            var columns = new List<NumericKeyColumn>();
            foreach (var row in matrix.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }],
                        Body: Expr.Case { Value: Expr.Variable next, Clauses.Count: > 0 } choice
                    } || next.Name != second.Name || columns.Any(column => key.Equals(column.Key)))
                {
                    return null;
                }

                var arms = new List<NumericKeyArm>();
                foreach (var branch in choice.Clauses)
                {
                    if (branch.Patterns is not [Erlang.Pattern.Literal { Value: Integer option }]
                        || arms.Any(item => option.Equals(item.Key))
                        || ReadKeyOutcome(branch.Body, forwarded) is not { } emit)
                    {
                        return null;
                    }

                    Term? test = null;
                    if (branch.Guard is { } guard)
                    {
                        if (forwarded is null || guard is not Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable compared, Right: var right
                            } || compared.Name != forwarded[^1].Name || !TryFoldSourceConstant(right, out var constant))
                        {
                            return null;
                        }

                        test = constant;
                    }

                    arms.Add(new NumericKeyArm(option, test, emit));
                }

                columns.Add(new NumericKeyColumn(key, choice, arms.OrderByDescending(a => a.Key.Value).ToArray()));
            }

            return columns.OrderByDescending(c => c.Key.Value).ToArray();
        }

        private void EmitNestedKeyColumns(
            NumericKeyColumn[] columns,
            Expr.Case choice,
            int first,
            int second
        )
        {
            int invalid = Label();
            int[] targets = columns.Select(_ => Label()).ToArray();
            int[] failures = columns.Select(_ => Label()).ToArray();
            EmitIntegerColumn(first, invalid, columns.Select((column, i) => (column.Key, targets[i])));
            for (int index = 0; index < columns.Length; index++)
            {
                Mark(targets[index]);
                int failure = failures[index];
                var arms = columns[index].Arms;
                int[] labels = [];
                if (arms.Length == 1)
                {
                    EmitColumnComparison(second, arms[0].Key, failure);
                }
                else
                {
                    labels = arms.Select(_ => Label()).ToArray();
                    EmitIntegerColumn(second, failure, arms.Select((arm, i) => (arm.Key, labels[i])));
                }

                for (int i = 0; i < arms.Length; i++)
                {
                    if (labels.Length > 0)
                    {
                        Mark(labels[i]);
                    }

                    if (arms[i].Test is { } test)
                    {
                        EmitColumnComparison(2, test, failure);
                    }

                    arms[i].Emit();
                }
            }

            for (int i = 0; i < columns.Length; i++)
            {
                EmitBinaryCaseFailure(columns[i].Choice, failures[i], second);
            }

            EmitBinaryCaseFailure(choice, invalid, first);
        }

        private Action<int>? ReadPrefixAlternatives(
            Expr.Case choice,
            Erlang.Pattern.Variable[]? forwarded,
            int head,
            int tail
        )
        {
            var alternatives = new Dictionary<Term, PrefixDispatch>();
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var pattern] }
                    || ReadClosedPattern(pattern) is not Cons key || !ReadProperStringTail(key)
                    || ReadKeyOutcome(row.Body, forwarded) is not { } emit
                    || !alternatives.TryAdd(key, new PrefixDispatch(0, _ => emit())))
                {
                    return null;
                }
            }

            int invalid = 0;
            if (alternatives.Count < 2
                || PlanPrefixDispatch(
                    alternatives,
                    head,
                    () => invalid,
                    root: false,
                    tail: tail
                ) is not { } plan)
            {
                return null;
            }

            // Preserve the selector for case_clause. The success arms
            // may also retain arguments on either side of the selector.
            return failure =>
            {
                invalid = failure;
                plan.Emit(1);
            };
        }
    }
}
