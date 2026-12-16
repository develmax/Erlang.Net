using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsProjectedListOrAtom(Expr.Call call)
        {
            if (ReturnsPairWithListOrAtom(call, 0))
            {
                return true;
            }

            // Each binding of the second field inherits the selector's
            // domain. The variable is immutable throughout nested cases.
            if (!HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, call.Arguments.Count)].Clauses is not [
                    { Body: Expr.Case { Value: Expr.Call source } choice }]
                || !ReturnsPairWithListOrAtom(source, 1))
            {
                return false;
            }

            return choice.Clauses.All(row => Check(
                row.Body,
                row.Patterns is [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable field] }]
                    && !IsWildcard(field) ? field.Name : null
            ));

            bool Check(Expr value, string? field) => value switch
            {
                Expr.Case inner => inner.Clauses.All(row => Check(row.Body, field)),
                Expr.Tuple { Items: [var first, _] } => IsAtomOrList(first)
                    || first is Expr.Variable variable && variable.Name == field,
                _ => false
            };
        }

        private sealed record PairResult(Term? Literal, Stack<ConstructorStep> Steps, int Words);

        private static PairResult? ReadPairResult(
            Expr body,
            string key,
            string selector,
            string? capture
        )
        {
            var bindings = new Dictionary<string, (Term? Constant, ConstructorStep? Step)>(StringComparer.Ordinal);
            if (capture is not null)
            {
                bindings.Add(capture, (null, null));
            }

            if (body is Expr.Sequence sequence)
            {
                foreach (Expr item in sequence.Items.SkipLast(1))
                {
                    if (item is not Expr.Match { Pattern: Pattern.Variable binding } match
                        || IsWildcard(binding) || binding.Name == key || binding.Name == selector
                        || !TryReadConstructor(match.Value, bindings, out var value) || !bindings.TryAdd(binding.Name, value))
                    {
                        return null;
                    }
                }

                body = sequence.Items[^1];
            }

            if (body is not Expr.Tuple { Items: [Expr.Variable first, var second] }
                || first.Name != key || !TryReadConstructor(second, bindings, out var result))
            {
                return null;
            }

            var steps = new Stack<ConstructorStep>();
            int words = 3;
            for (ConstructorStep? step = result.Step; step is not null; step = step.Input)
            {
                steps.Push(step);
                words = checked(words + step.HeapWords);
            }

            return new PairResult(result.Constant, steps, words);
        }

        private bool TryEmitPairConstructorSwitch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom scalar }], Body: var scalarResult },
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }], Guard: var guard,
                    Body: Expr.Case { Value: Expr.Variable tested, Clauses: var rows }
                }]
                || !DistinctBindings(key, value) || tested.Name != value.Name
                || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, key)
                || !AttributeLiteral.TryNormalizeConstant(scalarResult, out Term constant)
                || rows is not [_, ..,
                {
                    Guard: null, Patterns: [var any], Body: Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Throw,
                        Arguments: [var reason]
                    } reject
                }]
                || !IsWildcard(any) || !owner.ResolvesErlangBif(reject)
                || !TryReadConstructor(reason, new Dictionary<string, (Term?, ConstructorStep?)> { [value.Name] = (null, null) },
                    out var rejected) || rejected.Step is not { Input: null } error)
            {
                return false;
            }

            // A guard separates literal runs. Only reorder keys within a run.
            var actions = new List<Action>();
            var cases = new SortedDictionary<Atom, PairResult>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (Clause row in rows.SkipLast(1))
            {
                if (row is { Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }] }
                    && ReadPairResult(
                        row.Body,
                        key.Name,
                        value.Name,
                        null
                    ) is { } literal && cases.TryAdd(tag, literal))
                {
                    continue;
                }

                if (row.Patterns is not [Pattern.Variable capture] || !DistinctBindings(key, value, capture)
                    || !IsUnaryEntryTest(row.Guard, AutoImportNames.IsInteger, capture)
                    || ReadPairResult(
                        row.Body,
                        key.Name,
                        value.Name,
                        capture.Name
                    ) is not { } guarded)
                {
                    return false;
                }

                Flush();
                actions.Add(() =>
                {
                    int next = Label();
                    EmitProjectionTest(IsInteger, 0, next);
                    EmitResult(guarded);
                    Mark(next);
                });
            }

            Flush();
            int atom = Label();
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            EmitProjectionTest(IsAtom, 1, failure);
            owner.EmitTuplePart(0, 1, 0);
            foreach (Action action in actions)
            {
                action();
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, error.HeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitConstructorSteps([error], 0);
            EmitPreparedTail(reject with { Module = ErlangModuleNames.Module }, location);

            Mark(atom);
            owner.EmitAtomTest(0, scalar.Name, failure);
            owner.EmitConstant(constant, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Flush()
            {
                if (cases.Count == 0)
                {
                    return;
                }

                var run = cases.ToArray();
                cases.Clear();
                actions.Add(() =>
                {
                    if (run is [var single])
                    {
                        int miss = Label();
                        owner.EmitAtomTest(0, single.Key.Name, miss);
                        EmitResult(single.Value);
                        Mark(miss);

                        return;
                    }

                    var labels = run.Reverse().ToDictionary(pair => pair.Key, _ => Label());
                    int next = Label();
                    owner.EmitMembershipSelect(0, next, run.Select(pair => ((Term)pair.Key, labels[pair.Key])));
                    foreach (var (tag, result) in run.Reverse())
                    {
                        Mark(labels[tag]);
                        EmitResult(result);
                    }

                    Mark(next);
                });
            }

            void EmitResult(PairResult result)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, result.Words);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitConstructorSteps(result.Steps, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                if (result.Literal is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(result.Literal);
                }

                owner.instructions.WriteByte(Return);
            }
        }

        private sealed record PairPreamble(Expr.Call Call, Atom Tag, Atom Mode);

        // Both late case failures need the unmodified selector, whereas
        // a successful triple only needs fields one and two after the next
        // call. Save one tuple and sink its projections past the call.
        private bool TryEmitNestedProductSwitch(FunctionDefinition function, int failure)
        {
            if (TryEmitPairConstructorSwitch(function, failure))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var prefix, Erlang.Pattern.Variable mode], Body: Expr.Case choice }, ..]
                || ReadRetainedPrefix(prefix) is not { } plan || !DistinctBindings(plan.Tail, mode))
            {
                return false;
            }

            var bound = new List<Erlang.Pattern.Variable> { plan.Tail, mode };
            var cursor = plan.Tail;
            PairPreamble? before = null;
            Erlang.Pattern.Variable? saved = null;
            Term? reject = null;
            if (function.Clauses.Count == 1)
            {
                if (choice is not
                    {
                        Value: Expr.Call start, Clauses: [var identity,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable next,
                        Erlang.Pattern.Variable extra]
                            }], Body: Expr.Case nested
                        }]
                    }
                    || !DistinctBindings(
                        plan.Tail,
                        mode,
                        next,
                        extra
                    ) || !HasOrdinaryClosedTryTarget(start)
                    || !MatchesVariables(start.Arguments, plan.Tail) || !HasFixedTupleCallResult(start, 2)
                    || ReadPairIdentity(identity, plan.Tail, mode) is not { } tag)
                {
                    return false;
                }

                Atom? literal = null;
                if (!HasOnlyLocalCalls(
                    function,
                    2,
                    (_, call) =>
                    {
                        if (call.Arguments[1] is not Expr.Literal { Value: Atom key })
                        {
                            return false;
                        }

                        literal ??= key;

                        return literal.Equals(key);
                    }
                ) || literal == null)
                {
                    return false;
                }

                before = new PairPreamble(start, tag, literal);
                cursor = next;
                saved = extra;
                bound.Add(next);
                bound.Add(extra);
                choice = nested;
            }
            else if (function.Clauses is not [_, { Guard: null } other] || !HasUnconditionalParameters(other)
                || !TryFoldSourceConstant(other.Body, out reject))
            {
                return false;
            }

            if (choice is not
                {
                    Value: Expr.Call select, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable first,
                    Erlang.Pattern.Variable x, Erlang.Pattern.Variable y]
                        }], Body: Expr.Case
                        { Value: Expr.Call finish, Clauses: [var passthrough, ..] } final
                    }, var keep]
                }
                || !DistinctBindings([.. bound, first, x, y]) || !MatchesVariables(select.Arguments, cursor, mode)
                || !MatchesVariables(finish.Arguments, first) || !HasOrdinaryClosedTryTarget(select)
                || !HasOrdinaryClosedTryTarget(finish) || !HasTupleResult([select], null)
                || ReadPairIdentity(keep, bound.ToArray()) is not { } error
                || ReadPairIdentity(passthrough, [.. bound, first, x, y]) is not { } tag2)
            {
                return false;
            }

            Term? defaultField = null;
            if (before == null)
            {
                if (final.Clauses is not [_,
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                        Body: Expr.Tuple product
                    }]
                    || !DistinctBindings([.. bound, first, x, y, a, b]) || !MatchesVariables(
                        product.Items,
                        mode,
                        x,
                        y,
                        a,
                        b
                    )
                    || !ReturnsProjectedListOrAtom(finish))
                {
                    return false;
                }
            }
            else if (saved == null || final.Clauses is not [_,
            {
                Guard: null,
                Patterns: [Erlang.Pattern.Tuple { Items: [var left, var right] }],
                Body: Expr.Tuple { Items: [_, _, _, _, var fallback] } implicitProduct
            },
            {
                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var nil, Erlang.Pattern.Variable suffix] }],
                Body: Expr.Tuple explicitProduct
            }]
                || !IsEmptyListPattern(left) || !IsEmptyListPattern(right) || !IsEmptyListPattern(nil)
                || !DistinctBindings([.. bound, first, x, y, suffix])
                || !MatchesVariables(
                    implicitProduct.Items.Take(4).ToArray(),
                    mode,
                    saved,
                    x,
                    y
                )
                || !MatchesVariables(
                    explicitProduct.Items,
                    mode,
                    saved,
                    x,
                    y,
                    suffix
                )
                || !TryFoldSourceConstant(fallback, out defaultField) || !ReturnsPairWithListOrAtom(finish, 1))
            {
                return false;
            }

            int miss = before == null ? Label() : failure;
            int success = Label();
            int pair = Label();
            int fail = Label();
            int result = before == null ? fail : Label();
            int alternate = Label();
            int badFinal = before == null ? fail : Label();
            var at = location;
            if (before == null)
            {
                foreach (var key in plan.Prefix)
                {
                    EmitProjectList(
                        0,
                        2,
                        0,
                        miss
                    );
                    EmitExactInput(2, key, miss);
                }

                EmitFrameAllocation(2, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
            }
            else
            {
                EmitRetainedPrefix(
                    plan.Prefix,
                    0,
                    2,
                    miss
                );
                EmitFrameAllocation(4, 2);
                EmitFrameInitialization(0, 2);
                owner.MoveToX0(XRegisterTag, 3);
                at = EmitBranchCall(before.Call, at);
                owner.EmitTuplePart(0, 0, 1);
                ProjectResultSlot(1, 1);
                owner.Op(ExactNotEqualTest, LabelTag, result);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(before.Tag);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(before.Mode, 1);
            }

            at = EmitBranchCall(select, at);
            SaveOutgoingX(0, 0);
            owner.EmitKnownTupleArities(fail, [(2, pair), (3, success)]);
            Mark(success);
            owner.EmitTuplePart(0, 0, 0);
            EmitBranchCall(finish, at);
            owner.EmitTuplePart(0, 0, 1);
            if (before == null)
            {
                owner.Op(ExactEqualTest, LabelTag, alternate);
                owner.EmitTypedRegister(1, AtomTypeBits | ProperListTypeBits);
                owner.LiteralOperand(tag2);
                owner.EmitFrameReturn(2);
                Mark(alternate);
                EmitOwnedRecordHeap(6, 2);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTuplePart(
                    0,
                    1,
                    2,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    2,
                    3,
                    YRegisterTag
                );
                owner.EmitTagMatchTuple(
                    0,
                    (YRegisterTag, 1),
                    (XRegisterTag, 2),
                    (XRegisterTag, 3),
                    (XRegisterTag, 1),
                    (XRegisterTag, 0)
                );
                owner.EmitFrameReturn(2);
            }
            else
            {
                int present = Label();
                owner.Op(IsAtom, LabelTag, alternate);
                owner.Operand(XRegisterTag, 1);
                owner.Op(ExactEqualTest, LabelTag, badFinal);
                owner.EmitTypedRegister(1, AtomTypeBits);
                owner.LiteralOperand(tag2);
                Mark(result);
                owner.EmitFrameReturn(2);
                Mark(alternate);
                owner.EmitNilTest(XRegisterTag, 1, badFinal);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    2,
                    2,
                    YRegisterTag
                );
                owner.Op(IsNil, LabelTag, present);
                owner.EmitTypedRegister(0, AtomTypeBits | ProperListTypeBits);
                EmitProduct(before.Mode, defaultField);
                Mark(present);
                EmitProduct(before.Mode, null);
            }

            Mark(pair);
            owner.EmitTuplePart(0, 0, 0);
            EmitExactInput(0, error, fail);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            if (before == null)
            {
                Mark(miss);
                owner.EmitLiteralReturn(reject!);
            }
            else
            {
                EmitBinaryCaseFailure(final, badFinal, 0);
            }

            Mark(fail);
            if (choice.SourceLine != 0)
            {
                owner.EmitLine(new BeamSourceLocation(choice.PreprocessorFile ?? location.File, choice.SourceLine));
            }

            owner.Op(CaseEnd, YRegisterTag, 0);

            return true;

            void EmitProduct(Atom key, Term? last)
            {
                EmitOwnedRecordHeap(6, 3);
                owner.EmitTupleHeader(XRegisterTag, 5);
                owner.LiteralOperand(key);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                if (last != null)
                {
                    owner.LiteralOperand(last);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.EmitFrameReturn(2);
            }
        }
    }
}
