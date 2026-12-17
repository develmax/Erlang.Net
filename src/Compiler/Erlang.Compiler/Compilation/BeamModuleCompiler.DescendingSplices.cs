using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful unsigned extraction bounds the value on the whole
        // dominated path, including subsequent case arms. A nested function
        // or generator may rebind the same name and must not contribute.
        private (long Lower, long Upper)? ReadUnsignedArgumentBounds(FunctionDefinition function)
        {
            long upper = 0;
            bool proven = HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (call.Arguments is not [Expr.Variable input] || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, call))
                    {
                        continue;
                    }

                    if (ReadSegment(clause))
                    {
                        return true;
                    }

                    foreach (var branch in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Case>())
                    {
                        if (branch.Clauses.Any(arm => HasUnshadowedInvocation(arm, call) && ReadSegment(arm)))
                        {
                            return true;
                        }
                    }

                    return false;
                }

                return false;

                bool ReadSegment(Clause arm)
                {
                    foreach (var segment in arm.Patterns.OfType<BitPattern>().SelectMany(bits => bits.Segments))
                    {
                        if (segment.Value is Erlang.Pattern.Variable variable && variable.Name == input.Name
                            && segment.Specification is { Type: BitSegmentTypes.Integer, Signed: false, IsStringLiteral: false } spec
                            && FixedSize(spec) is int size && size > 0 && spec.Unit > 0 && size * spec.Unit < sizeof(long) * BitSyntaxDefaults.BinaryUnit - 1)
                        {
                            upper = Math.Max(upper, (1L << (size * spec.Unit)) - 1);

                            return true;
                        }
                    }

                    return false;
                }
            }
            );

            return proven ? (0L, upper) : null;
        }

        // Factor disjoint literal keys before the range-checked identity.
        // On the default edge only the tests not implied by every caller
        // remain. Keep the explicit failure action distinct from case_clause.
        private bool TryEmitGuardedIdentityTable(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Case { Value: Expr.Variable key, Clauses.Count: >= 3 } decision
                    }]
                || IsWildcard(input) || input.Name != key.Name)
            {
                return false;
            }

            var rows = decision.Clauses;
            int index = rows.Count - 1;
            Expr.Call? reject = null;
            Term? reason = null;
            if (rows[index] is
                {
                    Guard: null, Patterns: [var ignored], Body: Expr.Call
                    {
                        Function: AutoImportNames.Throw, Arguments: [var thrown], DynamicRemote: false
                    } error
                }
                && IsEffectWildcard(ignored) && owner.ResolvesErlangBif(error)
                && AttributeLiteral.TryNormalizeConstant(thrown, out reason))
            {
                reject = error with { Module = ErlangModuleNames.Module };
                index--;
            }

            if (index < 2 || rows[index] is not
                {
                    Patterns: [Erlang.Pattern.Variable value],
                    Guard: { } guard, Body: Expr.Variable returned
                }
                || IsWildcard(value) || returned.Name != value.Name
                || PredicateConjuncts(guard).ToArray() is not [
                    Expr.Call type,
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable first, Right: var minimum },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable second, Right: var maximum }]
                || !IsTypeCheck(type, AutoImportNames.IsInteger, value.Name) || first.Name != value.Name || second.Name != value.Name
                || !ReadBound(minimum, out long low) || !ReadBound(maximum, out long high) || low > high)
            {
                return false;
            }

            var table = new SortedDictionary<Term, Term>(Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var row in rows.Take(index))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom or Integer } test],
                        Body: Expr.Literal result
                    } || !table.TryAdd(test.Value, result.Value))
                {
                    return false;
                }
            }

            bool numbers = table.Keys.First() is Integer;
            if (table.Keys.Any(term => (term is Integer) != numbers))
            {
                return false;
            }

            var bounds = numbers ? ReadUnsignedArgumentBounds(function) : null;
            int next = Label();
            int fail = Label();
            var labels = table.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            owner.EmitMembershipSelect(
                0,
                next,
                table.Select(pair => (pair.Key, labels[pair.Key])),
                bounds.HasValue ? IntegerTypeBits : 0,
                bounds
            );
            foreach (var pair in table.Reverse())
            {
                Mark(labels[pair.Key]);
                owner.EmitLiteralReturn(pair.Value);
            }

            Mark(next);
            if (!bounds.HasValue)
            {
                owner.Op(IsInteger, LabelTag, fail);
                owner.Operand(XRegisterTag, 0);
            }

            bool checkLower = bounds is null || bounds.Value.Lower < low;
            bool checkUpper = bounds is null || bounds.Value.Upper > high;
            if (checkLower)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, fail);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    bounds?.Lower,
                    bounds?.Upper
                );
                owner.LiteralOperand(Term.I(low));
            }

            if (checkUpper)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, fail);
                owner.LiteralOperand(Term.I(high));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    checkLower ? low : bounds?.Lower,
                    bounds?.Upper
                );
            }

            owner.instructions.WriteByte(Return);
            if (checkLower || checkUpper)
            {
                Mark(fail);
                if (reject is null)
                {
                    var at = location;
                    owner.EmitArithmeticLine(decision.SourceLine, ref at);
                    owner.Op(CaseEnd, XRegisterTag, 0);
                }
                else
                {
                    owner.EmitConstant(reason!, 0);
                    EmitPreparedTail(reject, location);
                }
            }

            return true;
        }

        // Multi-use masks survive a sequence of calls. Their intervals end
        // at the last div/rem, before the previous X0 result needs a home.
        // Allocate that result from the high end of the available Y slots.
        private bool TryEmitMaskedCallList(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count is < 1 or > 2
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable a, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.BitwiseAnd, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.ShiftRight,
                                    Left: Expr.Variable value, Right: Expr.Literal { Value: Integer amount }
                                } shift, Right: var first
                            } high
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable b, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable same, Right: var second
                            } low
                        },
                        Expr.List { Tail: null } list]
                    }
                }
                || !DistinctBindings(input, a, b) || value.Name != input.Name || same.Name != input.Name
                || !ReadBound(first, out long highMask) || highMask < 0 || !ReadBound(second, out long lowMask) || lowMask < 0
                || list.Items.Count < 3 || list.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var steps = new List<(Expr.Call Call, Expr.Binary Op, Integer Divisor, int Field)>();
            int[] last = [-1, -1];
            foreach (var item in list.Items)
            {
                if (item is not Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.IntegerDivide or ErlangOperators.Remainder,
                            Left: Expr.Variable source, Right: Expr.Literal { Value: Integer divisor }
                        } op]
                    } call
                    || !BindActionCall(ref call) || call.Module is not null || divisor.Value <= 0
                    || source.Name != a.Name && source.Name != b.Name)
                {
                    return false;
                }

                int field = source.Name == a.Name ? 0 : 1;
                last[field] = steps.Count;
                steps.Add((call, op, divisor, field));
            }

            if (last.Any(position => position < 0))
            {
                return false;
            }

            if (function.Clauses.Count == 2)
            {
                if (function.Clauses[0] is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }], Body: var terminal }
                    || !AttributeLiteral.TryNormalizeConstant(terminal, out var output))
                {
                    return false;
                }

                int retry = Label();
                owner.Op(ExactEqualTest, LabelTag, retry);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(key);
                owner.EmitLiteralReturn(output);
                Mark(retry);
            }

            var at = location;
            owner.EmitArithmeticLine(shift.SourceLine, ref at);
            EmitCheckedArithmetic(shift.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 1);

            int frame = steps.Count - 1;
            EmitFrameAllocation(2, frame);
            EmitFrameInitialization(0, frame);
            int[] inputs = [frame - 1, frame - 2];
            long[] masks = [highMask, lowMask];
            for (int i = 0; i < inputs.Length; i++)
            {
                var mask = i == 0 ? high : low;
                owner.EmitArithmeticLine(mask.SourceLine, ref at);
                EmitCheckedArithmetic(mask.Operator, inputs.Length - i);
                owner.EmitTypedRegister(inputs.Length - i - 1, IntegerTypeBits);
                owner.LiteralOperand(Term.I(masks[i]));
                owner.Operand(YRegisterTag, inputs[i]);
            }

            var free = new SortedSet<int>(Enumerable.Range(0, frame - inputs.Length));
            var results = new List<int>();
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                int source = inputs[step.Field];
                int target = i == 0 ? 0 : 1;
                owner.EmitArithmeticLine(step.Op.SourceLine, ref at);
                EmitCheckedArithmetic(step.Op.Operator, target);
                owner.EmitTypedRegister(
                    source,
                    IntegerTypeBits,
                    0,
                    masks[step.Field],
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(step.Divisor);
                owner.Operand(XRegisterTag, target);
                if (last[step.Field] == i)
                {
                    free.Add(source);
                }

                if (i != 0)
                {
                    int slot = free.Max;
                    free.Remove(slot);
                    results.Add(slot);
                    SaveOutgoingX(0, slot);
                    owner.MoveToX0(XRegisterTag, target);
                }

                at = EmitBranchCall(step.Call, at);
            }

            EmitOwnedRecordHeap(steps.Count * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            foreach (int slot in results.AsEnumerable().Reverse())
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, 0);
            }

            owner.EmitFrameReturn(frame);

            return true;
        }

        // Join the intervals on the successful div/rem edges. A mask bounds
        // its result even when the operand itself has no static type. A zero
        // divisor and any unknown incoming edge stop the proof.
        private long? ReadDividedArgumentLimit(FunctionDefinition function)
        {
            var key = (function.Name, function.Arity);
            var calls = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(key) || calls.Indirect.Contains(key)
                || !calls.Direct.TryGetValue(key, out var sites))
            {
                return null;
            }

            long? limit = null;
            foreach (var site in sites)
            {
                if (site.InNestedScope || owner.IsDeclaredNative((site.Caller.Name, site.Caller.Arity))
                    || site.Call.Arguments is not [Expr.Binary
                    {
                        Operator: ErlangOperators.IntegerDivide or ErlangOperators.Remainder,
                        Left: var source, Right: var divisor
                    } operation]
                    || !ReadBound(divisor, out long by) || by <= 0)
                {
                    return null;
                }

                var input = source is Expr.Variable variable ? FindPriorAtomBinding(site, variable.Name) : source;
                if (input is not Expr.Binary { Operator: ErlangOperators.BitwiseAnd } mask
                    || !ReadBound(mask.Right, out long max) && !ReadBound(mask.Left, out max) || max < 0)
                {
                    return null;
                }

                long upper = operation.Operator == ErlangOperators.IntegerDivide ? max / by : by - 1;
                limit = Math.Max(limit ?? 0, upper);
            }

            return limit;
        }

        // Reassociate additions only after proving the source integral.
        // On an open numeric domain rounding can make reassociation visible.
        private bool TryEmitBoundedOffsets(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable first], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Less, Left: Expr.Variable test, Right: var bound
                    }, Body: Expr.Binary left
                },
                { Patterns: [Erlang.Pattern.Variable second], Guard: null, Body: Expr.Binary right }]
                || IsWildcard(first) || IsWildcard(second) || first.Name != test.Name
                || !ReadBound(bound, out long threshold) || threshold <= 0
                || ReadOffset(left, first.Name) is not { } lowOffset || ReadOffset(right, second.Name) is not { } highOffset
                || ReadDividedArgumentLimit(function) is not long upper || threshold > upper)
            {
                return false;
            }

            int next = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, next);
            owner.LiteralOperand(Term.I(threshold - 1));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                upper
            );
            EmitOffset(
                left,
                0,
                threshold - 1,
                lowOffset
            );
            Mark(next);
            EmitOffset(
                right,
                threshold,
                upper,
                highOffset
            );

            return true;

            void EmitOffset(
                Expr.Binary expression,
                long min,
                long max,
                long delta
            )
            {
                var at = location;
                owner.EmitArithmeticLine(expression.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    min,
                    max
                );
                owner.LiteralOperand(Term.I(delta));
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            static long? ReadOffset(Expr expression, string name)
            {
                if (expression is Expr.Variable input && input.Name == name)
                {
                    return 0;
                }

                if (expression is not Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus } operation)
                {
                    return null;
                }

                var source = operation.Left;
                if (!ReadBound(operation.Right, out long amount))
                {
                    if (operation.Operator != ErlangOperators.Plus || !ReadBound(operation.Left, out amount))
                    {
                        return null;
                    }

                    source = operation.Right;
                }

                if (ReadOffset(source, name) is not long initial)
                {
                    return null;
                }

                System.Numerics.BigInteger value = initial;
                value = operation.Operator == ErlangOperators.Plus ? value + amount : value - amount;

                return value >= long.MinValue && value <= long.MaxValue ? (long)value : null;
            }
        }

        // Convert strict comparisons only after an integer guard. The
        // predecessor's failed lower bound refines the next range's upper
        // bound. An upper-bound miss cannot enter any later, lower range.
        private bool TryEmitGuardedIntegerRanges(FunctionDefinition function)
        {
            if (TryEmitGuardedIdentityTable(function) || TryEmitBoundedOffsets(function) || TryEmitMaskedCallList(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: var type, Right: Expr.Binary { Operator: ErlangOperators.OrElse } choice
                    },
                    Body: Expr.Variable returned
                },
                { Patterns: [Erlang.Pattern.Variable fallback], Guard: null, Body: Expr.Call reject }]
                || IsWildcard(input) || input.Name != returned.Name
                || !IsUnaryBif(type, AutoImportNames.IsInteger, input)
                || ReadEntryCall(reject, [fallback.Name], allowControlTransfer: true) is not { } tail)
            {
                return false;
            }

            var ranges = new List<(long Low, long High)>();
            if (!ReadRanges(choice))
            {
                return false;
            }

            int failure = Label();
            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            long? upper = null;
            for (int i = 0; i < ranges.Count; i++)
            {
                var range = ranges[i];
                bool last = i + 1 == ranges.Count;
                int next = last ? failure : Label();
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                owner.EmitTypedRegister(0, IntegerTypeBits, upper: upper);
                owner.LiteralOperand(Term.I(range.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                owner.LiteralOperand(Term.I(range.High));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    range.Low,
                    upper
                );
                owner.instructions.WriteByte(Return);
                if (!last)
                {
                    upper = range.Low - 1;
                    Mark(next);
                }
            }

            Mark(failure);
            EmitRegisterTailCall(tail);

            return true;

            bool ReadRanges(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } either)
                {
                    return ReadRanges(either.Left) && ReadRanges(either.Right);
                }
                if (expression is not Expr.Binary { Operator: ErlangOperators.AndAlso } pair
                    || Bound(pair.Left, true) is not long low || Bound(pair.Right, false) is not long high
                    || low > high || ranges.Count > 0 && ranges[^1].Low <= high)
                {
                    return false;
                }

                ranges.Add((low, high));

                return true;
            }

            long? Bound(Expr expression, bool lower)
            {
                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.Less or ErlangOperators.LessOrEqual
                    or ErlangOperators.Greater or ErlangOperators.GreaterOrEqual
                    } test)
                {
                    return null;
                }
                bool first = lower == (test.Operator is ErlangOperators.Greater or ErlangOperators.GreaterOrEqual);
                if ((first ? test.Left : test.Right) is not Expr.Variable operand || operand.Name != input.Name
                    || !ReadBound(first ? test.Right : test.Left, out long value))
                {
                    return null;
                }
                if (test.Operator is ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual)
                {
                    return value;
                }

                return lower ? value < long.MaxValue ? value + 1 : null : value > long.MinValue ? value - 1 : null;
            }
        }

        // Share the nil test of the first column across the guarded and
        // unguarded rows. Reusing a singleton as a cons tail is legal only
        // after testing its tail for nil. An improper list takes the fallback.
        private bool TryEmitSingletonSplice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [var firstNil, Erlang.Pattern.Variable list],
                    Guard: { } guard, Body: Expr.Variable original
                },
                {
                    Patterns: [var secondNil, Erlang.Pattern.Variable item], Guard: null,
                    Body: Expr.List { Items: [Expr.Variable wrapped], Tail: null }
                },
                    var first, var second,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.List { Tail: null } pair
                }]
                || !IsEmptyListPattern(firstNil) || !IsEmptyListPattern(secondNil)
                || IsWildcard(list) || !IsUnaryBif(guard, AutoImportNames.IsList, list) || original.Name != list.Name
                || IsWildcard(item) || wrapped.Name != item.Name || !DistinctBindings(left, right)
                || !MatchesVariables(pair.Items, left, right)
                || !(Empty(first) && Singleton(second) || Singleton(first) && Empty(second)))
            {
                return false;
            }

            int wrap = Label();
            int inspect = Label();
            int empty = Label();
            int general = Label();
            owner.EmitNilTest(XRegisterTag, 0, inspect);
            owner.Op(IsList, LabelTag, wrap);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(wrap);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(inspect);
            owner.EmitNonemptyList(1, empty);
            owner.Op(GetTail, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitNilTest(XRegisterTag, 2, general);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, general);
            owner.instructions.WriteByte(Return);
            Mark(general);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                1
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;

            static bool Empty(Clause row) =>
                row is { Guard: null, Patterns: [Erlang.Pattern.Variable input, var nil], Body: Expr.Variable result }
                    && !IsWildcard(input) && IsEmptyListPattern(nil) && input.Name == result.Name;

            static bool Singleton(Clause row) =>
                row is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: null
                    }], Body: Expr.List { Tail: null } result
                }
                    && DistinctBindings(input, head) && MatchesVariables(result.Items, input, head);
        }
    }
}
