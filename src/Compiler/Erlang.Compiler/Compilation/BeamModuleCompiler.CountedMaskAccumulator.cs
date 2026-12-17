using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MaskUpdate(
            Atom Selector,
            Expr.Call Recur,
            Expr.Binary Operation,
            long Mask
        );

        private sealed record PairFoldArm(
            Atom Key,
            Expr.Call Tail,
            MaskUpdate? Update,
            Term? Prefix
        );

        private sealed record PairFold(
            List<PairFoldArm> Arms,
            (long Lower, long Upper) Bounds,
            Term Fallback
        );

        private PairFold? ReadPairFold(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses.Count < 4 || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [var empty, Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] }],
                    Body: Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }
                } || !IsEmptyListPattern(empty) || !DistinctBindings(first, second) || x.Name != first.Name || y.Name != second.Name
                || function.Clauses[^1] is not { Guard: null } fallback || !HasUnconditionalParameters(fallback)
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var invalid)
                || invalid is not TupleTerm { Items: [Atom, _] })
            {
                return null;
            }

            var arms = new List<PairFoldArm>();
            var updates = new List<MaskUpdate>();
            var keys = new HashSet<Atom>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [
                            Pattern.List { Items: [Pattern.Literal { Value: Atom key }], Tail: Pattern.Variable rest },
                            var state],
                        Body: Expr.Call { Arguments: [Expr.Variable next, var nextState] } recur
                    }
                    || UnwrapTerminalPattern(state) is not (Pattern.Tuple { Items: [Pattern.Variable flags, Pattern.Variable options] }, var alias)
                    || alias is not null && (alias == rest.Name || alias == flags.Name || alias == options.Name)
                    || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                    || !DistinctBindings(rest, flags, options) || next.Name != rest.Name || !keys.Add(key))
                {
                    return null;
                }

                // ReuseEntryTupleCarriers can replace an unchanged constructor
                // with its checked input alias before range propagation.
                if (nextState is Expr.Variable carried && alias == carried.Name && alias != VariableScopeNames.Wildcard)
                {
                    arms.Add(new(
                        key,
                        recur,
                        null,
                        null
                    ));
                    continue;
                }

                if (nextState is not Expr.Tuple { Items: [var left, var right] })
                {
                    return null;
                }

                MaskUpdate? update = null;
                Term? prefix = null;
                if (left is Expr.Binary
                    {
                        Operator: ErlangOperators.BitwiseOr or ErlangOperators.BitwiseAnd,
                        Left: Expr.Variable input, Right: var operand
                    } op
                    && input.Name == flags.Name && ReadBound(operand, out long mask) && mask >= 0
                    && mask <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                {
                    update = new(
                        key,
                        recur,
                        op,
                        mask
                    );
                    updates.Add(update);
                }
                else if (left is not Expr.Variable same || same.Name != flags.Name)
                {
                    return null;
                }

                if (update is null && right is Expr.List { Items: [var head], Tail: Expr.Variable tail }
                    && tail.Name == options.Name && AttributeLiteral.TryNormalizeConstant(head, out var element))
                {
                    prefix = element;
                }
                else if (right is not Expr.Variable retained || retained.Name != options.Name)
                {
                    return null;
                }

                arms.Add(new(
                    key,
                    recur,
                    update,
                    prefix
                ));
            }

            if (updates.Count == 0 || ReadClosedMaskRange(function, updates, arms) is not { } range)
            {
                return null;
            }

            return new(arms, range, invalid);
        }

        private bool TryEmitPairFold(FunctionDefinition function)
        {
            if (ReadPairFold(function) is not { } plan)
            {
                return false;
            }

            var arms = plan.Arms.OrderByDescending(arm => arm.Key,
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true))).ToArray();
            int[] labels = arms.Select(_ => Label()).ToArray();
            int done = Label();
            int miss = Label();
            owner.EmitNonemptyList(0, done);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitLiteralBranches(2, miss, arms.Select((arm, i) => ((Term)arm.Key, labels[i])).ToArray());
            for (int i = 0; i < arms.Length; i++)
            {
                Mark(labels[i]);
                var arm = arms[i];
                if (arm.Update is { } change)
                {
                    owner.EmitTuplePart(1, 0, 2);
                    var at = location;
                    owner.EmitArithmeticLine(change.Operation.SourceLine, ref at);
                    EmitCheckedArithmetic(change.Operation.Operator, 3);
                    owner.EmitTypedRegister(
                        2,
                        IntegerTypeBits,
                        plan.Bounds.Lower,
                        plan.Bounds.Upper
                    );
                    owner.LiteralOperand(Term.I(change.Mask));
                    owner.Operand(XRegisterTag, 2);
                    EmitOwnedRecordHeap(3, 3);
                    owner.EmitTuplePart(1, 1, 1);
                }
                else if (arm.Prefix is { } prefix)
                {
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
                    owner.EmitTuplePart(1, 0, 2);
                    owner.EmitTuplePart(1, 1, 1);
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(prefix);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 1);
                }

                if (arm.Update is not null || arm.Prefix is not null)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitTerminalCallTail(
                    arm.Tail,
                    null,
                    false,
                    0
                );
            }

            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, miss);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.EmitConstant(plan.Fallback, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record GuardedFold(
            Expr.Call Fold,
            PairFold Plan,
            Term Initial,
            long Mask,
            Integer Expected,
            Expr.Binary Extend,
            long Extension
        );

        private GuardedFold? ReadGuardedFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable list], Guard: { } test,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable arg, var start] } fold,
                        Clauses: [
                        {
                            Patterns: [Pattern.Tuple { Items: [Pattern.Variable flags, Pattern.Variable options] }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Right: Expr.Literal { Value: Integer expected },
                                Left: Expr.Binary { Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable checkedValue, Right: var bits } andOp
                            },
                            Body: Expr.Tuple
                            {
                                Items: [
                                Expr.Binary { Operator: ErlangOperators.BitwiseOr, Left: Expr.Variable original, Right: var extra } extend,
                                Expr.Variable retained]
                            }
                        }, var miss]
                    }
                }]
                || !DistinctBindings(list, flags, options) || list.Name != arg.Name
                || !IsDirectStateBif(test, AutoImportNames.IsList, list.Name) || !HasFreshIdentityExit(miss, list)
                || checkedValue.Name != flags.Name || original.Name != flags.Name || retained.Name != options.Name
                || !ReadBound(bits, out long mask) || mask < 0 || mask > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || !ReadBound(extra, out long extension) || !AttributeLiteral.TryNormalizeConstant(start, out var initial)
                || !HasOrdinaryClosedTryTarget(fold) || ReadPairFold(localFunctions[(fold.Function, 2)]) is not { } plan)
            {
                return null;
            }

            return new(
                fold,
                plan,
                initial,
                mask,
                expected,
                extend,
                extension
            );
        }

        private bool TryEmitPairFoldGuard(FunctionDefinition function)
        {
            if (ReadGuardedFold(function) is not { } guardPlan)
            {
                return false;
            }

            var (fold, plan, initial, mask, expected, extend, extension) = guardPlan;
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            bool listKnown = !owner.exportedFunctions.Contains(signature) && !sites.Indirect.Contains(signature)
                && sites.Direct.TryGetValue(signature, out var callers) && callers.Count > 0
                && callers.All(site => !site.InNestedScope && site.Call.Arguments is [Expr.Variable parameter]
                    && site.Clause.Guard is { } guard && IsDirectStateBif(guard, AutoImportNames.IsList, parameter.Name));
            if (!listKnown)
            {
                owner.Op(IsList, LabelTag, owner.nextLabel - 2);
                owner.Operand(XRegisterTag, 0);
            }

            int forward = Label();
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(initial, 1);
            var at = EmitBranchCall(fold, location);
            owner.EmitTuplePart(0, 0, 1);
            EmitCheckedArithmetic(ErlangOperators.BitwiseAnd, 2, forward);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits | AtomTypeBits,
                plan.Bounds.Lower,
                plan.Bounds.Upper
            );
            owner.LiteralOperand(Term.I(mask));
            owner.Operand(XRegisterTag, 2);
            var result = MaskResultRange(plan.Bounds, ErlangOperators.BitwiseAnd, mask);
            owner.Op(ExactEqualTest, LabelTag, forward);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                result.Lower,
                result.Upper
            );
            owner.LiteralOperand(expected);
            owner.EmitArithmeticLine(extend.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.BitwiseOr, 2);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                plan.Bounds.Lower,
                plan.Bounds.Upper
            );
            owner.LiteralOperand(Term.I(extension));
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(forward);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitMaskPairFlow(FunctionDefinition function) =>
            function.Arity is 1 or 2 && CanUseEntryTypeFacts() && recursiveClosure is null
            && !function.IsInlineFailure && !owner.IsDeclaredNative((function.Name, function.Arity))
            && (TryEmitPairFold(function) || TryEmitPairFoldGuard(function));

        private bool TryEmitClosedMaskFold(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity != 2 || function.IsInlineFailure || owner.IsDeclaredNative(signature)
                || !entries.TryGetValue(signature, out int entry) || function.Clauses.Count < 4
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [var empty, Pattern.Variable result], Body: Expr.Variable returned
                }
                || !IsEmptyListPattern(empty) || !DistinctBindings(result) || result.Name != returned.Name
                || function.Clauses[^1] is not { Guard: null } fallback || !HasUnconditionalParameters(fallback)
                || ReadThrow(fallback.Body) is not { } reject)
            {
                return false;
            }

            Atom? tag = null;
            var updates = new List<MaskUpdate>();
            var selectors = new HashSet<Atom>();
            foreach (var clause in function.Clauses.Take(function.Clauses.Count - 2))
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [
                            Pattern.List
                        {
                            Items: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Literal { Value: Atom selector }] }],
                            Tail: Pattern.Variable rest
                        },
                            Pattern.Variable accumulator
                        ],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [
                                Expr.Variable tail,
                                Expr.Binary
                            {
                                Operator: ErlangOperators.BitwiseOr or ErlangOperators.BitwiseAnd,
                                Left: Expr.Variable input, Right: var operand
                            } operation
                            ]
                        } recur
                    }
                    || recur.Function != function.Name || !DistinctBindings(rest, accumulator)
                    || rest.Name != tail.Name || accumulator.Name != input.Name || tag is not null && !tag.Equals(key)
                    || !selectors.Add(selector) || !TryFoldSourceConstant(operand, out var constant) || constant is not Integer mask
                    || mask.Value < BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                    || mask.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                    || operation.Operator == ErlangOperators.BitwiseOr && mask.Value.Sign < 0)
                {
                    return false;
                }

                tag = key;
                updates.Add(new(
                    selector,
                    recur,
                    operation,
                    (long)mask.Value
                ));
            }

            if (tag is null || ReadClosedMaskRange(function, updates) is not { } bounds)
            {
                return false;
            }

            // The non-list path still needs X0 for the nil test. Inside the
            // cons branch every rejection discards the input, so GET_LIST
            // can put the tail in X0 and the projection can replace the head.
            updates.Sort((a, b) => TermOrder.Compare(a.Selector, b.Selector, exact: true));
            int[] targets = updates.Select(_ => Label()).Reverse().ToArray();
            int nonCons = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, nonCons);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitMembershipSelect(2, invalid, updates.Select((update, i) => ((Term)update.Selector, targets[i])));

            for (int i = updates.Count - 1; i >= 0; i--)
            {
                Mark(targets[i]);
                var update = updates[i];
                var range = MaskResultRange(bounds, update);
                if (range.Lower == range.Upper)
                {
                    owner.EmitConstant(Term.I(range.Lower), 1);
                }
                else
                {
                    var at = location;
                    owner.EmitArithmeticLine(update.Operation.SourceLine, ref at);
                    EmitCheckedArithmetic(update.Operation.Operator, function.Arity);
                    owner.EmitTypedRegister(
                        1,
                        IntegerTypeBits,
                        bounds.Lower,
                        bounds.Upper
                    );
                    owner.LiteralOperand(Term.I(update.Mask));
                    owner.Operand(XRegisterTag, 1);
                }

                EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), function.Arity, null);
            }

            Mark(nonCons);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            if (ReadStackFreeThrow(reject.Call, requireCallerHandler: true) is { } raised)
            {
                owner.EmitConstant(reject.Value, 1);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitRegisterTailTarget(raised, raised.Arguments.Count);
            }
            else
            {
                owner.EmitConstant(reject.Value, 0);
                EmitRegisterTailTarget(reject.Call with { Module = ErlangModuleNames.Module }, 1);
            }

            return true;
        }

        private (long Lower, long Upper)? ReadClosedMaskRange(FunctionDefinition function, List<MaskUpdate> updates, List<PairFoldArm>? pairs = null)
        {
            long lower = long.MaxValue;
            long upper = 0;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if ((caller.Name, caller.Arity) == (function.Name, function.Arity))
                {
                    return pairs is null
                        ? updates.Any(update => ReferenceEquals(call, update.Recur))
                        : pairs.Any(arm => ReferenceEquals(call, arm.Tail));
                }

                if (!TryFoldSourceConstant(call.Arguments[1], out var argument))
                {
                    return false;
                }

                if (pairs is not null)
                {
                    if (argument is not TupleTerm { Items: [var mask, _] })
                    {
                        return false;
                    }

                    argument = mask;
                }

                if (argument is not Integer seed
                    || seed.Value.Sign < 0 || seed.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                {
                    return false;
                }

                lower = Math.Min(lower, (long)seed.Value);
                upper = Math.Max(upper, (long)seed.Value);

                return true;
            }
            ) || lower == long.MaxValue)
            {
                return null;
            }

            // Join the entry seeds with all back edges to a fixed point. No
            // accepted update can introduce a bit beyond the input/mask width.
            (long Lower, long Upper) before;
            do
            {
                before = (lower, upper);
                foreach (var update in updates)
                {
                    var next = MaskResultRange(before, update);
                    lower = Math.Min(lower, next.Lower);
                    upper = Math.Max(upper, next.Upper);
                }
            }
            while (before != (lower, upper));

            return (lower, upper);
        }

        // beam_bounds:bounds/3 for a nonnegative finite interval and a
        // constant right operand. Negative AND masks use OTP's coarse
        // approximation even where exact bit analysis would be stronger.
        private static (long Lower, long Upper) MaskResultRange((long Lower, long Upper) input, MaskUpdate update) =>
            MaskResultRange(input, update.Operation.Operator, update.Mask);

        private static (long Lower, long Upper) MaskResultRange((long Lower, long Upper) input, string operation, long mask)
        {
            if (mask < 0)
            {
                return (0, input.Upper);
            }

            bool union = operation == ErlangOperators.BitwiseOr;
            long fixedBits = union ? mask : ~mask & BeamBinaryExtractRangeLimits.MaximumEncodedInteger;
            long lower = input.Lower;
            long upper = input.Upper;
            bool minimize = true;
            bool maximize = true;

            // For singleton C=D in min_band/max_band and min_bor/max_bor
            // only the left bound can be adjusted. At the highest feasible
            // forced bit, clear the lower suffix or set the upper suffix.
            for (long bit = 1L << System.Numerics.BitOperations.Log2((ulong)fixedBits); bit != 0; bit >>= 1)
            {
                if ((fixedBits & bit) == 0)
                {
                    continue;
                }

                if (minimize && (lower & bit) == 0)
                {
                    long candidate = (lower | bit) & -bit;
                    if (candidate <= input.Upper)
                    {
                        lower = candidate;
                        minimize = false;
                    }
                }

                if (maximize && (upper & bit) != 0)
                {
                    long candidate = (upper - bit) | (bit - 1);
                    if (candidate >= input.Lower)
                    {
                        upper = candidate;
                        maximize = false;
                    }
                }
            }

            return union ? (lower | mask, upper | mask) : (lower & mask, upper & mask);
        }

        private bool TryEmitCountedMaskAccumulator(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Literal { Value: Integer zero }, Pattern.Variable finalList, Pattern.Variable finalCount],
                    Body: Expr.Tuple { Items: [Expr.Variable returnedList, Expr.Variable returnedCount] }
                },
                {
                    Guard: null,
                    Patterns: [Pattern.Variable value, Pattern.Variable list, Pattern.Variable count],
                    Body: Expr.Call
                    {
                        Module: null,
                        DynamicRemote: false,
                        Arguments:
                            [
                                Expr.Binary
                            {
                                Operator: ErlangOperators.ShiftRight,
                                Left: Expr.Variable shifted, Right: Expr.Literal { Value: Integer width }
                            } shift,
                                Expr.List
                            {
                                Items:
                                    [
                                        Expr.Binary
                                    {
                                        Operator: ErlangOperators.BitwiseOr,
                                        Left: Expr.Binary
                                        {
                                            Operator: ErlangOperators.BitwiseAnd,
                                            Left: Expr.Variable masked, Right: Expr.Literal { Value: Integer mask }
                                        } maskOperation,
                                        Right: Expr.Literal { Value: Integer marker }
                                    } markerOperation
                                    ],
                                Tail: Expr.Variable rest
                            },
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable incremented, Right: Expr.Literal { Value: Integer increment }
                            } add
                            ]
                    } recur
                }
                ]
                || !zero.Value.IsZero || !DistinctBindings(finalList, finalCount) || !DistinctBindings(value, list, count)
                || finalList.Name != returnedList.Name || finalCount.Name != returnedCount.Name
                || value.Name != shifted.Name || value.Name != masked.Name || list.Name != rest.Name
                || count.Name != incremented.Name || recur.Function != function.Name
                || width.Value <= 0 || width.Value > int.MaxValue || mask.Value < 0 || mask.Value > int.MaxValue
                || marker.Value < 0 || marker.Value > int.MaxValue || increment.Value <= 0 || increment.Value > int.MaxValue
                || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            PairFacts argument = ReadJoinedNumericArgument(function, 0);
            PairFacts counter = ReadJoinedNumericArgument(function, 2);
            if ((argument & PairFacts.Natural) != PairFacts.Natural
                && (argument & (PairFacts.Integer | PairFacts.NonnegativeNumber)) != (PairFacts.Integer | PairFacts.NonnegativeNumber)
                || (counter & PairFacts.Positive) != PairFacts.Positive)
            {
                return false;
            }

            int recurse = Label();
            owner.Op(ExactEqualTest, LabelTag, recurse);
            owner.EmitTypedRegister(0, IntegerTypeBits, 0);
            owner.LiteralOperand(zero);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 2));
            owner.instructions.WriteByte(Return);

            Mark(recurse);
            BeamSourceLocation previous = location;
            EmitOperation(
                shift,
                width,
                0,
                3,
                3,
                1
            );
            EmitOperation(
                maskOperation,
                mask,
                0,
                4,
                0,
                1
            );
            EmitOperation(
                markerOperation,
                marker,
                0,
                4,
                0,
                0,
                (long)mask.Value
            );
            EmitOperation(
                add,
                increment,
                2,
                4,
                2,
                1
            );

            owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 3);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, entry);

            return true;

            void EmitOperation(
                Expr.Binary operation,
                Integer constant,
                int input,
                int live,
                int result,
                long minimum,
                long? maximum = null
            )
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                owner.EmitTypedRegister(
                    input,
                    IntegerTypeBits,
                    minimum,
                    maximum
                );
                owner.LiteralOperand(constant);
                owner.Operand(XRegisterTag, result);
            }
        }
    }
}
