using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A branch that reconstructs the same cons can return its input.
        // Keep the source list intact while dispatching on the head.
        // A length comparison can be narrowed to an integer comparison
        // only on the parameter proven to originate from length/1. The
        // other numeric guard still admits positive fractions and 0.0
        // must not satisfy a literal integer pattern.
        private bool TryEmitBoundedOffsetRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.Literal { Value: Integer last }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable sign, Right: Expr.Literal { Value: Integer lower }
                    }
                } positive,
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Literal { Value: Integer zero },
                        Erlang.Pattern.Literal { Value: Integer end }],
                    Guard: null
                } origin,
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable rest],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable length, Right: Expr.Literal { Value: Integer limit }
                    }
                } other]
                || !last.Value.IsZero || !lower.Value.IsZero || !zero.Value.IsZero || !end.Value.IsZero || !limit.Value.IsZero
                || !DistinctBindings(x, y) || IsWildcard(first) || !DistinctBindings(a, b, rest)
                || sign.Name != y.Name || length.Name != rest.Name
                || PlanOffset(
                    positive.Body,
                    x.Name,
                    y.Name,
                    true
                ) is not { } emitPositive
                || PlanOffset(
                    origin.Body,
                    first.Name,
                    null,
                    false
                ) is not { } emitOrigin
                || PlanOffset(
                    other.Body,
                    a.Name,
                    b.Name,
                    false
                ) is not { } emitOther
                || !HasForwardedEntryFact(function, 2, IsLength)
                || !HasForwardedEntryFact(function, 0, IsNumber)
                || !HasForwardedEntryFact(function, 1, IsNumber))
            {
                return false;
            }

            int more = Label();
            int notPositive = Label();
            int failed = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(last);
            owner.Op(IsLess, LabelTag, notPositive);
            owner.LiteralOperand(lower);
            owner.EmitTypedRegister(1, NumberTypeBits);
            emitPositive();
            Mark(notPositive);
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.EmitTypedRegister(
                1,
                NumberTypeBits,
                null,
                0
            );
            owner.LiteralOperand(zero);
            emitOrigin();
            Mark(more);
            owner.Op(IsGreaterOrEqual, LabelTag, failed);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(new Integer(limit.Value + 1));
            emitOther();
            Mark(failed);
            owner.EmitConstant(end, 2);
            JumpTo(failure);

            return true;

            bool IsLength(Expr expression) => expression is Expr.Call
            {
                Function: AutoImportNames.Length, Arguments.Count: 1
            } call && owner.ResolvesErlangBif(call);

            static bool IsNumber(Expr expression) => expression is Expr.Binary
            {
                Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
            } or Expr.Literal { Value: Integer or FloatTerm };

            Action? PlanOffset(
                Expr body,
                string input,
                string? addend,
                bool positiveOnly
            )
            {
                if (body is not Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag }, Expr.List { Items: [var term], Tail: null }]
                    })
                {
                    return null;
                }

                Expr.Binary? sum = null;
                if (addend is not null)
                {
                    if (term is not Expr.Binary { Operator: ErlangOperators.Plus, Right: Expr.Variable rhs } addition
                        || rhs.Name != addend)
                    {
                        return null;
                    }

                    sum = addition;
                    term = addition.Left;
                }

                if (term is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer bias }, Right: Expr.Variable value
                    } initial || value.Name != input)
                {
                    return null;
                }

                return () =>
                {
                    var at = location;
                    if (!bias.Value.IsZero)
                    {
                        StartSum(initial, sum is null ? 1 : 2);
                        owner.LiteralOperand(bias);
                        owner.Operand(XRegisterTag, 0);
                    }

                    if (sum is not null)
                    {
                        StartSum(sum, 2);
                        owner.EmitTypedRegister(1, NumberTypeBits, positiveOnly ? 0 : null);
                        owner.Operand(XRegisterTag, 0);
                    }

                    EmitOwnedRecordHeap(5, 1);
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                    owner.instructions.WriteByte(Return);

                    void StartSum(Expr.Binary expression, int live)
                    {
                        owner.EmitArithmeticLine(expression.SourceLine, ref at);
                        owner.Op(GcBifTwo, LabelTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, live);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, expression.Operator, 2));
                        owner.EmitTypedRegister(0, NumberTypeBits);
                    }
                };
            }
        }

        private bool TryEmitLengthContinuation(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || owner.receiveScratchRegisters is not null || function.Arity is not (2 or 3))
            {
                return false;
            }

            return TryEmitCountedPrefix(function) || TryEmitGuardedSuffix(function) || TryEmitRepeatedPrefix(function);
        }

        private (long Lower, long Upper)? ReadForwardedWidth(FunctionDefinition function, int index)
        {
            long low = long.MaxValue;
            long high = long.MinValue;
            if (!HasForwardedEntryFact(function, index, Collect) || low > high)
            {
                return null;
            }

            return (low, high);

            bool Collect(Expr argument)
            {
                if (argument is not Expr.Literal { Value: Integer size } || size.Value.Sign < 0 || size.Value > ListLengthTypeMaximum)
                {
                    return false;
                }

                low = Math.Min(low, (long)size.Value);
                high = Math.Max(high, (long)size.Value);

                return true;
            }
        }

        private bool TryEmitCountedPrefix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable width, Pattern.Variable text],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable count, Value: Expr.Call { Function: AutoImportNames.Length } length },
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Call
                            {
                                Arguments: [
                        Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable limit, Right: Expr.Variable used } difference,
                        var item]
                            } supply, Right: Expr.Variable tail
                        }]
                    }
                }]
                || !DistinctBindings(width, text, count) || !MatchesVariables(length.Arguments, text)
                || !owner.ResolvesErlangBif(length) || !TryResolveOrdinaryCallTarget(supply, out _)
                || limit.Name != width.Name || used.Name != count.Name || tail.Name != text.Name
                || !TryFoldSourceConstant(item, out var constant) || ReadForwardedWidth(function, 0) is not { } range
                || !HasForwardedEntryFact(
                    function,
                    1,
                    argument => argument is Expr.Call
                    { Function: AutoImportNames.IntegerToList, Arguments.Count: 1 or 2 } call && TryResolveOrdinaryCallTarget(call, out var module) && module == ErlangModuleNames.Module
                ))
            {
                return false;
            }

            // The conversion never returns an empty list. Preserve that
            // list once for the append and consume the two X operands in place.
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitCallLine(length, location);
            var at = CallLocation(length, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
            owner.EmitTypedRegister(1, ConsTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, difference.Operator, 2));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                range.Lower,
                range.Upper
            );
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                1,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(constant, 1);
            EmitBranchCall(supply, at);
            ReloadOutgoingY(0, 1);
            EmitAppendTail(1);

            return true;
        }

        private bool TryEmitGuardedSuffix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable width, Pattern.Variable text, Pattern.Variable fill],
                    Body: Expr.Case
                    {
                        Value: Expr.Call measure, Clauses: [
                        {
                            Patterns: [Pattern.Variable count], Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Less,
                                Left: Expr.Variable tested, Right: Expr.Variable bound
                            },
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Variable head,
                                Right: Expr.Call
                                {
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Minus, Left: Expr.Variable limit,
                                        Right: Expr.Variable used
                                    } difference, Expr.Variable item]
                                } supply
                            }
                        },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Variable original }]
                    }
                }]
                || !DistinctBindings(
                    width,
                    text,
                    fill,
                    count
                ) || !IsWildcard(ignored)
                || !MatchesVariables(measure.Arguments, text) || !TryResolveOrdinaryCallTarget(measure, out _)
                || !TryResolveOrdinaryCallTarget(supply, out _) || bound.Name != width.Name || limit.Name != width.Name
                || count.Name != tested.Name || used.Name != count.Name || item.Name != fill.Name
                || head.Name != text.Name || original.Name != text.Name)
            {
                return false;
            }

            Integer? maximum = null;
            Term? pad = null;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (_, call) =>
                {
                    if (!TryFoldSourceConstant(call.Arguments[0], out var value) || value is not Integer size
                        || size.Value.Sign < 0 || size.Value > ListLengthTypeMaximum
                        || !TryFoldSourceConstant(call.Arguments[2], out var mark))
                    {
                        return false;
                    }

                    maximum ??= size;
                    pad ??= mark;

                    return maximum.Equals(size) && TermOrder.Compare(pad, mark, exact: true) == 0;
                }
            ) || maximum is null || pad is null)
            {
                return false;
            }

            // A successful term comparison against a finite integer
            // excludes non-numeric terms. It still admits floating points.
            int unchanged = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(measure, location);
            owner.Op(IsLess, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(maximum);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, difference.Operator, 2));
            owner.LiteralOperand(maximum);
            owner.EmitTypedRegister(0, NumberTypeBits, upper: (long)maximum.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(pad, 1);
            EmitBranchCall(supply, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitAppendTail(1);
            Mark(unchanged);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitRepeatedPrefix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable number, Pattern.Variable size], Guard: Expr.Call { Function: AutoImportNames.IsInteger } guard,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Call { Function: AutoImportNames.IntegerToList } convert, Expr.Variable firstWidth]
                    } retry
                },
                {
                    Patterns: [Pattern.Variable text, Pattern.Variable width],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Call { Function: AutoImportNames.Length } measure, Right: Expr.Variable target
                    },
                    Body: Expr.Variable original
                },
                {
                    Guard: null, Patterns: [Pattern.Variable tail, Pattern.Variable remaining],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.List { Items: [var item], Tail: Expr.Variable rest }, Expr.Variable secondWidth]
                    } recur
                }]
                || !DistinctBindings(number, size) || !DistinctBindings(text, width) || !DistinctBindings(tail, remaining)
                || !MatchesVariables(guard.Arguments, number) || !MatchesVariables(convert.Arguments, number)
                || !MatchesVariables(measure.Arguments, text) || !owner.ResolvesErlangBif(guard)
                || !owner.ResolvesErlangBif(measure) || !TryResolveOrdinaryCallTarget(convert, out var module) || module != ErlangModuleNames.Module
                || retry.Function != function.Name || recur.Function != function.Name || size.Name != firstWidth.Name
                || width.Name != target.Name || text.Name != original.Name || tail.Name != rest.Name
                || remaining.Name != secondWidth.Name || !TryFoldSourceConstant(item, out var prefix)
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || ReadForwardedWidth(function, 1) is not { } range)
            {
                return false;
            }

            int check = Label();
            int extend = Label();
            EmitProjectionTest(IsInteger, 0, check);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(convert, location);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(entry, 2, 1);

            Mark(check);
            owner.Op(GcBifOne, LabelTag, extend);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Op(ExactEqualTest, LabelTag, extend);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                range.Lower,
                range.Upper
            );
            owner.instructions.WriteByte(Return);
            Mark(extend);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitTailLocal(entry, 2, null);

            return true;
        }

        private bool TryEmitMeasuredArgumentPair(FunctionDefinition function, int failure)
        {
            if (TryEmitLengthContinuation(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable data, Erlang.Pattern.Variable config],
                    Guard: Expr.Call listGuard,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved,
                            Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable options] } collect
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call
                            {
                                Arguments: [
                                        Expr.Variable state,
                                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Multiply,
                                        Left: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable items] } measure,
                                        Right: Expr.Literal { Value: Integer scale }
                                    } product,
                                    Right: Expr.Literal { Value: Integer delta }
                                } difference]
                            } consume
                        },
                            Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } join]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable count],
                    Guard: Expr.Call countGuard,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable left, Expr.Variable right,
                            Expr.Call { Arguments: [Expr.Variable size, Expr.Literal fill] } expand]
                    } retry
                }]
                || !DistinctBindings(
                    context,
                    data,
                    config,
                    saved,
                    result
                ) || !DistinctBindings(first, second, count)
                || !MatchesDispatchGuard(listGuard, IsList, config.Name) || !MatchesDispatchGuard(countGuard, IsInteger, count.Name)
                || context.Name != state.Name || data.Name != source.Name || data.Name != items.Name || config.Name != options.Name
                || a.Name != result.Name || b.Name != saved.Name || first.Name != left.Name || second.Name != right.Name
                || count.Name != size.Name || !owner.ResolvesErlangBif(measure)
                || scale.Value <= 1 || scale.Value > long.MaxValue / ListLengthTypeMaximum || delta.Value.IsZero
                || !TryResolveOrdinaryCallTarget(collect, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || !TryResolveOrdinaryCallTarget(join, out var target) || !TryResolveOrdinaryCallTarget(expand, out _)
                || !HasOrdinaryClosedTryTarget(retry) || retry.Function != function.Name)
            {
                return false;
            }

            int number = Label();
            EmitProjectionTest(IsList, 2, number);
            SaveInputs();
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(collect, location);
            owner.EmitCallLine(measure, at);
            at = CallLocation(measure, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Apply(product, scale, ListLengthTypeMaximum);
            Apply(difference, delta, ListLengthTypeMaximum * (long)scale.Value);

            // Once the measurement has consumed the source, exchange the
            // other live input for the first result and drop the dead slot.
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(consume, at);
            ReloadOutgoingY(0, 1);
            EmitPreparedFrameTail(new EntryCall(
                join,
                target,
                [],
                []
            ), at, 1);
            Mark(number);
            EmitProjectionTest(IsInteger, 2, failure);
            SaveInputs();
            owner.EmitConstant(fill.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitBranchCall(expand, location);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            EmitTerminalCallTail(
                retry,
                null,
                true,
                2
            );

            return true;

            void SaveInputs()
            {
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
            }

            void Apply(Expr.Binary operation, Integer operand, long bound)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    bound <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger ? bound : null
                );
                owner.LiteralOperand(operand);
                owner.Operand(XRegisterTag, 1);
            }
        }

        // A single generator can only shadow its own binder. Inspect
        // original calls before lifting to distinguish a captured offset
        // from a similarly named iteration variable.
        private bool HasCapturedIntegerInput(FunctionDefinition function)
        {
            if (owner.SourceModule is not { } module)
            {
                return false;
            }

            var originals = module.Functions.ToDictionary(f => (f.Name, f.Arity));

            return originals.ContainsKey((function.Name, function.Arity))
                && HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    owner.exportedFunctions,
                    originals,
                    (caller, site) =>
                {
                    if (site.Arguments[1] is not Expr.Variable value)
                    {
                        return false;
                    }

                    foreach (var clause in caller.Clauses)
                    {
                        var body = clause.Body;
                        var items = body is Expr.Call { Arguments: [_, Expr.ListComprehension nested] }
                            ? nested : body as Expr.ListComprehension;
                        if (items is not
                            {
                                Items: [Expr.Call op],
                                Qualifiers: [ComprehensionQualifier.Generator { Pattern: Erlang.Pattern.Variable binder }]
                            } || !ReferenceEquals(site, op) || binder.Name == value.Name)
                        {
                            continue;
                        }

                        for (int i = 0; i < clause.Patterns.Count; i++)
                        {
                            if (clause.Patterns[i] is Erlang.Pattern.Variable input && input.Name == value.Name)
                            {
                                return HasForwardedEntryFact(caller, i, IsIntegerExpression);
                            }
                        }
                    }

                    return false;
                }
                );

            bool IsIntegerExpression(Expr value) => value switch
            {
                Expr.Literal { Value: Integer } => true,
                Expr.Call { Arguments.Count: 1, Function: AutoImportNames.Length } length => owner.ResolvesErlangBif(length),
                Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply } op =>
                    IsIntegerExpression(op.Left) && IsIntegerExpression(op.Right),
                _ => false
            };
        }

        private bool TryEmitMaskedCallProduct(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable input], Tail: null }, Erlang.Pattern.Variable offset],
                    Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Binary first] } left,
                        Expr.Call { Arguments: [Expr.Binary second] } right,
                        Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable baseValue, Right: Expr.Binary third } difference]
                    }
                }] || !DistinctBindings(input, offset) || baseValue.Name != offset.Name
                || !TryResolveOrdinaryCallTarget(left, out _) || !TryResolveOrdinaryCallTarget(right, out _)
                || Mask(first) is not { } a || Mask(second) is not { } b || Mask(third) is not { } c)
            {
                return false;
            }

            bool integer = owner.HasIntegerEntryFact((function.Name, function.Arity), 1) || HasCapturedIntegerInput(function);
            EmitProjectionTest(IsNonemptyList, 0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitProjectionTest(IsNil, 3, failure);
            var at = location;
            Apply(first, a, true);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            at = EmitBranchCall(left, at);

            // The first successful band is the proof for both later
            // operations. No integer assumption is valid on the entry edge.
            Apply(second, b, false);
            SaveOutgoingX(0, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(right, at);
            Apply(third, c, false);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, difference.Operator, 2));
            if (integer)
            {
                owner.EmitTypedRegister(2, IntegerTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 2);
            }

            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                (long)c.Value
            );
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTagMatchTuple(
                0,
                (YRegisterTag, 0),
                (XRegisterTag, 0),
                (XRegisterTag, 1)
            );
            owner.EmitFrameReturn(3);

            return true;

            Integer? Mask(Expr.Binary expression) => expression is
            {
                Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer mask }
            } && value.Name == input.Name && mask.Value.Sign > 0 && mask.Value <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                ? mask : null;

            void Apply(Expr.Binary operation, Integer mask, bool initial)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, initial ? 3 : 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                if (initial)
                {
                    owner.Operand(XRegisterTag, 2);
                }
                else
                {
                    owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
                }

                owner.LiteralOperand(mask);
                owner.Operand(XRegisterTag, initial ? 0 : 1);
            }
        }

        // beam_ssa_pre_codegen releases intervals ending at the
        // definition before choosing the lowest available X register.
        // Keep repeated inputs live and type only successful results.
        private bool TryEmitBitwiseTree(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Body: Expr.Binary tree } clause]
                || tree.Operator is not (ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.BitwiseAnd)
                || !HasUnconditionalParameters(clause)
                || ReadArithmeticListInputs(clause, -1) is not { } inputs
                || !LocalFunctionEntries.Walk(tree).All(node => node is Expr.Variable or Expr.Literal { Value: Integer }
                    or Expr.Binary
                {
                    Operator: ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.BitwiseAnd
                            or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight
                }))
            {
                return false;
            }

            if (PlanRegisterArithmetic(
                [tree],
                inputs,
                function.Arity,
                tail: true,
                reuseLowestAvailable: true
            ) is not { Steps.Count: >= 2, Outputs: [{ Register: 0, Constant: null }] } plan
                || !plan.Steps.Any(step => step.Expression.Operator is ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight))
            {
                return false;
            }

            EmitRegisterArithmetic(plan, location);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // beam_ssa_pre_codegen:reserve_xregs/3. In straight-line tuple
        // producers, release the last reads before assigning a destination.
        // Constructors can follow all checked operations, but their inputs
        // remain live until the heap reservation.
        private bool TryEmitOrderedArithmeticProducts(FunctionDefinition function)
        {
            if (TryEmitBitwiseTree(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity < 2
                || function.Clauses is not [
                { Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, ..], Guard: null } same,
                { Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable left, Right: Expr.Variable right } } above,
                { Guard: null } other]
                || a.Name != b.Name || IsWildcard(a)
                || above.Patterns is not [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, ..]
                || left.Name != x.Name || right.Name != y.Name
                || Plan(same, true) is not { } emitEqual
                || Plan(above, false) is not { } emitGreater
                || Plan(other, false) is not { } emitDefault)
            {
                return false;
            }

            int distinct = Label();
            int remaining = Label();
            owner.Op(ExactEqualTest, LabelTag, distinct);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            emitEqual();
            Mark(distinct);
            owner.Op(IsLess, LabelTag, remaining);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            emitGreater();
            Mark(remaining);
            emitDefault();

            return true;

            Action? Plan(Clause row, bool equal)
            {
                if (row.Body is not Expr.Tuple tuple)
                {
                    return null;
                }

                var registers = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < row.Patterns.Count; i++)
                {
                    if (row.Patterns[i] is not Erlang.Pattern.Variable parameter
                        || !IsWildcard(parameter) && !(equal && i == 1) && !registers.TryAdd(parameter.Name, i))
                    {
                        return null;
                    }
                }

                var arithmetic = new List<(int Field, Expr.Binary Operation, int Left, int Right)>();
                var lists = new List<(int Field, int Input)>();
                var tags = new List<(int Field, Atom Value)>();
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    switch (tuple.Items[i])
                    {
                        case Expr.Literal { Value: Atom tag }:
                            tags.Add((i, tag));
                            break;
                        case Expr.List { Items: [Expr.Variable item], Tail: null } when registers.TryGetValue(item.Name, out int source):
                            lists.Add((i, source));
                            break;
                        case Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight,
                            Left: Expr.Variable lhs, Right: Expr.Variable rhs
                        } op when registers.TryGetValue(lhs.Name, out int first) && registers.TryGetValue(rhs.Name, out int second):
                            arithmetic.Add((i, op, first, second));
                            break;
                        default:
                            return null;
                    }
                }

                if (arithmetic.Count == 0)
                {
                    return null;
                }

                return () =>
                {
                    var fields = new (int Tag, int Value)[tuple.Items.Count];
                    var reads = arithmetic.SelectMany(op => new[] { op.Left, op.Right }).Concat(lists.Select(l => l.Input))
                        .GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
                    var numbers = new HashSet<int>();
                    var at = location;
                    foreach (var (field, op, lhs, rhs) in arithmetic)
                    {
                        owner.EmitArithmeticLine(op.SourceLine, ref at);
                        owner.Op(GcBifTwo, LabelTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, reads.Keys.Max() + 1);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, op.Operator, 2));
                        Read(lhs);
                        Read(rhs);
                        numbers.Add(lhs);
                        numbers.Add(rhs);
                        owner.Operand(XRegisterTag, Assign(field));
                    }

                    EmitOwnedRecordHeap(fields.Length + 1 + lists.Count * 2, reads.Keys.Max() + 1);
                    foreach (var (field, source) in lists)
                    {
                        Release(source);
                        EmitFormatCons(
                            XRegisterTag,
                            source,
                            null,
                            0,
                            Assign(field)
                        );
                    }

                    foreach (var (field, atom) in tags)
                    {
                        fields[field] = (AtomTag, owner.Intern(atom.Name));
                    }

                    owner.EmitTagMatchTuple(0, fields);
                    owner.instructions.WriteByte(Return);

                    void Read(int register)
                    {
                        if (numbers.Contains(register))
                        {
                            owner.EmitTypedRegister(register, NumberTypeBits);
                        }
                        else
                        {
                            owner.Operand(XRegisterTag, register);
                        }

                        Release(register);
                    }

                    void Release(int register)
                    {
                        if (--reads[register] == 0)
                        {
                            reads.Remove(register);
                        }
                    }

                    int Assign(int field)
                    {
                        int result = 0;
                        while (reads.ContainsKey(result))
                        {
                            result++;
                        }

                        fields[field] = (XRegisterTag, result);
                        reads.Add(result, 1);

                        return result;
                    }
                };
            }
        }

        // Match the empty and exhausted rows before projecting the head.
        // Singleton tests belong to the selected arm. A failed tail test
        // must still reach the catch-all with the original head.
        private bool TryEmitCountedHeadSelection(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 4
                || function.Clauses.Count < 6 || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses[0] is not
                {
                    Patterns: [var nil, Erlang.Pattern.Literal { Value: Integer end }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Literal { Value: Atom result }
                }
                || !IsEmptyListPattern(nil) || !Independent(a, b)
                || function.Clauses[1] is not
                {
                    Patterns: [var empty, Erlang.Pattern.Variable count, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom shortTag }, Expr.Variable remaining] }] } early
                }
                || !IsEmptyListPattern(empty) || IsWildcard(count) || !Independent(count, c, d) || count.Name != remaining.Name
                || function.Clauses[2] is not
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Integer limit }, Erlang.Pattern.Variable e, Erlang.Pattern.Variable f],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom longTag }, Expr.Variable extra] }] } late
                }
                || !Independent(input, e, f) || IsWildcard(input) || input.Name != extra.Name
                || function.Clauses[^1] is not
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable ignored },
                        Erlang.Pattern.Variable position, Erlang.Pattern.Variable g, Erlang.Pattern.Variable h],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom badTag }, Expr.Tuple { Items: [Expr.Binary offset, Expr.Variable bad] }]
                        }]
                    } reject
                }
                || !Independent(
                    head,
                    ignored,
                    position,
                    g,
                    h
                ) || IsWildcard(head) || head.Name != bad.Name
                || !Step(offset, position) || !IsExit(early) || !IsExit(late) || !IsExit(reject))
            {
                return false;
            }

            var arms = new List<(Integer Key, Expr.Binary Step, Expr.Call Target, bool Singleton)>();
            foreach (var row in function.Clauses.Skip(3).SkipLast(1))
            {
                if (row.Patterns is not [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: var tail },
                    Erlang.Pattern.Variable n, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y]
                    || !DistinctBindings(n, x, y) || row.Body is not Expr.Call target || !HasOrdinaryClosedTryTarget(target)
                    || arms.Any(arm => arm.Key.Equals(key)))
                {
                    return false;
                }

                if (tail is Erlang.Pattern.Variable rest && DistinctBindings(
                    rest,
                    n,
                    x,
                    y
                )
                    && target.Arguments is [Expr.Variable next, Expr.Binary advance, Expr.Variable first, Expr.Variable second]
                    && next.Name == rest.Name && Step(advance, n) && first.Name == x.Name && second.Name == y.Name)
                {
                    arms.Add((key, advance, target, false));
                }
                else if (tail is null && target.Arguments is [Expr.Binary last, Expr.Variable left, Expr.Variable right]
                    && Step(last, n) && left.Name == x.Name && right.Name == y.Name)
                {
                    arms.Add((key, last, target, true));
                }
                else
                {
                    return false;
                }
            }

            // A successful subtraction in another argument refines a
            // forwarded variable before the call. The proof must hold on
            // every incoming edge, including back edges.
            bool numeric = HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                call.Arguments[1] is Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus }
                || call.Arguments[1] is Expr.Variable value && call.Arguments.Any(arg =>
                    arg is Expr.Binary { Operator: ErlangOperators.Minus, Right: Expr.Variable used } && value.Name == used.Name)
            );
            // A sibling length/1 proves properness only for the same
            // variable. A recursive cons arm preserves that proof by
            // passing the tail. Do not seed the proof from a back edge.
            bool measured = false;
            bool proper = owner.HasProperListEntryFact((function.Name, function.Arity), 0)
                || HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (_, call) =>
                {
                    if (arms.Any(arm => !arm.Singleton && ReferenceEquals(arm.Target, call)))
                    {
                        return true;
                    }

                    if (call.Arguments[0] is not Expr.Variable input
                        || !call.Arguments.Any(arg => arg is Expr.Call
                        {
                            Function: AutoImportNames.Length, Arguments: [Expr.Variable list]
                        } length && list.Name == input.Name && owner.ResolvesErlangBif(length)))
                    {
                        return false;
                    }

                    measured = true;

                    return true;
                }
                ) && measured;
            int tooShort = Label();
            int more = Label();
            int inspect = Label();
            NilTest(more);
            CountTest(end, tooShort);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);
            Mark(tooShort);
            EmitOwnedRecordHeap(3, 2);
            Exit(
                early,
                shortTag,
                1,
                location
            );
            Mark(more);
            CountTest(limit, inspect);
            EmitOwnedRecordHeap(3, 1);
            Exit(
                late,
                longTag,
                0,
                location
            );
            Mark(inspect);
            if (!proper)
            {
                owner.EmitNonemptyList(0, failure);
            }

            int scratch = function.Arity;
            owner.EmitListParts(
                0,
                XRegisterTag,
                scratch,
                XRegisterTag,
                0
            );
            var schedule = arms.OrderByDescending(arm => arm.Key.Value).Select(arm => (Arm: arm, Label: Label())).ToArray();
            int invalid = Label();
            EmitIntegerColumn(scratch, invalid, schedule.Select(item => (item.Arm.Key, item.Label)));

            foreach (var (arm, label) in schedule)
            {
                Mark(label);
                if (arm.Singleton)
                {
                    NilTest(invalid);
                }

                Advance(arm.Step, scratch, arm.Singleton ? 0 : 1);
                if (arm.Singleton)
                {
                    for (int i = 2; i < scratch; i++)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            i,
                            XRegisterTag,
                            i - 1
                        );
                    }
                }

                var signature = (arm.Target.Function, arm.Target.Arguments.Count);
                EmitTailLocal(owner.LocalCallTarget(signature.Function, signature.Count, entries[signature]), signature.Count, null);
            }

            Mark(invalid);
            var at = Advance(offset, scratch + 1, 0);
            EmitOwnedRecordHeap(6, scratch + 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, scratch));
            Exit(
                reject,
                badTag,
                0,
                at
            );

            return true;

            static bool Independent(params Erlang.Pattern.Variable[] vars) => DistinctBindings(vars.Where(v => !IsWildcard(v)).ToArray());

            static bool Step(Expr.Binary op, Erlang.Pattern.Variable input) => !IsWildcard(input)
                && op is { Operator: ErlangOperators.Minus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer amount } }
                && value.Name == input.Name && !amount.Value.IsZero;

            bool IsExit(Expr.Call call) => call is { Function: AutoImportNames.Exit, DynamicRemote: false } && owner.ResolvesErlangBif(call);

            void NilTest(int fail)
            {
                if (proper)
                {
                    owner.Op(IsNil, LabelTag, fail);
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                }
                else
                {
                    owner.EmitNilTest(XRegisterTag, 0, fail);
                }
            }

            void CountTest(Integer key, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                CountOperand();
                owner.LiteralOperand(key);
            }

            void CountOperand()
            {
                if (numeric)
                {
                    owner.EmitTypedRegister(1, NumberTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
            }

            BeamSourceLocation Advance(Expr.Binary op, int live, int target)
            {
                var previous = location;
                owner.EmitArithmeticLine(op.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, op.Operator, 2));
                CountOperand();
                owner.LiteralOperand(((Expr.Literal)op.Right).Value);
                owner.Operand(XRegisterTag, target);

                return previous;
            }

            void Exit(
                Expr.Call call,
                Atom tag,
                int value,
                BeamSourceLocation previous
            )
            {
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, value));
                owner.EmitCallLine(call, previous);
                owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
            }
        }

        private bool TryEmitLiteralHeadShift(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.List
                    { Items: [Erlang.Pattern.Literal literal], Tail: Erlang.Pattern.Variable oldTail }],
                    Body: Expr.List { Items: [Expr.Literal returned], Tail: Expr.Variable kept }
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.List
                    { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.Binary
                        {
                            Operator: ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight,
                            Left: Expr.Variable value, Right: Expr.Variable amount
                        } shift],
                        Tail: Expr.Variable rest
                    }
                }]
                || literal.Value is not Integer || !literal.Value.Equals(returned.Value) || IsWildcard(oldTail) || unused.Name == oldTail.Name
                || kept.Name != oldTail.Name || !DistinctBindings(count, head, tail)
                || count.Name != amount.Name || head.Name != value.Name || tail.Name != rest.Name)
            {
                return false;
            }

            int compute = Label();
            EmitProjectionTest(IsNonemptyList, 1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.Op(ExactEqualTest, LabelTag, compute);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(literal.Value);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(compute);
            var at = location;
            owner.EmitArithmeticLine(shift.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, shift.Operator, 2));
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(2, 4);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                3,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitConsCountdown(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable result, Erlang.Pattern.Literal { Value: Integer stop }, Erlang.Pattern.Variable unused],
                    Body: Expr.List { Items: [Expr.Variable final], Tail: null }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable element, Erlang.Pattern.Variable count,
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable first],
                        Tail: Expr.Call
                        {
                            Arguments: [Expr.Variable item, Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable cursor, Right: Expr.Literal { Value: Integer stride }
                            } step, Expr.Variable remaining]
                        } recur
                    }
                }]
                || !stop.Value.IsZero || !stride.Value.IsOne || result.Name != final.Name || IsWildcard(result)
                || unused.Name == result.Name || !DistinctBindings(
                    element,
                    count,
                    head,
                    tail
                )
                || first.Name != head.Name || item.Name != element.Name || cursor.Name != count.Name
                || remaining.Name != tail.Name || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name)
            {
                return false;
            }

            // A successful length/1 proves that the original list is
            // proper. Passing its tail to the next iteration preserves that
            // invariant. Open entries must keep the original bad argument.
            bool measured = HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
                ReferenceEquals(call, recur) || ReadMeasuredLoop(caller) is { } loop && ReferenceEquals(loop.Exit, call)
            );
            int nonzero = Label();
            int exhausted = measured ? Label() : failure;
            owner.Op(ExactEqualTest, LabelTag, nonzero);
            Cursor();
            owner.LiteralOperand(stop);
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(nonzero);
            EmitProjectionTest(IsNonemptyList, 2, exhausted);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            var at = location;
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, step.Operator, 2));
            Cursor();
            owner.LiteralOperand(stride);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            EmitBranchCall(recur, at);
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            if (measured)
            {
                Mark(exhausted);
                owner.EmitConstant(Nil.Value, 2);
                JumpTo(failure);
            }

            return true;

            void Cursor()
            {
                if (measured)
                {
                    owner.EmitTypedRegister(1, NumberTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
            }
        }

        private sealed record MeasuredLoop(
            Expr.Call Length,
            Expr.Binary Difference,
            Expr.Binary Test,
            Expr.Call Recur,
            Expr.Binary Advance,
            Expr.Call Exit,
            Expr.Binary? FinalAdvance
        );

        private MeasuredLoop? ReadMeasuredLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable offset,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable position, Erlang.Pattern.Variable accumulator],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable size,
                            Value: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable measured] } length
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable remaining,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable limit, Right: Expr.Variable current
                            } difference
                        },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Greater or ErlangOperators.GreaterOrEqual,
                                    Left: Expr.Variable distance, Right: Expr.Variable width
                                } test,
                                Body: var more
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var finish }]
                        }]
                    }
                }] || !DistinctBindings(
                    context,
                    offset,
                    head,
                    tail,
                    position,
                    accumulator,
                    size,
                    remaining
                )
                || !owner.ResolvesErlangBif(length) || measured.Name != head.Name || limit.Name != offset.Name
                || current.Name != position.Name || distance.Name != remaining.Name || width.Name != size.Name
                || more is not Expr.Call
                {
                    Arguments: [Expr.Variable state, Expr.Variable end, Expr.Variable rest, Expr.Binary advance,
                        Expr.List { Items: [Expr.Variable consumed], Tail: Expr.Variable previous }]
                } recur
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || state.Name != context.Name || end.Name != offset.Name || rest.Name != tail.Name
                || !Advances(advance) || consumed.Name != head.Name || previous.Name != accumulator.Name)
            {
                return null;
            }

            Expr.Call exit;
            Expr.Binary? finalAdvance = null;
            if (finish is Expr.List { Items: [Expr.Call direct], Tail: Expr.Variable endList }
                && endList.Name == accumulator.Name)
            {
                exit = direct;
            }
            else if (finish is Expr.Sequence
            {
                Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable temporary, Value: Expr.Call invoke },
                        Expr.Tuple
                {
                    Items: [Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable acc },
                            Expr.Variable pending, Expr.Binary total]
                }]
            }
                && DistinctBindings(
                    context,
                    offset,
                    head,
                    tail,
                    position,
                    accumulator,
                    size,
                    remaining,
                    temporary
                )
                && value.Name == temporary.Name && acc.Name == accumulator.Name
                && pending.Name == tail.Name && Advances(total))
            {
                exit = invoke;
                finalAdvance = total;
            }
            else
            {
                return null;
            }

            if (!TryResolveOrdinaryCallTarget(exit, out _)
                || exit.Arguments is not [Expr.Variable first, Expr.Variable count, Expr.Variable item]
                || first.Name != context.Name || count.Name != remaining.Name || item.Name != head.Name)
            {
                return null;
            }

            return new(
                length,
                difference,
                test,
                recur,
                advance,
                exit,
                finalAdvance
            );

            bool Advances(Expr.Binary expression) => expression is
            {
                Operator: ErlangOperators.Plus, Left: Expr.Variable a, Right: Expr.Variable b
            } && a.Name == position.Name && b.Name == size.Name;
        }

        // Solve the closed incoming edges together. A recursive edge
        // carries a position or adds a proven length. A projected position
        // is admissible only when every normal exit returns that sum.
        private bool HasMeasuredPosition(FunctionDefinition function) =>
            HasForwardedEntryFact(
                function,
                3,
                value => value is Expr.Literal { Value: Integer number } && number.Value.Sign >= 0,
                measured: true
            );

        private bool HasForwardedEntryFact(
            FunctionDefinition function,
            int argument,
            Func<Expr, bool> seed,
            bool measured = false
        )
        {
            var visited = new HashSet<(string Name, int Arity, int Index)>();
            bool seeded = false;

            return Visit(function, argument) && seeded;

            bool Visit(FunctionDefinition target, int index)
            {
                if (!visited.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                if (!CanEmitClosedTryTuple(target))
                {
                    return false;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (seed(call.Arguments[index]))
                    {
                        seeded = true;

                        return true;
                    }

                    if (measured && index == 3 && ReadMeasuredLoop(caller) is { } loop && ReferenceEquals(call, loop.Recur))
                    {
                        return true;
                    }

                    if (call.Arguments[index] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard
                        || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause)
                    {
                        return false;
                    }

                    for (int i = 0; i < clause.Patterns.Count; i++)
                    {
                        if (clause.Patterns[i] is Erlang.Pattern.Variable parameter && parameter.Name == input.Name)
                        {
                            return Visit(caller, i);
                        }
                    }

                    return measured && clause.Body is Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [_, _, Erlang.Pattern.Variable next] },
                            Value: Expr.Call producer
                        },
                                Expr.Call tail]
                    }
                        && ReferenceEquals(tail, call) && next.Name == input.Name
                        && HasOrdinaryClosedTryTarget(producer)
                        && localFunctions[(producer.Function, producer.Arguments.Count)] is { } source
                        && ReadMeasuredLoop(source) is { FinalAdvance: not null }
                        && Visit(source, 3);
                }
                );
            }
        }

        private bool TryEmitMeasuredLoop(FunctionDefinition function, int failure)
        {
            if (ReadMeasuredLoop(function) is not { } plan || !HasMeasuredPosition(function))
            {
                return false;
            }

            int stop = Label();
            EmitProjectionTest(IsNonemptyList, 2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            owner.EmitCallLine(plan.Length, location);
            var at = CallLocation(plan.Length, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Length.Function, 1));
            owner.Operand(XRegisterTag, 5);
            owner.Operand(XRegisterTag, 6);
            Arithmetic(plan.Difference, 7);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(3, IntegerTypeBits, 0);
            owner.Operand(XRegisterTag, 7);
            if (plan.Test.Operator == ErlangOperators.GreaterOrEqual)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, stop);
                owner.EmitTypedRegister(7, NumberTypeBits);
                owner.EmitTypedRegister(
                    6,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
            }
            else
            {
                owner.Op(IsLess, LabelTag, stop);
                owner.EmitTypedRegister(
                    6,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                owner.EmitTypedRegister(7, NumberTypeBits);
            }

            Arithmetic(plan.Advance, 7);
            owner.EmitTypedRegister(3, IntegerTypeBits, 0);
            owner.EmitTypedRegister(
                6,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 3);
            EmitOwnedRecordHeap(2, 6);
            EmitFormatCons(
                XRegisterTag,
                5,
                XRegisterTag,
                4,
                4
            );
            EmitTerminalCallTail(
                plan.Recur,
                null,
                false,
                0
            );

            // Only the stopping branch has an ordinary call. A returned
            // position also keeps the old position, length and tail alive.
            Mark(stop);
            bool grouped = plan.FinalAdvance is not null;
            int slots = grouped ? 4 : 1;
            EmitFrameAllocation(8, slots);
            if (grouped)
            {
                SaveOutgoingX(6, 0);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(3, 3);
            }
            else
            {
                SaveOutgoingX(4, 0);
            }

            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                7,
                XRegisterTag,
                1
            );
            at = EmitBranchCall(plan.Exit, at);
            if (plan.FinalAdvance is { } last)
            {
                Arithmetic(last, 1);
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    0,
                    registerTag: YRegisterTag
                );
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum,
                    YRegisterTag
                );
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(6, 2);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    2,
                    0
                );
                owner.EmitTagMatchTuple(
                    0,
                    (XRegisterTag, 0),
                    (YRegisterTag, 1),
                    (XRegisterTag, 1)
                );
            }
            else
            {
                EmitOwnedRecordHeap(2, 1);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0,
                    0
                );
            }

            owner.EmitFrameReturn(slots);

            return true;

            void Arithmetic(Expr.Binary operation, int live)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
            }
        }

        private sealed record IntervalPlan(
            Expr.Case Decision,
            Expr.Call Read,
            Atom Ok,
            Atom Error,
            Expr.Call Inspect,
            Atom Missing,
            Expr.Call Default,
            Integer Same,
            Integer Different,
            Expr.Call Search,
            Expr.Binary Offset,
            Expr.Call Continue
        );

        private IntervalPlan? ReadIntervalPlan(FunctionDefinition function)
        {
            if (function.Clauses is not [var a, var b,
                {
                    Guard: null,
                    Patterns: [Pattern.Variable input, Pattern.Tuple { Items: [Pattern.Variable start, Pattern.Variable from] },
                    Pattern.Tuple { Items: [Pattern.Variable end, Pattern.Variable to] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable data] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable buffer] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable codec, Value: Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [Expr.Variable source] } inspect,
                                        Clauses: [
                                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: Expr.Call { Arguments: [] } fallback },
                                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable same }]
                                    }
                                },
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable amount, Value: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable lower, Right: Expr.Variable upper },
                                            Body: Expr.Literal { Value: Integer equal }
                                        },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal { Value: Integer different } }]
                                    }
                                },
                                Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [
                                    Expr.Variable bytes, Expr.Literal, Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus,
                                            Left: Expr.Variable baseValue, Right: Expr.Variable delta
                                        } offset]
                                    } search,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom found }, Pattern.Variable payload] }],
                                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 7 } next
                                    },
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: Expr.Literal { Value: Nil } }]
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, var ignored] }],
                            Body: Expr.Literal { Value: Nil }
                        }]
                    } decision
                }]
                || !ReadPairNormalization(
                    a,
                    1,
                    function.Name,
                    out _
                ) || !ReadPairNormalization(
                    b,
                    2,
                    function.Name,
                    out _
                )
                || !DistinctBindings(
                    input,
                    start,
                    from,
                    end,
                    to,
                    buffer,
                    codec,
                    other,
                    amount,
                    payload
                )
                || !IsWildcard(ignored) || ok.Equals(error) || input.Name != data.Name || source.Name != buffer.Name
                || other.Name != same.Name || lower.Name != start.Name || upper.Name != end.Name
                || bytes.Name != buffer.Name || baseValue.Name != start.Name || delta.Name != amount.Name
                || !MatchesVariables(
                    next.Arguments,
                    payload,
                    codec,
                    start,
                    from,
                    end,
                    to,
                    amount
                )
                || equal.Value < int.MinValue || equal.Value > int.MaxValue || different.Value < int.MinValue || different.Value > int.MaxValue
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(inspect, out _)
                || !TryResolveOrdinaryCallTarget(fallback, out _) || !entries.ContainsKey((next.Function, 7))
                || !localFunctions.TryGetValue((search.Function, 3), out var scanner) || owner.IsDeclaredNative((search.Function, 3))
                || scanner.Clauses.Any(row => !(row.Body is Expr.Tuple { Items: [Expr.Literal pairTag, _] } && pairTag.Value.Equals(found)
                    || row.Body is Expr.Literal atom && atom.Value.Equals(absent)
                    || row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } recursive && recursive.Function == scanner.Name)))
            {
                return null;
            }

            return new(
                decision,
                read,
                ok,
                error,
                inspect,
                missing,
                fallback,
                equal,
                different,
                search,
                offset,
                next
            );
        }

        private static bool MatchesVariables(IReadOnlyList<Expr> arguments, params Pattern.Variable[] expected) =>
            arguments.Count == expected.Length && arguments.Select(expr => (expr as Expr.Variable)?.Name).SequenceEqual(expected.Select(v => v.Name));

        private bool ReadPairNormalization(
            Clause row,
            int index,
            string name,
            out Term constant
        )
        {
            constant = null!;
            if (!HasUnconditionalParameters(row) || row.Guard is not Expr.Call guard
                || !MatchesDispatchGuard(guard, IsInteger, ((Pattern.Variable)row.Patterns[index]).Name)
                || row.Body is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } call || call.Function != name
                || call.Arguments[index] is not Expr.Tuple { Items: [Expr.Variable value, var suffix] }
                || value.Name != ((Pattern.Variable)row.Patterns[index]).Name || !TryFoldSourceConstant(suffix, out constant))
            {
                return false;
            }

            return call.Arguments.Select((arg, i) => i == index
                || arg is Expr.Variable input && input.Name == ((Pattern.Variable)row.Patterns[i]).Name).All(valid => valid);
        }

        private bool TryEmitIntervalDispatch(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || ReadIntervalPlan(function) is not { } plan)
            {
                return false;
            }

            int pairBranch = 0;
            for (int i = 1; i <= 2; i++)
            {
                var clause = function.Clauses[i - 1];
                ReadPairNormalization(
                    clause,
                    i,
                    function.Name,
                    out var constant
                );
                int other = Label();
                owner.Op(IsInteger, LabelTag, other);
                owner.Operand(XRegisterTag, i);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2, i);
                owner.Operand(XRegisterTag, i);
                owner.LiteralOperand(constant);
                EmitPreparedTail((Expr.Call)clause.Body, location);
                Mark(other);
                pairBranch = other;
            }

            owner.frameEntryTupleReads.Add((pairBranch, 1, 1, 3));
            int success = Label();
            int retain = Label();
            int separate = Label();
            int join = Label();
            int empty = Label();
            int invalid = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                failure
            );
            owner.EmitTuplePart(1, 1, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                failure
            );
            EmitFrameAllocation(4, 7);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(3, 4);
            SaveOutgoingX(2, 5);
            SaveOutgoingX(1, 6);
            SaveRequestField(2, 1, 3);
            var at = EmitBranchCall(plan.Read, location);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                invalid
            );
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(
                1,
                invalid,
                new[] { (Key: plan.Ok, Target: success), (Key: plan.Error, Target: empty) }
                .OrderBy(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(success);
            SaveRequestField(0, 1, 2);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(plan.Inspect, at);
            SaveOutgoingX(0, 1);
            owner.EmitAtomTest(0, plan.Missing.Name, retain);
            EmitFrameInitialization(1, 2);
            EmitBranchCall(plan.Default, at);
            SaveOutgoingX(0, 1);
            Mark(retain);
            for (int i = 5; i <= 6; i++)
            {
                owner.Op(GetTupleElement, YRegisterTag, i);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(YRegisterTag, i);
            }

            owner.Op(ExactEqualTest, LabelTag, separate);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(YRegisterTag, 5);
            owner.EmitConstant(plan.Same, 0, YRegisterTag);
            JumpTo(join);
            Mark(separate);
            owner.EmitConstant(plan.Different, 0, YRegisterTag);
            Mark(join);
            var previous = location;
            owner.EmitArithmeticLine(plan.Offset.SourceLine, ref previous);
            EmitCheckedArithmetic(plan.Offset.Operator, 0);
            owner.Operand(YRegisterTag, 6);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                (long)System.Numerics.BigInteger.Min(plan.Same.Value, plan.Different.Value),
                (long)System.Numerics.BigInteger.Max(plan.Same.Value, plan.Different.Value),
                YRegisterTag
            );
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(((Expr.Literal)plan.Search.Arguments[1]).Value, 1);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(2, 3);
            EmitBranchCall(plan.Search, previous);
            owner.Op(IsTuple, LabelTag, empty);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 6);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 5);
            ReloadOutgoingY(4, 3);
            ReloadOutgoingY(5, 4);
            ReloadOutgoingY(6, 2);
            EmitTailLocal(owner.LocalCallTarget(plan.Continue.Function, 7, entries[(plan.Continue.Function, 7)]), 7, 7);
            Mark(empty);
            owner.EmitConstant(Nil.Value, 0);
            owner.EmitFrameReturn(7);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(plan.Decision));

            return true;
        }

        private sealed record NumericListPrefix(
            int[] Heads,
            int Tail,
            RegisterArithmeticPlan Arithmetic,
            EntryCall Invoke
        );

        private NumericListPrefix? ReadNumericListPrefix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Pattern.List { Items: var heads, Tail: Pattern.Variable tail }],
                        Body: Expr.Sequence { Items: var body }
                    }
                ]
                || heads.Count < 2 || heads.Count + 1 >= FirstReservedXRegister
                || tail.Name == VariableScopeNames.Wildcard || body.Count != heads.Count + 1
                || body[^1] is not Expr.Tuple { Items: [Expr.Call invoke, Expr.Variable residual] }
                || residual.Name != tail.Name || invoke.Arguments.Count != heads.Count)
            {
                return null;
            }

            // X0 must retain the original argument through every rejecting
            // is_nonempty_list. The final extraction can retire that input.
            const int tailRegister = 2;
            var registers = new int[heads.Count];
            var sources = new Dictionary<string, int>(StringComparer.Ordinal) { [tail.Name] = tailRegister };
            for (int index = 0; index < heads.Count; index++)
            {
                registers[index] = index == heads.Count - 1 ? 0 : index == 0 ? 1 : index + 2;
                if (heads[index] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } head
                    || !sources.TryAdd(head.Name, registers[index]))
                {
                    return null;
                }
            }

            var expressions = new List<Expr>();
            var names = new HashSet<string>(sources.Keys, StringComparer.Ordinal);
            var outputs = new string[heads.Count];
            for (int index = 0; index < heads.Count; index++)
            {
                if (body[index] is not Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Value: Expr.Binary { Left: Expr.Variable input, Right: Expr.Literal { Value: Integer } } arithmetic
                    }
                    || !names.Add(binding.Name) || !sources.TryGetValue(input.Name, out int register)
                    || register != registers[index] || invoke.Arguments[index] is not Expr.Variable argument
                    || argument.Name != binding.Name)
                {
                    return null;
                }

                expressions.Add(arithmetic);
                outputs[index] = binding.Name;
            }

            // Include the returned tail in the live set of every GC BIF.
            expressions.Add(residual);
            if (PlanRegisterArithmetic(
                expressions,
                sources,
                sources.Count,
                tail: false
            ) is not { } plan || plan.Steps.Count != heads.Count || plan.Outputs[^1].Register != tailRegister)
            {
                return null;
            }

            var arguments = Enumerable.Repeat(VariableScopeNames.Wildcard, sources.Count).ToArray();
            for (int index = 0; index < outputs.Length; index++)
            {
                arguments[plan.Outputs[index].Register] = outputs[index];
            }

            if (ReadEntryCall(invoke, arguments) is not { } call || call.Module == ErlangModuleNames.Module)
            {
                return null;
            }

            return new NumericListPrefix(
                registers,
                tailRegister,
                plan,
                call
            );
        }

        private bool TryEmitNumericListPrefix(FunctionDefinition function, int failure)
        {
            if (ReadNumericListPrefix(function) is not { } prefix)
            {
                return false;
            }

            int source = 0;
            foreach (int head in prefix.Heads)
            {
                owner.EmitNonemptyList(source, failure);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    prefix.Tail
                );
                source = prefix.Tail;
            }

            var previous = EmitRegisterArithmetic(prefix.Arithmetic, location);
            int live = prefix.Arithmetic.Outputs.Max(output => output.Register) + 1;
            EmitFrameAllocation(live, 1);
            owner.MoveRegister(
                XRegisterTag,
                prefix.Tail,
                YRegisterTag,
                0
            );
            EmitEntryCall(prefix.Invoke, previous);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitArithmeticListEntry(FunctionDefinition function, int functionInfo)
        {
            int input = ReadNilBeforeConsInput(function.Clauses, out var ordered);
            if (input < 0 && function.Clauses.Count == 2)
            {
                input = ReadNilBeforeConsInput(function.Clauses.Reverse().ToArray(), out ordered);
            }

            if (input < 0 || function.Arity + 1 >= FirstReservedXRegister
                || ordered is not
                [
                { Guard: null, Body: Expr.Call tail } cons,
                { Guard: null, Body: Expr.Tuple tuple } empty
                ]
                || cons.Patterns[input] is not Pattern.List
                {
                    Items: [Pattern.Variable head],
                    Tail: Pattern.Variable rest
                }
                || tail.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(tail, out string? module))
            {
                return false;
            }

            var consInputs = ReadArithmeticListInputs(cons, input);
            var emptyInputs = ReadArithmeticListInputs(empty, input);
            if (consInputs is null || emptyInputs is null)
            {
                return false;
            }

            if (head.Name != VariableScopeNames.Wildcard && !consInputs.TryAdd(head.Name, function.Arity)
                || rest.Name != VariableScopeNames.Wildcard && !consInputs.TryAdd(rest.Name, input))
            {
                return false;
            }

            var consPlan = PlanRegisterArithmetic(
                tail.Arguments,
                consInputs,
                function.Arity + 1,
                tail: true
            );
            var emptyPlan = PlanRegisterArithmetic(
                tuple.Items,
                emptyInputs,
                function.Arity,
                tail: false
            );
            if (consPlan is null || emptyPlan is null || consPlan.Steps.Count + emptyPlan.Steps.Count == 0)
            {
                return false;
            }

            var arguments = ReadLocalArgumentFacts(function, listArithmetic: true);
            PairFacts listFacts = arguments?[input] ?? PairFacts.Unknown;
            if (arguments is not null)
            {
                var consFacts = new Dictionary<int, PairFacts>();
                var emptyFacts = new Dictionary<int, PairFacts>();
                for (int register = 0; register < arguments.Length; register++)
                {
                    if (register != input && (arguments[register] & PairFacts.Integer) != 0)
                    {
                        consFacts.Add(register, arguments[register]);
                        emptyFacts.Add(register, arguments[register]);
                    }
                }

                if ((listFacts & PairFacts.BitList) == PairFacts.BitList)
                {
                    consFacts.Add(function.Arity, PairFacts.BitValue);
                }

                if (consFacts.Count != 0)
                {
                    consPlan = PlanRegisterArithmetic(
                        tail.Arguments,
                        consInputs,
                        function.Arity + 1,
                        tail: true,
                        consFacts
                    )!;
                }

                if (emptyFacts.Count != 0)
                {
                    emptyPlan = PlanRegisterArithmetic(
                        tuple.Items,
                        emptyInputs,
                        function.Arity,
                        tail: false,
                        emptyFacts
                    )!;
                }
            }

            int fallback = Label();
            owner.EmitNonemptyList(input, fallback);
            bool readsHead = consPlan.Reads(function.Arity);
            bool readsTail = consPlan.Reads(input);
            if (readsHead && readsTail)
            {
                owner.Op(GetList, XRegisterTag, input);
                owner.Operand(XRegisterTag, function.Arity);
                owner.Operand(XRegisterTag, input);
            }
            else if (readsHead || readsTail)
            {
                owner.Op(readsHead ? GetHead : GetTail, XRegisterTag, input);
                owner.Operand(XRegisterTag, readsHead ? function.Arity : input);
            }

            var previous = EmitRegisterArithmetic(consPlan, location);
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            for (int argument = 0; argument < consPlan.Outputs.Count; argument++)
            {
                var operand = consPlan.Outputs[argument];
                if (operand.Constant is { } value)
                {
                    constants.Add((argument, value));
                }
                else if (operand.Register != argument)
                {
                    moves.Add((argument, operand.Register));
                }
            }

            owner.EmitOrderedTailMoves(moves, constants);
            EmitRegisterTailTarget(tail with { Module = module }, tail.Arguments.Count, previous);

            Mark(fallback);
            if ((listFacts & PairFacts.ProperList) == 0 && !HasProperListEntry(function, input))
            {
                owner.EmitNilTest(XRegisterTag, input, functionInfo);
            }

            EmitRegisterArithmetic(emptyPlan, owner.lastEmittedLine);
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            int live = emptyPlan.Outputs.Select(operand => operand.Register).DefaultIfEmpty(-1).Max() + 1;
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            foreach (var operand in emptyPlan.Outputs)
            {
                EmitRegisterArithmeticOperand(operand);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private static Dictionary<string, int>? ReadArithmeticListInputs(Clause clause, int list)
        {
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int register = 0; register < clause.Patterns.Count; register++)
            {
                if (register == list)
                {
                    continue;
                }

                if (clause.Patterns[register] is not Pattern.Variable variable
                    || variable.Name != VariableScopeNames.Wildcard && !inputs.TryAdd(variable.Name, register))
                {
                    return null;
                }
            }

            return inputs;
        }

        private sealed record RegisterArithmeticOperand(
            int Register,
            Term? Constant = null,
            int Type = 0,
            bool Bit = false,
            int RegisterTag = XRegisterTag
        );

        private sealed record RegisterArithmeticStep(
            Expr.Binary Expression,
            RegisterArithmeticOperand Left,
            RegisterArithmeticOperand Right,
            int Live,
            int Destination
        );

        private sealed record RegisterArithmeticPlan(
            IReadOnlyList<RegisterArithmeticStep> Steps,
            IReadOnlyList<RegisterArithmeticOperand> Outputs,
            IReadOnlySet<int> ReadInputs
        )
        {
            internal bool Reads(int register) => ReadInputs.Contains(register);
        }

        private static RegisterArithmeticPlan? PlanRegisterArithmetic(
            IReadOnlyList<Expr> expressions,
            IReadOnlyDictionary<string, int> inputs,
            int firstResult,
            bool tail,
            IReadOnlyDictionary<int, PairFacts>? inputFacts = null,
            IReadOnlyDictionary<int, int>? stackInputs = null,
            bool reuseLowestAvailable = false
        )
        {
            var operations = new List<(Expr.Binary Expression, RegisterArithmeticOperand Left,
                RegisterArithmeticOperand Right, int Preferred)>();
            var outputs = new List<RegisterArithmeticOperand>();
            for (int index = 0; index < expressions.Count; index++)
            {
                if (Read(expressions[index], tail ? index : 0) is not { } value)
                {
                    return null;
                }

                outputs.Add(value);
            }

            var uses = operations.SelectMany(operation => new[] { operation.Left, operation.Right })
                .Concat(outputs).Where(operand => operand.Constant is null)
                .GroupBy(operand => operand.Register).ToDictionary(group => group.Key, group => group.Count());
            var registers = uses.Keys.Where(value => value < firstResult).ToDictionary(value => value);
            var readInputs = registers.Keys.ToHashSet();
            var types = new Dictionary<int, int>();
            if (inputFacts is not null)
            {
                foreach (var (register, facts) in inputFacts)
                {
                    if ((facts & PairFacts.Integer) != 0)
                    {
                        types.Add(register, IntegerTypeBits);
                    }
                }
            }
            var steps = new List<RegisterArithmeticStep>();
            for (int index = 0; index < operations.Count; index++)
            {
                var (expression, left, right, preferred) = operations[index];
                int live = (stackInputs is null ? registers.Values : registers
                    .Where(pair => !stackInputs.ContainsKey(pair.Key)).Select(pair => pair.Value)).DefaultIfEmpty(-1).Max() + 1;
                var lhs = Resolve(left);
                var rhs = Resolve(right);
                Consume(left);
                Consume(right);
                int destination = preferred >= 0 && preferred <= live && IsAvailable(preferred)
                    ? preferred
                    : reuseLowestAvailable ? -1 : new[] { lhs, rhs }.Where(value => value.RegisterTag == XRegisterTag && value.Register >= 0)
                        .Select(value => value.Register).Where(IsAvailable)
                        .DefaultIfEmpty(-1).Min();
                if (destination < 0)
                {
                    destination = Enumerable.Range(0, live + 1).First(IsAvailable);
                }

                if (destination >= FirstReservedXRegister)
                {
                    return null;
                }

                int result = firstResult + index;
                registers.Add(result, destination);
                bool integer = IsIntegerRegisterArithmetic(expression.Operator);
                Refine(left, integer);
                Refine(right, integer);
                types.Add(
                    result,
                    integer || expression.Operator != ErlangOperators.Divide
                    && IsIntegerOperand(lhs) && IsIntegerOperand(rhs) ? IntegerTypeBits : NumberTypeBits
                );
                steps.Add(new(
                    expression,
                    lhs,
                    rhs,
                    live,
                    destination
                ));
            }

            return new(steps, outputs.Select(Resolve).ToArray(), readInputs);

            RegisterArithmeticOperand? Read(Expr expression, int preferred)
            {
                if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    return new(-1, constant);
                }

                if (expression is Expr.Variable variable && inputs.TryGetValue(variable.Name, out int register))
                {
                    return new(register);
                }

                if (expression is Expr.Binary binary && IsRegisterArithmeticOperator(binary.Operator)
                    && Read(binary.Left, -1) is { } left && Read(binary.Right, -1) is { } right)
                {
                    int result = firstResult + operations.Count;
                    operations.Add((binary, left, right, preferred));

                    return new(result);
                }

                return null;
            }

            RegisterArithmeticOperand Resolve(RegisterArithmeticOperand value) =>
                value.Constant is null
                    ? value with
                    {
                        Register = stackInputs?.GetValueOrDefault(value.Register, -1) is int slot && slot >= 0
                            ? slot : registers[value.Register],
                        RegisterTag = stackInputs?.ContainsKey(value.Register) == true ? YRegisterTag : XRegisterTag,
                        Type = types.GetValueOrDefault(value.Register),
                        Bit = ((inputFacts?.GetValueOrDefault(value.Register) ?? PairFacts.Unknown) & PairFacts.BitValue)
                            == PairFacts.BitValue
                    }
                    : value;

            void Refine(RegisterArithmeticOperand value, bool integer)
            {
                if (value.Constant is null && (integer || !types.ContainsKey(value.Register)))
                {
                    types[value.Register] = integer ? IntegerTypeBits : NumberTypeBits;
                }
            }

            static bool IsIntegerOperand(RegisterArithmeticOperand value) =>
                value.Constant is Integer || value.Type == IntegerTypeBits;

            bool IsAvailable(int register) => stackInputs is null ? !registers.ContainsValue(register)
                : !registers.Any(pair => pair.Value == register && !stackInputs.ContainsKey(pair.Key));

            void Consume(RegisterArithmeticOperand value)
            {
                if (value.Constant is null && --uses[value.Register] == 0)
                {
                    registers.Remove(value.Register);
                }
            }
        }

        internal static bool IsRegisterArithmeticOperator(string name) =>
            name is ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply or ErlangOperators.Divide
                or ErlangOperators.IntegerDivide or ErlangOperators.Remainder or ErlangOperators.BitwiseAnd
                or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.ShiftLeft
                or ErlangOperators.ShiftRight;

        private static bool IsIntegerRegisterArithmetic(string name) =>
            name is ErlangOperators.IntegerDivide or ErlangOperators.Remainder or ErlangOperators.BitwiseAnd
                or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.ShiftLeft
                or ErlangOperators.ShiftRight;

        private BeamSourceLocation EmitRegisterArithmetic(RegisterArithmeticPlan plan, BeamSourceLocation previous)
        {
            foreach (var step in plan.Steps)
            {
                owner.EmitArithmeticLine(step.Expression.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, step.Live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, step.Expression.Operator, 2));
                EmitRegisterArithmeticOperand(step.Left, typed: true);
                EmitRegisterArithmeticOperand(step.Right, typed: true);
                owner.Operand(XRegisterTag, step.Destination);
            }

            return previous;
        }

        private void EmitRegisterArithmeticOperand(RegisterArithmeticOperand operand, bool typed = false)
        {
            if (operand.Constant is { } constant)
            {
                owner.LiteralOperand(constant);
            }
            else if (typed && operand.Type != 0)
            {
                owner.EmitTypedRegister(
                    operand.Register,
                    operand.Type,
                    lower: operand.Bit ? 0 : null,
                    upper: operand.Bit ? 1 : null,
                    registerTag: operand.RegisterTag
                );
            }
            else
            {
                owner.Operand(operand.RegisterTag, operand.Register);
            }
        }
    }
}
