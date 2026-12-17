using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private bool TryEmitBoundedCallResults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity != 1
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null })
            {
                return false;
            }

            return TryEmitShiftedCall(function) || TryEmitThresholdResult(function);
        }

        // Lifetime of the input ends at the first arithmetic BIF. Allocate
        // only on its normal edge and use the result directly as argument 0.
        private bool TryEmitShiftedCall(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }])
            {
                return false;
            }

            var after = body as Expr.Binary;
            var tail = body as Expr.Call;
            if (after is not { Operator: ErlangOperators.Minus or ErlangOperators.Plus, Right: Expr.Literal { Value: Integer } }
                && (tail is not { Arguments.Count: 1 } || !TryResolveOrdinaryCallTarget(tail, out _)))
            {
                return false;
            }

            if ((after?.Left ?? tail!.Arguments[0]) is not Expr.Call
                {
                    Arguments: [Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable read, Right: Expr.Literal { Value: Integer amount }
                    } offset]
                } call
                || read.Name != input.Name || IsWildcard(input) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            var at = location;
            owner.EmitArithmeticLine(offset.SourceLine, ref at);
            EmitCheckedArithmetic(offset.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 0);
            at = EmitBranchCall(call, at);
            if (tail is not null)
            {
                EmitBranchTail(tail, 0, at);

                return true;
            }

            owner.EmitArithmeticLine(after!.SourceLine, ref at);
            EmitCheckedArithmetic(after.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(((Expr.Literal)after.Right).Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitThresholdResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Literal seed] } call, Clauses: var rows }
                }]
                || IsWildcard(input) || rows.Count < 3 || !TryResolveOrdinaryCallTarget(call, out _)
                || rows[^1] is not { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal last })
            {
                return false;
            }

            var tests = new List<(Integer Limit, Term Value, Expr.Call? Body)>();
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Pattern.Variable key], Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual,
                            Left: Expr.Variable read, Right: Expr.Literal { Value: Integer limit }
                        }
                    }
                    || !DistinctBindings(key, input) || read.Name != key.Name
                    || tests.Count != 0 && limit.Value <= tests[^1].Limit.Value)
                {
                    return false;
                }

                if (row.Body is Expr.Literal literal)
                {
                    tests.Add((limit, literal.Value, null));
                }
                else if (row.Body is Expr.Tuple { Items: [Expr.Literal tag, Expr.Call { Arguments: [Expr.Variable arg] } mapped] }
                    && arg.Name == input.Name && TryResolveOrdinaryCallTarget(mapped, out _))
                {
                    tests.Add((limit, tag.Value, mapped));
                }
                else
                {
                    return false;
                }
            }

            if (tests.All(test => test.Body is null))
            {
                return false;
            }

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(seed.Value, 0);
            var at = EmitBranchCall(call, location);
            Integer? lower = null;
            foreach (var (limit, value, mapped) in tests)
            {
                int next = Label();
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                owner.LiteralOperand(limit);
                if (lower is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.EmitTypedRegister(0, AnyTypeBits, lower: TermOrderLowerBound(lower));
                }

                if (mapped is null)
                {
                    owner.EmitConstant(value, 0);
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 0);
                    EmitBranchCall(mapped, at);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(value);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(0);
                }

                Mark(next);
                lower = limit;
            }

            owner.EmitConstant(last.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitPairedListResults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitListPredicateSet(function) || TryEmitThresholdRecursion(function),
                2 => TryEmitTypedPairAlternatives(function) || TryEmitPairListForward(function),
                _ => false
            };
        }

        private bool PreservesPairContext(Expr.Call call, HashSet<(string, int)> active)
        {
            var key = (call.Function, call.Arguments.Count);
            if (call.Module is not null || call.DynamicRemote || call.Arguments.Count != 2 || owner.IsDeclaredNative(key)
                || !localFunctions.TryGetValue(key, out var function))
            {
                return false;
            }
            if (!active.Add(key))
            {
                return true;
            }
            bool proven = function.Clauses.All(clause => clause.Patterns[1] is Pattern.Variable state
                && !IsWildcard(state) && Carries(clause.Body, state.Name));
            active.Remove(key);

            return proven;

            bool Carries(Expr body, string state) => body switch
            {
                Expr.Tuple { Items: [Expr.Variable returned, _] } => returned.Name == state,
                Expr.Sequence { Items: [.., var last] } => Carries(last, state),
                Expr.Case choice => choice.Clauses.All(arm => Carries(arm.Body, state)),
                Expr.If choice => choice.Clauses.All(arm => Carries(arm.Body, state)),
                Expr.Call { Arguments: [_, Expr.Variable forwarded] } target =>
                    forwarded.Name == state && PreservesPairContext(target, active),
                _ => false
            };
        }

        private static long? ReadIntegerFloor(Expr? guard, string name)
        {
            if (guard is not Expr.Binary { Left: Expr.Variable input } test || input.Name != name
                || !ReadBound(test.Right, out long value))
            {
                return null;
            }

            return test.Operator switch
            {
                ErlangOperators.GreaterOrEqual => value,
                ErlangOperators.Greater when value < long.MaxValue => value + 1,
                _ => null
            };
        }

        private void EmitBoundedBinary(
            Expr.Binary operation,
            int tag,
            int source,
            int result,
            int live,
            long lower,
            long? upper,
            ref BeamSourceLocation previous
        )
        {
            owner.EmitArithmeticLine(operation.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
            owner.EmitTypedRegister(
                source,
                IntegerTypeBits,
                lower,
                upper,
                tag
            );
            owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
            owner.Operand(XRegisterTag, result);
        }

        private bool TryEmitThresholdRecursion(FunctionDefinition function)
        {
            if (function.Clauses.Count < 2 || function.Clauses[^1] is not { Guard: null, Patterns: [Pattern.Variable { }] } fallback
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var other))
            {
                return false;
            }

            var steps = new List<(long Floor, Term Head, Expr.Call Call, Expr.Binary? Change)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Patterns: [Pattern.Variable parameter], Body: Expr.List
                        {
                            Items: [var head], Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var next] } call
                        }
                    } || IsWildcard(parameter) || ReadIntegerFloor(clause.Guard, parameter.Name) is not long floor || floor < 0
                    || !AttributeLiteral.TryNormalizeConstant(head, out var literal)
                    || steps.Count > 0 && steps[^1].Floor <= floor || !entries.ContainsKey((call.Function, 1)))
                {
                    return false;
                }
                if (next is Expr.Variable argument && argument.Name == parameter.Name && floor == 0)
                {
                    steps.Add((floor, literal, call, null));
                }
                else if (next is Expr.Binary
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer amount }
                } decrement && current.Name == parameter.Name && amount.Value > 0 && amount.Value <= floor)
                {
                    steps.Add((floor, literal, call, decrement));
                }
                else
                {
                    return false;
                }
            }
            if (ReadForwardedNaturalLowerBound(function, 0, projected: true) is null)
            {
                return false;
            }

            long? upper = null;
            foreach (var (floor, head, call, change) in steps)
            {
                int fail = floor == 0 ? -1 : Label();
                if (floor != 0)
                {
                    owner.Op(IsGreaterOrEqual, LabelTag, fail);
                    owner.EmitTypedRegister(0, IntegerTypeBits, upper: upper);
                    owner.LiteralOperand(new Integer(floor));
                }
                var previous = location;
                if (change is not null && upper is null)
                {
                    EmitBoundedBinary(
                        change,
                        XRegisterTag,
                        0,
                        0,
                        1,
                        floor,
                        upper,
                        ref previous
                    );
                }
                EmitFrameAllocation(1, 0);
                if (change is not null && upper is not null)
                {
                    EmitBoundedBinary(
                        change,
                        XRegisterTag,
                        0,
                        0,
                        1,
                        floor,
                        upper,
                        ref previous
                    );
                }
                EmitEntryCall(new EntryCall(
                    call,
                    null,
                    [],
                    []
                ), previous);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                ReturnCons(() => owner.LiteralOperand(head), 0);
                if (floor == 0)
                {
                    return true;
                }
                Mark(fail);
                upper = floor - 1;
            }
            owner.EmitConstant(other, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitListPredicateSet(FunctionDefinition function)
        {
            if (function.Clauses.Count < 5 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable { }], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                } || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                } || !IsEmptyListPattern(empty) || function.Clauses[^3] is not
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable a, Right: Expr.Literal { Value: Integer min } },
                        Right: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable b, Right: Expr.Literal { Value: Integer max } }
                    }, Body: Expr.Call recur
                } || !DistinctBindings(head, tail) || a.Name != head.Name || b.Name != head.Name || !Next(recur, tail))
            {
                return false;
            }

            var keys = new List<Integer>();
            foreach (var clause in function.Clauses.SkipLast(3))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List { Items: [Pattern.Literal { Value: Integer value }], Tail: Pattern.Variable rest }
                ], Body: Expr.Call next
                    } || !Next(next, rest) || keys.Contains(value))
                {
                    return false;
                }
                keys.Add(value);
            }

            int range = Label();
            int accept = Label();
            int reject = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.Operand(LabelTag, range);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, keys.Count * 2);
            foreach (var key in keys.OrderBy(key => key.Value))
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, accept);
            }
            Mark(range);
            owner.Op(IsLess, LabelTag, reject);
            owner.LiteralOperand(min);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsLess, LabelTag, reject);
            // A strict comparison also permits floats between adjacent
            // integers. Keep the inclusive lower bound without rounding up.
            owner.EmitTypedRegister(1, AnyTypeBits, lower: TermOrderLowerBound(min));
            owner.LiteralOperand(max);
            Mark(accept);
            EmitRegisterTailTarget(recur, 1);
            Mark(reject);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.instructions.WriteByte(Return);
            Mark(done);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool Next(Expr.Call call, Pattern.Variable rest) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input] }
                && call.Function == function.Name && !IsWildcard(rest) && input.Name == rest.Name;
        }

        private bool HasBooleanExit(Expr expression, HashSet<(string, int)> active)
        {
            if (expression is Expr.Sequence { Items.Count: > 0 } sequence)
            {
                return HasBooleanExit(sequence.Items[^1], active);
            }

            // Short circuiting returns a boolean only on the skipped
            // path. Every evaluated right hand side must prove its exits.
            if (expression is Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } logical)
            {
                return HasBooleanExit(logical.Right, active);
            }

            if (IsBooleanResult(expression) || HasProvenBooleanResult(expression))
            {
                return true;
            }
            if (expression is Expr.Case choice)
            {
                return choice.Clauses.All(clause => HasBooleanExit(clause.Body, active));
            }
            if (expression is not Expr.Call { Module: null, DynamicRemote: false } call)
            {
                return false;
            }

            var key = (call.Function, call.Arguments.Count);
            if (!localFunctions.TryGetValue(key, out var function) || owner.IsDeclaredNative(key))
            {
                return false;
            }
            if (!active.Add(key))
            {
                return true;
            }
            bool proven = function.Clauses.All(clause => HasBooleanExit(clause.Body, active));
            active.Remove(key);

            return proven;
        }

        private void ReturnContextPair(int slot, int size)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, slot);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(size);
        }

        private void ReturnConstantPair(Term value)
        {
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(value);
            owner.instructions.WriteByte(Return);
        }

        private bool TryEmitTypedPairAlternatives(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Pattern.Variable seed],
                    Body: Expr.Tuple { Items: [Expr.Variable result, var empty] }
                },
                { Guard: Expr.Call isList, Patterns: [Pattern.Variable list, Pattern.Variable first] } lists,
                { Guard: Expr.Call isTuple, Patterns: [Pattern.Variable tuple, Pattern.Variable second] } tuples,
                {
                    Guard: null, Patterns: [Pattern.Variable value, Pattern.Variable state],
                    Body: Expr.Tuple { Items: [Expr.Variable carry, Expr.Call { Arguments: [Expr.Variable other] } final] }
                }
            ] || !IsEmptyListPattern(nil) || IsWildcard(seed) || result.Name != seed.Name
                || !AttributeLiteral.TryNormalizeConstant(empty, out var initial) || !DistinctBindings(list, first)
                || !DistinctBindings(tuple, second) || !DistinctBindings(value, state) || carry.Name != state.Name
                || other.Name != value.Name || !IsTypeCheck(isList, AutoImportNames.IsList, list.Name)
                || !IsTypeCheck(isTuple, AutoImportNames.IsTuple, tuple.Name)
                || !TryResolveOrdinaryCallTarget(final, out var module))
            {
                return false;
            }

            var labels = new RewriteLabels(owner.nextLabel);
            int checkList = labels.Reserve();
            if (ReadChoice(
                lists.Body,
                list,
                first,
                true
            ) is not { } onList)
            {
                return false;
            }
            int checkTuple = labels.Reserve();
            if (ReadChoice(
                tuples.Body,
                tuple,
                second,
                true
            ) is not { } onTuple)
            {
                return false;
            }
            int fallback = labels.Reserve();
            owner.nextLabel = labels.Next;
            owner.EmitNilTest(XRegisterTag, 0, checkList);
            ReturnConstantPair(initial);
            Mark(checkList);
            owner.EmitNonemptyList(0, checkTuple);
            onList(location);
            Mark(checkTuple);
            owner.Op(IsTuple, LabelTag, fallback);
            owner.EmitTypedRegister(0, AnyTypeBits & ~ProperListTypeBits);
            onTuple(location);
            Mark(fallback);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                final,
                module,
                [],
                []
            ));
            EmitOwnedRecordHeap(3, 1);
            ReturnContextPair(0, 1);

            return true;

            Action<BeamSourceLocation>? ReadChoice(
                Expr body,
                Pattern.Variable input,
                Pattern.Variable context,
                bool acquire
            )
            {
                if (body is Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable variable] } test, Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var yes },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var no }
                ]
                    } && variable.Name == input.Name && TryResolveOrdinaryCallTarget(test, out var target) && HasBooleanExit(test, []))
                {
                    if (ReadChoice(
                        yes,
                        input,
                        context,
                        false
                    ) is not { } accept)
                    {
                        return null;
                    }
                    int reject = labels.Reserve();
                    if (ReadChoice(
                        no,
                        input,
                        context,
                        false
                    ) is not { } retry)
                    {
                        return null;
                    }

                    return previous =>
                    {
                        if (acquire)
                        {
                            EmitFrameAllocation(2, 2);
                            owner.MoveRegister(
                                XRegisterTag,
                                1,
                                YRegisterTag,
                                0
                            );
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                YRegisterTag,
                                1
                            );
                        }
                        else
                        {
                            owner.MoveToX0(YRegisterTag, 1);
                        }
                        EmitEntryCall(new EntryCall(
                            test,
                            target,
                            [],
                            []
                        ), previous);
                        var next = CallLocation(test, previous);
                        owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
                        accept(next);
                        Mark(reject);
                        retry(next);
                    };
                }
                if (acquire)
                {
                    return null;
                }
                if (body is Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } recurse
                    && x.Name == input.Name && y.Name == context.Name && TryResolveOrdinaryCallTarget(recurse, out var tail))
                {
                    return previous =>
                    {
                        owner.EmitOrderedTailMoves([], [], [(0, 1), (1, 0)]);
                        EmitPreparedFrameTail(new EntryCall(
                            recurse,
                            tail,
                            [],
                            []
                        ), previous, 2);
                    };
                }
                if (body is not Expr.Tuple { Items: [Expr.Variable saved, Expr.Call { Arguments: [Expr.Variable current] } convert] }
                    || saved.Name != context.Name || current.Name != input.Name || !TryResolveOrdinaryCallTarget(convert, out var transform))
                {
                    return null;
                }

                return previous =>
                {
                    owner.MoveToX0(YRegisterTag, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 1);
                    EmitEntryCall(new EntryCall(
                        convert,
                        transform,
                        [],
                        []
                    ), previous);
                    EmitOwnedRecordHeap(3, 1);
                    ReturnContextPair(0, 1);
                };
            }
        }

        private bool HasGuardedPairInput(FunctionDefinition function, string type)
        {
            return HasOnlyLocalCalls(
                function,
                2,
                (caller, invocation) =>
            {
                if (invocation.Arguments[0] is not Expr.Variable argument)
                {
                    return false;
                }
                bool excludedNil = false;
                foreach (var clause in caller.Clauses)
                {
                    if (HasUnshadowedInvocation(clause, invocation))
                    {
                        return clause.Patterns[0] is Pattern.Variable parameter && parameter.Name == argument.Name
                            && clause.Guard is Expr.Call guard && IsTypeCheck(guard, type, argument.Name)
                            && (type != AutoImportNames.IsList || excludedNil);
                    }
                    if (clause is { Guard: null, Patterns: [var empty, Pattern.Variable { }] }
                        && IsEmptyListPattern(empty) && caller.Arity == 2
                        && clause.Patterns[0] is not Erlang.Pattern.Variable)
                    {
                        excludedNil = true;
                    }
                }

                return false;
            }
            );
        }

        private bool HasConvertedListInput(FunctionDefinition function)
        {
            bool seeded = false;
            bool all = HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (call.Arguments[0] is Expr.Call direct && IsConversion(direct))
                {
                    seeded = true;

                    return true;
                }
                if (call.Arguments[0] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }
                var clause = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, call));
                if (clause is null)
                {
                    return false;
                }
                if (caller.Name == function.Name && caller.Arity == 2
                    && clause.Patterns[0] is Pattern.List { Tail: Pattern.Variable tail } && tail.Name == input.Name)
                {
                    return true;
                }
                if (clause.Body is Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.List { Tail: Pattern.Variable rest }, Value: Expr.Call producer }, ..
                ]
                    } && rest.Name == input.Name && IsConversion(producer))
                {
                    seeded = true;

                    return true;
                }

                return false;
            }
            );

            return all && seeded;

            bool IsConversion(Expr.Call call) =>
                call is { Function: AutoImportNames.TupleToList, DynamicRemote: false, Arguments.Count: 1 } && owner.ResolvesErlangBif(call);
        }


        private sealed record PairChain(
            Expr.Call First,
            Expr.Call Last,
            Expr.Binary? Increment,
            Expr.Call? Separator,
            Expr.Call? Convert,
            Term? Prefix,
            Term? Between,
            Term? End,
            bool Carry
        );

        private bool TryEmitPairListForward(FunctionDefinition function)
        {
            if (function.Clauses.Count is < 1 or > 3 || function.Clauses.Any(row => row.Guard is not null))
            {
                return false;
            }

            var clauses = function.Clauses;
            if (clauses.Count == 2 && clauses[0].Patterns[0] is Pattern.Tuple { Items: [] })
            {
                return TryEmitTuplePairWrapper(function);
            }

            bool singleton = clauses[0].Patterns[0] is Pattern.List { Items.Count: 1, Tail: null };
            bool converted = clauses.Count == 1 && clauses[0].Patterns[0] is Pattern.Variable;
            int main = singleton ? 1 : 0;
            if (main >= clauses.Count || ReadPairChain(function, clauses[main], converted) is not { } plan)
            {
                return false;
            }

            Action? single = null;
            if (singleton)
            {
                single = ReadSinglePair(clauses[0], true);
                if (single is null)
                {
                    return false;
                }
            }

            Term? nil = null;
            Action? other = null;
            if (clauses.Count > main + 1)
            {
                if (!IsEmptyListPattern(clauses[main + 1].Patterns[0]) || ReadPairConstant(clauses[main + 1]) is not { } empty)
                {
                    return false;
                }
                nil = empty;
                if (clauses.Count > main + 2 && (other = ReadSinglePair(clauses[main + 2], false)) is null)
                {
                    return false;
                }
            }

            int info = owner.nextLabel - 2;
            int many = singleton ? Label() : -1;
            int done = nil is null ? info : Label();
            int fail = converted || other is not null ? Label() : info;
            bool proper = singleton && HasConvertedListInput(function);
            if (converted)
            {
                EmitGeneralFrame(2, 1, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitEntryCall(new EntryCall(
                    plan.Convert!,
                    ErlangModuleNames.Module,
                    [],
                    []
                ));
                owner.EmitNonemptyList(0, fail);
            }
            else if (nil is not null || singleton || !HasGuardedPairInput(function, AutoImportNames.IsList))
            {
                owner.EmitNonemptyList(0, done);
            }
            if (single is not null)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                if (proper)
                {
                    owner.Op(IsNil, LabelTag, many);
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                }
                else
                {
                    owner.EmitNilTest(XRegisterTag, 0, many);
                }
                single();
                Mark(many);
            }
            EmitPairChain(plan, singleton);
            if (nil is not null)
            {
                Mark(done);
                if (!proper)
                {
                    owner.EmitNilTest(XRegisterTag, 0, fail);
                }
                ReturnConstantPair(nil);
            }
            if (other is not null)
            {
                Mark(fail);
                other();
            }
            if (plan.Convert is { } convert)
            {
                Mark(fail);
                owner.EmitLine(CallLocation(convert, location));
                owner.instructions.WriteByte(BadMatch);
                owner.LiteralOperand(Nil.Value);
            }

            return true;
        }

        private static Term? ReadPairConstant(Clause row) =>
            row is { Guard: null, Patterns: [_, Pattern.Variable state], Body: Expr.Tuple { Items: [Expr.Variable kept, var item] } }
            && !IsWildcard(state) && state.Name == kept.Name && AttributeLiteral.TryNormalizeConstant(item, out var value)
                ? value : null;

        private PairChain? ReadPairChain(FunctionDefinition function, Clause clause, bool converted)
        {
            if (clause.Patterns is not [var source, Pattern.Variable state] || clause.Body is not Expr.Sequence sequence)
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            Expr.Call? convert = null;
            var items = sequence.Items;
            if (converted)
            {
                if (source is not Pattern.Variable input || !BindOnce(names, input)
                    || items is not [Expr.Match
                    {
                        Pattern: var shape, Value: Expr.Call
                        {
                            Function: AutoImportNames.TupleToList, Arguments: [Expr.Variable arg]
                        } call
                    }, ..] || !owner.ResolvesErlangBif(call) || call.DynamicRemote || arg.Name != input.Name)
                {
                    return null;
                }
                source = shape;
                convert = call;
                items = items.Skip(1).ToArray();
            }
            if (source is not Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }
                || items is not [
                    Expr.Match
                {
                    Pattern: Pattern.Tuple { Items: [Pattern.Variable updated, Pattern.Variable first] },
                    Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, var initial] } read
                },
                    Expr.Match
                {
                    Pattern: Pattern.Tuple { Items: [var ignored, Pattern.Variable last] },
                    Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable b, Expr.Variable next] } rest
                },
                    Expr.Tuple { Items: [Expr.Variable original, Expr.List list] }
                ] || !IsWildcard(ignored) || !BindOnce(
                    names,
                    state,
                    head,
                    tail,
                    first,
                    last
                )
                || a.Name != head.Name || b.Name != tail.Name || original.Name != state.Name
                || !HasFixedTupleResult([read, rest], 2))
            {
                return null;
            }

            bool carry = !IsWildcard(updated);
            if (carry && !BindOnce(names, updated) || next.Name != (carry ? updated.Name : state.Name))
            {
                return null;
            }

            Expr.Binary? increment = null;
            if (initial is Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable parameter, Right: Expr.Literal { Value: Integer amount }
                } addition && parameter.Name == state.Name && amount.Value >= 0 && carry
                && ReadForwardedNaturalLowerBound(function, 1, projected: true) is not null)
            {
                increment = addition;
            }
            else if (initial is not Expr.Variable unchanged || unchanged.Name != state.Name)
            {
                return null;
            }

            if (converted && increment is null || !converted && increment is not null && function.Clauses.Count != 1)
            {
                return null;
            }
            Expr.Call? separator = null;
            Term? prefix = null;
            Term? between = null;
            Term? end = null;
            switch (list)
            {
                case { Items: [Expr.Literal open, Expr.Variable left], Tail: Expr.Variable right }
                    when left.Name == first.Name && right.Name == last.Name:
                    prefix = open.Value;
                    break;
                case { Items: [Expr.Variable start, Expr.Literal middle, Expr.Variable stop], Tail: null }
                    when !carry && start.Name == first.Name && stop.Name == last.Name:
                    between = middle.Value;
                    break;
                case { Items: [Expr.Literal begin, Expr.Variable x, Expr.Variable y, Expr.Literal close], Tail: null }
                    when carry && x.Name == first.Name && y.Name == last.Name:
                    prefix = begin.Value;
                    end = Term.List(close.Value);
                    break;
                case
                {
                    Items: [Expr.Literal delimiter, Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable context]
                    } decorate, Expr.Variable h, Expr.Variable t], Tail: null
                }
                    when carry && context.Name == state.Name && h.Name == first.Name && t.Name == last.Name
                        && localFunctions.ContainsKey((decorate.Function, 1)):
                    prefix = delimiter.Value;
                    separator = decorate;
                    break;
                default:
                    return null;
            }

            return new(
                read,
                rest,
                increment,
                separator,
                convert,
                prefix,
                between,
                end,
                carry
            );
        }

        private void EmitPairChain(PairChain plan, bool split)
        {
            var previous = location;
            int size = plan.Carry ? 3 : 2;
            if (plan.Convert is { } convert)
            {
                previous = CallLocation(convert, previous);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitBoundedBinary(
                    plan.Increment!,
                    YRegisterTag,
                    2,
                    1,
                    1,
                    0,
                    null,
                    ref previous
                );
            }
            else if (plan.Increment is { } change)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                EmitBoundedBinary(
                    change,
                    XRegisterTag,
                    1,
                    3,
                    3,
                    0,
                    null,
                    ref previous
                );
                EmitGeneralFrame(4, 2, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 2);
            }
            else
            {
                EmitGeneralFrame(split ? 3 : 2, 2, size);
                if (split)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        size - 2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        YRegisterTag,
                        size - 1
                    );
                    owner.MoveToX0(XRegisterTag, 2);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        YRegisterTag,
                        size - 1
                    );
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        size - 2
                    );
                }
            }

            EmitEntryCall(new EntryCall(
                plan.First,
                null,
                [],
                []
            ), previous);
            previous = CallLocation(plan.First, previous);
            if (plan.Carry)
            {
                owner.EmitTuplePart(0, 0, 1);
                EmitRangeProjection(0, 1, 0);
                owner.MoveToX0(YRegisterTag, 1);
                if (plan.Separator is null)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 2);
                    size--;
                }
                else
                {
                    EmitFrameInitialization(1, 2);
                }
            }
            else
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
            }
            EmitEntryCall(new EntryCall(
                plan.Last,
                null,
                [],
                []
            ), previous);
            if (plan.Separator is { } separator)
            {
                EmitContextSeparator(1, separator, CallLocation(plan.Last, previous));
                EmitOwnedRecordHeap(3 + 4 * ConsHeapWords, 1);
                EmitSavedRecordField(1, 1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            }
            else
            {
                EmitOwnedRecordHeap(3 + (plan.Between is null && plan.End is null ? 2 : 3) * ConsHeapWords, 1);
                if (!plan.Carry)
                {
                    EmitSavedRecordField(0, 1, 1);
                }
                owner.EmitTuplePart(0, 1, 0);
                if (plan.End is { } end)
                {
                    EmitClosedListCell(end);
                }
                if (plan.Between is { } between)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.LiteralOperand(between), 0, 0);
                }
                EmitBranchCons(() => owner.Operand(plan.Carry ? YRegisterTag : XRegisterTag, plan.Carry ? 0 : 1), 0, 0);
            }
            if (plan.Prefix is { } prefix)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 0);
            }
            ReturnContextPair(size - 1, size);
        }

        private void EmitContextSeparator(int slot, Expr.Call separator, BeamSourceLocation previous)
        {
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.MoveToX0(YRegisterTag, slot + 1);
            EmitEntryCall(new EntryCall(
                separator,
                null,
                [],
                []
            ), previous);
        }

        private void EmitClosedListCell(Term end)
        {
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(end);
            owner.Operand(XRegisterTag, 0);
        }

        private Action? ReadSinglePair(Clause clause, bool singleton)
        {
            if (clause.Patterns is not [var shape, Pattern.Variable state])
            {
                return null;
            }
            if (singleton)
            {
                if (shape is not Pattern.List { Items: [var single], Tail: null })
                {
                    return null;
                }
                shape = single;
            }
            if (shape is not Pattern.Variable input || !DistinctBindings(input, state))
            {
                return null;
            }

            if (singleton && clause.Body is Expr.Call
                {
                    Arguments: [Expr.Variable arg, Expr.Variable context]
                } tail && arg.Name == input.Name && context.Name == state.Name && TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return () =>
                {
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitRegisterTailTarget(tail with { Module = target }, 2);
                };
            }

            if (clause.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [var ignored, Pattern.Variable item] },
                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable source, Expr.Variable second] } call
                    },
                Expr.Tuple
                    {
                        Items: [Expr.Variable output, Expr.List
                        {
                            Items: [Expr.Literal prefix, var middle, var end], Tail: null
                        }]
                    }
            ]
                } || !IsWildcard(ignored) || !DistinctBindings(input, state, item) || source.Name != input.Name
                || second.Name != state.Name || output.Name != state.Name || !HasFixedTupleCallResult(call, 2)
                || !localFunctions.ContainsKey((call.Function, 2)))
            {
                return null;
            }

            if (singleton && middle is Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable unchanged] } separator
                && unchanged.Name == state.Name && end is Expr.Variable value && value.Name == item.Name
                && localFunctions.ContainsKey((separator.Function, 1)))
            {
                return () =>
                {
                    EmitGeneralFrame(3, 1, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        YRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitEntryCall(new EntryCall(
                        call,
                        null,
                        [],
                        []
                    ));
                    EmitContextSeparator(0, separator, CallLocation(call, location));
                    EmitOwnedRecordHeap(3 + 3 * ConsHeapWords, 1);
                    EmitSavedRecordField(0, 1, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                    EmitBranchCons(() => owner.LiteralOperand(prefix.Value), 0, 0);
                    ReturnContextPair(1, 2);
                };
            }
            if (singleton || middle is not Expr.Variable body || body.Name != item.Name || end is not Expr.Literal suffix)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                EmitEntryCall(new EntryCall(
                    call,
                    null,
                    [],
                    []
                ));
                EmitClosedContextPair(prefix.Value, suffix.Value);
            };
        }

        private void EmitClosedContextPair(Term prefix, Term suffix)
        {
            EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitClosedListCell(Term.List(suffix));
            EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 0);
            ReturnContextPair(0, 1);
        }

        private bool TryEmitTuplePairWrapper(FunctionDefinition function)
        {
            if (ReadPairConstant(function.Clauses[0]) is not { } constant
                || function.Clauses[1] is not
                {
                    Patterns: [Pattern.Variable input, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [var ignored, Pattern.Variable projected] },
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Call { Function: AutoImportNames.TupleToList, Arguments: [Expr.Variable source] } convert, Expr.Variable parameter
                            ]
                            } call
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Variable output, Expr.List
                            {
                                Items: [Expr.Literal prefix, Expr.Variable body, Expr.Literal suffix], Tail: null
                            }]
                        }
                    ]
                    }
                } || !DistinctBindings(input, state, projected) || !IsWildcard(ignored)
                || source.Name != input.Name || parameter.Name != state.Name || output.Name != state.Name || body.Name != projected.Name
                || !owner.ResolvesErlangBif(convert) || convert.DynamicRemote || !HasFixedTupleCallResult(call, 2)
                || !localFunctions.ContainsKey((call.Function, 2)) || !HasGuardedPairInput(function, AutoImportNames.IsTuple))
            {
                return false;
            }

            int nonempty = Label();
            owner.Op(ExactEqualTest, LabelTag, nonempty);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.LiteralOperand(Term.Tuple());
            ReturnConstantPair(constant);
            Mark(nonempty);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                convert,
                ErlangModuleNames.Module,
                [],
                []
            ));
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitEntryCall(new EntryCall(
                call,
                null,
                [],
                []
            ), CallLocation(convert, location));
            EmitClosedContextPair(prefix.Value, suffix.Value);

            return true;
        }

        private bool ReturnsExpectedAtom(Expr.Call call, Atom expected)
        {
            if (call is not { Module: null, DynamicRemote: false }
                || owner.IsDeclaredNative((call.Function, call.Arguments.Count))
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var definition))
            {
                return false;
            }

            return definition.Clauses.All(row => Safe(row.Body));

            bool Safe(Expr expression) => expression switch
            {
                Expr.Sequence { Items.Count: > 0 } sequence => Safe(sequence.Items[^1]),
                Expr.Block block => Safe(block.Body),
                Expr.If test => test.Clauses.All(row => Safe(row.Body)),
                Expr.Case choice => choice.Clauses.All(row => Safe(row.Body)),
                Expr.Literal { Value: Atom atom } => atom.Name == expected.Name,
                Expr.Call terminal => (terminal.Function, terminal.Arguments.Count) is
                    (AutoImportNames.Exit or AutoImportNames.Throw, 1) or (AutoImportNames.Error, 1 or 2 or 3)
                    && TryResolveOrdinaryCallTarget(terminal, out var module, true) && module == ErlangModuleNames.Module,
                _ => false
            };
        }

        private bool TryEmitProtectedPairPipeline(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple tuple, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable basis,
                            Value: Expr.Call { Arguments: [Expr.Variable last, Expr.Variable retained] } prepare
                        },
                        Expr.Try
                        {
                            Clauses: [], After: null,
                            Catches: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple { Items: [Erlang.Pattern.Variable, Erlang.Pattern.Variable, Erlang.Pattern.Variable] } caught],
                                    Body: var recover
                                }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Pattern.Variable prefix, Value: var constants },
                                Expr.Match { Pattern: Pattern.Variable options, Value: var expression },
                                Expr.Match
                                {
                                    Pattern: Pattern.Tuple matched, Value: Expr.Call
                                    { Arguments: [Expr.Variable first, Expr.Variable context, Expr.Variable argument] } read
                                } check,
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable data, Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable primary, Expr.List
                                        {
                                            Items: [
                                        Expr.Tuple { Items: [Expr.Literal key, Expr.Variable secondary] },
                                        Expr.Tuple { Items: [Expr.Literal name, Expr.Variable saved] }], Tail: Expr.Variable rest
                                        }]
                                    } transform
                                },
                                Expr.Match { Pattern: Pattern.Variable fixedArg, Value: var literal },
                                Expr.Match
                                {
                                    Pattern: Pattern.Literal { Value: Atom expected }, Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable content, Expr.Variable destination,
                                        Expr.Call { Arguments: [Expr.Variable part, Expr.Variable modifier] } nested, Expr.Variable flag]
                                    } consume
                                },
                                Expr.Tuple
                                {
                                    Items: [Expr.Call { Arguments: [Expr.Variable item, Expr.Variable accumulator] } update,
                                    Expr.Variable status]
                                }]
                            }
                        }]
                    }
                } row]
                || tuple.Items.Any(p => p is not Erlang.Pattern.Variable) || matched.Items.Any(p => p is not Erlang.Pattern.Variable)
                || row.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || first.Name != basis.Name || argument.Name != options.Name || rest.Name != options.Name
                || saved.Name != retained.Name || content.Name != data.Name || part.Name != retained.Name || item.Name != retained.Name
                || flag.Name != fixedArg.Name || !AttributeLiteral.TryNormalizeConstant(literal, out Term fixedValue)
                || !AttributeLiteral.TryNormalizeConstant(constants, out Term terms) || !ReturnsExpectedAtom(consume, expected))
            {
                return false;
            }

            if (recover is Expr.Sequence sequence && sequence.Items.SkipLast(1).All(e => e is Expr.Literal))
            {
                recover = sequence.Items[^1];
            }

            if (expression is Expr.Block block)
            {
                expression = block.Body;
            }

            if (expression is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.List { Tail: null } start, Right: var tail })
            {
                expression = start with { Tail = tail };
            }

            if (recover is not Expr.Tuple { Items: [Expr.Variable original, Expr.Literal fallback] }
                || original.Name != accumulator.Name
                || expression is not Expr.List
                {
                    Items: [Expr.Tuple
                    {
                        Items: [Expr.Literal tag, Expr.Call
                        { Arguments: [Expr.Literal parameter, Expr.Variable seed] } get]
                    }],
                    Tail: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable extra, Right: Expr.Variable input }
                }
                || seed.Name != input.Name || extra.Name != prefix.Name
                || new[] { prepare, get, read, transform, nested, update }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var elements = new List<Term>();
            while (terms is Cons cell)
            {
                elements.Add(cell.Head);
                terms = cell.Tail;
            }

            if (terms is not Nil || elements.Count == 0)
            {
                return false;
            }

            var parameters = row.Patterns.Skip(1).Cast<Pattern.Variable>().ToArray();
            Pattern.Variable[] bindings = [.. parameters, .. tuple.Items.Cast<Pattern.Variable>(), .. matched.Items.Cast<Pattern.Variable>(),
                .. caught.Items.Cast<Pattern.Variable>(), basis, prefix, options, data, fixedArg];
            if (!DistinctBindings(bindings.Where(p => !IsWildcard(p)).ToArray())
                || new[] { basis, prefix, options, data, fixedArg }.Any(IsWildcard))
            {
                return false;
            }

            int argumentSlot = Field(tuple, retained);
            int finalSlot = Field(tuple, last);
            int left = Field(matched, primary);
            int right = Field(matched, secondary);
            var needed = new[] { seed, context, destination, modifier, accumulator, status };
            if (argumentSlot < 0 || finalSlot < 0 || argumentSlot == finalSlot || left < 0 || right < 0 || left == right
                || needed.Select(p => p.Name).Distinct().Count() != needed.Length || needed.Any(p => SlotFor(p) < 2))
            {
                return false;
            }

            // The parent call is outside the protected region. Reuse the slot of
            // each dead argument in the order of the first live result after it.
            int token = parameters.Length + 2;
            int frame = token + 1;
            int handler = Label();
            int failed = Label();
            int list = SlotFor(seed);
            int env = SlotFor(context);
            int target = SlotFor(destination);
            int suffix = SlotFor(modifier);
            int acc = SlotFor(accumulator);

            EmitTupleArityGuard(0, tuple.Items.Count, failure);
            EmitFrameAllocation(function.Arity, frame);
            owner.EmitSlotKills([0, token]);
            for (int i = parameters.Length; i > 0; i--)
            {
                SaveOutgoingX(i, token - i);
            }

            SaveRequestField(0, argumentSlot, 1);
            owner.EmitTuplePart(0, finalSlot, 0);
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(prepare, location);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(list, 1);
            owner.EmitConstant(parameter.Value, 0);
            at = EmitBranchCall(get, at);
            EmitOwnedRecordHeap(5 + 2 * elements.Count, 1);
            for (int i = elements.Count - 1; i >= 0; i--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(elements[i]);
                owner.Operand(i == elements.Count - 1 ? YRegisterTag : XRegisterTag, i == elements.Count - 1 ? list : 1);
                owner.Operand(XRegisterTag, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, list);

            ReloadOutgoingY(list, 2);
            ReloadOutgoingY(env, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0, env]);
            at = EmitBranchCall(read, at);
            EmitTupleArityGuard(0, matched.Items.Count, failed);
            EmitOwnedRecordHeap(10, 1);
            owner.EmitTuplePart(0, right, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 2);
            owner.LiteralOperand(name.Value);
            owner.Operand(YRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 2);
            owner.Operand(YRegisterTag, list);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            owner.EmitTuplePart(0, left, 0);
            owner.EmitSlotKills([list]);
            at = EmitBranchCall(transform, at);
            SaveOutgoingX(0, env);
            ReloadOutgoingY(suffix, 1);
            owner.EmitSlotKills([suffix]);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(nested, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(target, 1);
            owner.EmitConstant(fixedValue, 3);
            ReloadOutgoingY(env, 0);
            owner.EmitSlotKills([Math.Min(env, target), Math.Max(env, target)]);
            at = EmitBranchCall(consume, at);
            ReloadOutgoingY(acc, 1);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            EmitBranchCall(update, at);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, SlotFor(status));
            owner.EmitFrameReturn(frame);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, acc);
            owner.LiteralOperand(fallback.Value);
            owner.EmitFrameReturn(frame);
            Mark(failed);
            EmitAccumulatorMatchFailure(
                check,
                read,
                XRegisterTag,
                0
            );

            return true;

            int SlotFor(Expr.Variable variable)
            {
                int code = Array.FindIndex(parameters, p => p.Name == variable.Name && !IsWildcard(p));

                return code < 0 ? -1 : parameters.Length + 1 - code;
            }

            static int Field(Pattern.Tuple shape, Expr.Variable variable) =>
                Array.FindIndex(shape.Items.Cast<Pattern.Variable>().ToArray(), p => p.Name == variable.Name && !IsWildcard(p));
        }

        private bool TryEmitCheckedPairActions(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();

            return TryEmitProjectedPairAction(inputs, sequence) || TryEmitCheckedListAction(inputs, sequence);
        }

        private bool TryEmitProjectedPairAction(Pattern.Variable[] inputs, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable value, Value: Expr.Call
                    {
                        Arguments: [
                    Expr.RecordAccess { Value: Expr.Variable state } first, var extra]
                    } prepare
                }, _, ..,
                Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable derived, Expr.Variable y, ..] } call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [var unused, var pattern] }],
                        Body: Expr.Call { Arguments: [Expr.Literal reason] } reject
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [var any, Pattern.Literal { Value: Atom other }] }],
                        Body: Expr.Literal literal
                    }]
                } choice]
                || !IsWildcard(unused) || !IsWildcard(any) || inputs.Length < 3
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !AttributeLiteral.TryNormalizeConstant(extra, out Term suffix)
                || !TryResolveOrdinaryCallTarget(reject, out _, true) || !TryResolveOrdinaryCallTarget(call, out _)
                || !HasFixedTupleCallResult(call, 2) || call.Arguments.Count != sequence.Items.Count + 1
                || call.Arguments.Count >= FirstReservedXRegister || !DistinctBindings([.. inputs, value])
                || derived.Name != value.Name || x.Name == y.Name || state.Name == x.Name || state.Name == y.Name)
            {
                return false;
            }

            var names = inputs.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            names.Add(value.Name);
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var binding, out pattern) || !names.Add(binding.Name))
                {
                    return false;
                }
            }

            int record = Array.FindIndex(inputs, p => p.Name == state.Name);
            int a = Array.FindIndex(inputs, p => p.Name == x.Name);
            int b = Array.FindIndex(inputs, p => p.Name == y.Name);
            if (a < 0 || b < 0 || record < 0 || first.Index <= 0 || first.Index >= first.Arity
                || pattern is not Pattern.Literal { Value: Atom tag } || tag.Name == other.Name)
            {
                return false;
            }

            var fields = new List<int>();
            for (int i = 1; i < sequence.Items.Count - 1; i++)
            {
                if (sequence.Items[i] is not Expr.Match
                    {
                        Pattern: Pattern.Variable field,
                        Value: Expr.RecordAccess { Value: Expr.Variable read } access
                    }
                    || read.Name != state.Name || access.Name != first.Name || access.Arity != first.Arity
                    || access.Index <= 0 || access.Index >= first.Arity || !names.Add(field.Name)
                    || call.Arguments[i + 2] is not Expr.Variable argument || argument.Name != field.Name)
                {
                    return false;
                }

                fields.Add(access.Index);
            }

            int error = Label();
            int normal = Label();
            int mismatch = Label();
            int badrecord = Label();
            owner.EmitRecordTest(
                badrecord,
                XRegisterTag,
                record,
                Term.A(first.Name),
                first.Arity
            );
            EmitFrameAllocation(Math.Max(record, Math.Max(a, b)) + 1, 3);
            SaveOutgoingX(record, 0);
            SaveOutgoingX(b, 1);
            SaveOutgoingX(a, 2);
            owner.EmitTuplePart(record, first.Index, 0);
            owner.EmitConstant(suffix, 1);
            var at = EmitBranchCall(prepare, location);
            for (int i = 0; i < fields.Count; i++)
            {
                owner.EmitTuplePart(
                    0,
                    fields[i],
                    3 + i,
                    YRegisterTag
                );
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(0, 3);
            at = EmitBranchCall(call, at);
            owner.EmitTuplePart(0, 1, 1);
            if (CompareAtoms(tag, other) > 0)
            {
                owner.EmitAtomSelection(
                    1,
                    mismatch,
                    other.Name,
                    normal,
                    tag.Name,
                    error
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    mismatch,
                    tag.Name,
                    error,
                    other.Name,
                    normal
                );
            }

            Mark(error);
            owner.EmitConstant(reason.Value, 0);
            EmitBranchTail(reject, 3, at);
            Mark(normal);
            owner.EmitConstant(literal.Value, 0);
            owner.EmitFrameReturn(3);
            Mark(mismatch);
            EmitCaseEnd(CaseSourceLocation(choice));
            Mark(badrecord);
            owner.EmitLine(first.SourceLine == 0 ? CallLocation(prepare, location)
                : new BeamSourceLocation(first.PreprocessorFile ?? location.File, first.SourceLine));
            owner.Op(BadRecord, XRegisterTag, record);

            return true;
        }

        private bool TryEmitCheckedListAction(Pattern.Variable[] inputs, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable value,
                    Value: Expr.Call { Arguments: [Expr.List { Items.Count: > 0, Tail: null } list] } setup
                },
                Expr.Match
                {
                    Pattern: Pattern.Literal { Value: Atom expected },
                    Value: Expr.Call { Arguments: [Expr.Variable checkedValue] } check
                } match,
                Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable subject, Expr.Variable parameter] } call,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom success }], Body: Expr.Literal { Value: Atom result } },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable payload] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable message,
                                Value: Expr.Call { Arguments: [Expr.Variable reason] } format
                            },
                                Expr.Call
                            {
                                Arguments: [var text, Expr.List
                                { Items: [Expr.Variable original, Expr.Variable converted], Tail: null }]
                            } report,
                                Expr.Call { Arguments: [Expr.Literal failure] } exit]
                        }
                    }]
                } choice]
                || !DistinctBindings([.. inputs, value, payload, message]) || success.Name != result.Name
                || checkedValue.Name != value.Name || subject.Name != value.Name || reason.Name != payload.Name
                || original.Name != value.Name || converted.Name != message.Name || !AttributeLiteral.TryNormalizeConstant(text, out Term prefix)
                || new[] { setup, check, call, format, report }.Any(item => !TryResolveOrdinaryCallTarget(item, out _))
                || !TryResolveOrdinaryCallTarget(exit, out _, true))
            {
                return false;
            }

            int saved = Array.FindIndex(inputs, p => p.Name == parameter.Name);
            int[] items = list.Items.Select(item => item is Expr.Variable variable
                ? Array.FindIndex(inputs, p => p.Name == variable.Name) : -1).ToArray();
            if (saved < 0 || items.Any(i => i < 0) || items.SkipLast(1).Contains(0))
            {
                return false;
            }

            int atom = Label();
            int mismatch = Label();
            int badmatch = Label();
            EmitFrameAllocation(Math.Max(items.Max(), saved) + 1, 2, items.Length * 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(saved, 1);
            for (int i = items.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, items[i]), i == items.Length - 1 ? null : 0, 0);
            }

            var at = EmitBranchCall(setup, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(check, at);
            owner.EmitAtomTest(0, expected.Name, badmatch);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 2);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(call, at);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, mismatch);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(format, at);
            EmitOwnedRecordHeap(4, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(prefix, 0);
            at = EmitBranchCall(report, at);
            owner.EmitConstant(failure.Value, 0);
            EmitBranchTail(exit, 0, at);
            Mark(atom);
            owner.EmitAtomTest(0, success.Name, mismatch);
            owner.EmitFrameReturn(2);
            Mark(mismatch);
            EmitCaseEnd(CaseSourceLocation(choice));
            Mark(badmatch);
            EmitAccumulatorMatchFailure(
                match,
                check,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitFoldAndFilter(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return function.IsRecursiveListMapper
                ? TryEmitCapturedListPredicate(function) : TryEmitProjectedPairFold(function);
        }

        private bool TryEmitCapturedListPredicate(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsStrictRecursiveListMapper || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }, Pattern.Variable captured],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable value, Expr.Variable argument] } predicate,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.List { Items: [Expr.Variable retained], Tail: Expr.Call first }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Call second
                        },
                        { Guard: null, Patterns: [Pattern.Variable invalid], Body: Expr.Call error }]
                    }
                },
                { Guard: null, Patterns: [var empty, var unused], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Patterns: [Pattern.Variable bad, var ignored], Body: Expr.Call generator }]
                || !DistinctBindings(head, rest, captured) || retained.Name != head.Name || value.Name != head.Name
                || argument.Name != captured.Name || !TryResolveOrdinaryCallTarget(predicate, out _)
                || !IsEmptyListPattern(empty) || !IsWildcard(unused) || !IsWildcard(ignored)
                || !DistinctBindings(
                    head,
                    rest,
                    captured,
                    invalid
                ) || !DistinctBindings(bad)
                || !Recur(first, rest.Name, captured.Name) || !Recur(second, rest.Name, captured.Name)
                || !Failure(error, invalid.Name, ComprehensionErrorReasons.BadFilter)
                || !Failure(generator, bad.Name, ErlangErrorReasons.BadGenerator)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            // Only the accepted path needs the element through the recursive
            // call. On rejection and bad_filter the current frame is terminal.
            int keep = Label();
            int skip = Label();
            int wrong = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(predicate, location);
            owner.EmitAtomSelection(
                0,
                wrong,
                ErlangBooleanAtoms.False,
                skip,
                ErlangBooleanAtoms.True,
                keep
            );
            Mark(keep);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(first, at);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(skip);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 3);
            Mark(wrong);
            EmitTaggedRegisterResult(Term.A(ComprehensionErrorReasons.BadFilter));
            EmitBranchTail(error, 3, at);
            EmitRecursiveListMappingEnd(function, end);

            return true;

            bool Recur(Expr.Call call, string tail, string capture) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b] }
                && call.Function == function.Name && a.Name == tail && b.Name == capture;

            static bool Failure(Expr.Call call, string name, string reason) =>
                call is
                {
                    Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                    Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable failed] }]
                }
                && tag.Name == reason && failed.Name == name;
        }

        private bool TryEmitProjectedPairFold(FunctionDefinition function)
        {
            if (function.Arity < 3 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [..,
                    Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call },
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable field, Pattern.Variable status] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: "foldl" or "foldr", DynamicRemote: false,
                                Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 2 }, ..] } closure,
                                Expr.Tuple { Items: [Expr.Call { Arguments: [] } seed, Expr.Literal constant] },
                                Expr.Variable source]
                            } fold
                        },
                    Expr.Tuple
                        {
                            Items: [
                        Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable list, Expr.Variable projection] } apply,
                        Expr.Variable result]
                        }]
                    } chain
                } row]
                || !HasUnconditionalParameters(row) || field.Name != projection.Name || result.Name != status.Name
                || !entries.ContainsKey((apply.Function, 2)) || !BindColumnCall(ref seed)
                || !DistinctBindings([.. row.Patterns.Cast<Pattern.Variable>(), binding, field, status])
                || !HasFixedTupleResult(closure.Clauses.Select(clause => clause.Body), 2))
            {
                return false;
            }

            string[] parameters = row.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            int folded = Array.IndexOf(parameters, source.Name);
            int filtered = Array.IndexOf(parameters, list.Name);
            if (folded < 0 || filtered < 0 || folded == filtered)
            {
                return false;
            }

            // Prepare local calls in source order. Numeric Core parameters
            // precede atom-named locals in the lifted environment.
            var plan = new List<(string Name, EntryCall Call)>();
            var bound = parameters.Append(field.Name).Append(status.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var item in chain.Items.SkipLast(2))
            {
                if (item is not Expr.Match { Pattern: Pattern.Variable name, Value: Expr.Call setup }
                    || !BindOnce(bound, name)
                    || (plan.Count == 0 ? ReadEntryCall(setup, parameters) : ReadEntryCall(setup, [], parameters))
                        is not { } operation)
                {
                    return false;
                }
                plan.Add((name.Name, operation));
            }

            var order = parameters.Concat(plan.Select(step => step.Name).OrderBy(name => Term.A(name), MapKeyOrder))
                .Select((name, index) => (name, index))
                .ToDictionary(e => e.name, e => e.index, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, order.Keys.ToDictionary(name => name, _ => (Term)Nil.Value));
            if (!captures.ContainsKey(binding.Name)
                || plan.Count > 1 && (plan.Any(step => !captures.ContainsKey(step.Name) || step.Name.StartsWith('\0'))
                    || captures.Count + 2 > BeamWire.MaximumArity))
            {
                return false;
            }

            // The current call result stays in X0. Only earlier values
            // need additional Y slots before the live entry suffix.
            int locals = plan.Count - 1;
            int size = parameters.Length + locals;
            int[] saved = Enumerable.Range(0, parameters.Length).ToArray();
            (saved[0], saved[folded]) = (saved[folded], saved[0]);
            int from = Array.IndexOf(saved, filtered);
            (saved[2], saved[from]) = (saved[from], saved[2]);
            EmitFrameAllocation(parameters.Length, size);
            EmitFrameInitialization(0, locals);
            var previous = entryCaptureOrder;
            var prior = variables;
            var at = location;
            try
            {
                variables = new(StringComparer.Ordinal);
                for (int i = saved.Length - 1; i >= 0; i--)
                {
                    variables.Add(parameters[saved[i]], size - 1 - i);
                    SaveOutgoingX(saved[i], size - 1 - i);
                }

                for (int i = 0; i < plan.Count; i++)
                {
                    var (name, call) = plan[i];
                    foreach (var move in call.SavedInputs ?? [])
                    {
                        ReloadOutgoingY(variables[parameters[move.Source]], move.Destination);
                    }
                    EmitEntryCall(call, at);
                    at = CallLocation(call.Call, at);
                    if (i < locals)
                    {
                        int slot = locals - 1 - i;
                        variables.Add(name, slot);
                        SaveOutgoingX(0, slot);
                    }
                }

                entryCaptureOrder = order;
                owner.EmitClosureAllocation(captures.Count, 1, 1);
                EmitGeneralClosure(
                    closure,
                    heapChecked: true,
                    destination: size - 2,
                    x0Capture: binding.Name,
                    destinationTag: YRegisterTag
                );
            }
            finally
            {
                variables = prior;
                entryCaptureOrder = previous;
            }

            if (size > 3)
            {
                EmitRangeTrim(size - 3, 3);
            }

            at = EmitBranchCall(seed, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(constant.Value);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 3);
            at = EmitBranchCall(fold, at);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            EmitBranchCall(apply, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private sealed record MapDecision(
            Atom Key,
            Atom? Excluded,
            Expr.Call Action,
            Term Reason
        );
        private sealed record ListRequirement(string Variable, Atom? Alternate, Expr.Call Failure);

        private bool TryEmitMapValidation(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Case { Value: Expr.Variable subject } choice,
                        Expr.Match { Pattern: MapPattern pattern, Value: Expr.Variable source } match,
                        Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse, Left: Expr.Call
                                {
                                    Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Member,
                                    Arguments: [Expr.Variable tested, var members]
                                } predicate, Right: Expr.Call reject
                            }, _, .., Expr.Variable returned]
                        } body
                    }]
                || input.Name != subject.Name || input.Name != source.Name || input.Name != returned.Name
                || ReadAtomMapFields(pattern) is not { } fields || !DistinctBindings([input, .. fields.Select(f => f.Variable)])
                || fields.Length != body.Items.Count - 3 || fields.All(f => f.Variable.Name != tested.Name)
                || !AttributeLiteral.TryNormalizeConstant(members, out Term domain) || !IsFailure(reject, input.Name)
                || choice.Clauses.Count < 4 || choice.Clauses.Count % 2 != 0
                || !owner.HasMapEntryFact((function.Name, 1), 0))
            {
                return false;
            }

            // Read the discriminant once. Each group must use the same field in
            // both rows and must have disjoint success and failure paths.
            var groups = new SortedDictionary<Atom, MapDecision>(MapKeyOrder);
            Atom? selector = null;
            for (int i = 0; i < choice.Clauses.Count; i += 2)
            {
                var a = choice.Clauses[i];
                var b = choice.Clauses[i + 1];
                if (ReadKeyedPattern(a) is not { } first || ReadKeyedPattern(b) is not { } second
                    || first.Key.Name != second.Key.Name || first.Value.Name != second.Value.Name
                    || first.Payload.Name != second.Payload.Name || selector is not null && first.Key.Name != selector.Name
                    || a.Body is not Expr.Literal || b is not
                    {
                        Guard: null,
                        Body: Expr.Call { Arguments: [var reason, Expr.Variable state] } action
                    }
                    || state.Name != input.Name || !TryResolveOrdinaryCallTarget(action, out _)
                    || !AttributeLiteral.TryNormalizeConstant(reason, out Term detail))
                {
                    return false;
                }

                Atom? excluded = null;
                if (first.Target is Pattern.Variable value && DistinctBindings(input, value)
                    && a.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Call guard,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                            Left: Expr.Variable variable, Right: Expr.Literal { Value: Atom sentinel }
                        }
                    }
                    && variable.Name == value.Name && IsTypeCheck(guard, AutoImportNames.IsAtom, value.Name)
                    && second.Target is Pattern.Literal { Value: Atom same } && same.Name == sentinel.Name)
                {
                    excluded = sentinel;
                }
                else if (a.Guard is not null || first.Target is not Pattern.List { Items: [var head], Tail: { } tail }
                    || !IsWildcard(head) || !IsWildcard(tail) || !IsEmptyListPattern(second.Target))
                {
                    return false;
                }

                selector = first.Key;
                if (!groups.TryAdd(first.Value, new(
                    first.Payload,
                    excluded,
                    action,
                    detail
                )))
                {
                    return false;
                }
            }

            var requirements = new List<ListRequirement>();
            foreach (Expr expression in body.Items.Skip(3).SkipLast(1))
            {
                if (expression is Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Call { Arguments: [Expr.Variable item] } check, Right: Expr.Call error
                    }
                    && IsTypeCheck(check, AutoImportNames.IsList, item.Name) && IsFailure(error, input.Name))
                {
                    requirements.Add(new(item.Name, null, error));
                }
                else if (expression is Expr.If
                {
                    Clauses: [
                    { Guard: Expr.Call { Arguments: [Expr.Variable name] } list, Body: Expr.Literal },
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test,
                            Right: Expr.Literal { Value: Atom alternative }
                        }, Body: Expr.Literal
                    },
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable last,
                            Right: Expr.Literal { Value: Atom complement }
                        }, Body: Expr.Call fail
                    }]
                }
                    && IsTypeCheck(list, AutoImportNames.IsList, name.Name) && name.Name == test.Name && name.Name == last.Name
                    && alternative.Name == complement.Name && IsFailure(fail, input.Name))
                {
                    requirements.Add(new(name.Name, alternative, fail));
                }
                else
                {
                    return false;
                }
            }

            var slots = fields.Reverse().Where(f => f.Variable.Name != tested.Name)
                .Select((field, index) => (field.Variable.Name, index)).ToDictionary(entry => entry.Name, entry => entry.index);
            if (!slots.Keys.ToHashSet().SetEquals(requirements.Select(r => r.Variable)))
            {
                return false;
            }

            int saved = slots.Count;
            int frame = saved + 1;
            var targets = groups.Reverse().ToDictionary(pair => pair.Key,
                pair => (Arm: Label(), Next: Label(), Call: pair.Value.Excluded is null ? 0 : Label()));
            int join = Label();
            var alternatives = requirements.Select(r => r.Alternate is null ? (0, 0) : (Label(), Label())).ToArray();
            var failures = requirements.Select(r => r.Failure).Prepend(reject).ToArray();
            int[] errors = failures.Select(_ => Label()).Reverse().ToArray();
            int badmatch = Label();
            int mismatch = Label();

            EmitBranchFrame(1, saved);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                mismatch,
                (selector!, XRegisterTag, 0)
            );
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, mismatch);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, groups.Count * 2);
            foreach (var key in groups.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, targets[key].Arm);
            }

            foreach (var (key, plan) in groups.Reverse())
            {
                var target = targets[key];
                Mark(target.Arm);
                EmitKnownMapFields(
                    YRegisterTag,
                    saved,
                    mismatch,
                    (plan.Key, XRegisterTag, 0)
                );
                if (plan.Excluded is { } atom)
                {
                    owner.Op(IsAtom, LabelTag, target.Next);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitAtomTest(
                        0,
                        atom.Name,
                        join,
                        AtomTypeBits
                    );
                    JumpTo(target.Call);
                    Mark(target.Next);
                    owner.EmitAtomTest(0, atom.Name, mismatch);
                    Mark(target.Call);
                }
                else
                {
                    owner.EmitNonemptyList(0, target.Next);
                    JumpTo(join);
                    Mark(target.Next);
                    owner.EmitNilTest(XRegisterTag, 0, mismatch);
                }

                ReloadOutgoingY(saved, 1);
                owner.EmitConstant(plan.Reason, 0);
                EmitBranchCall(plan.Action, location);
                if (key.Name != groups.Keys.First().Name)
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            EmitKnownMapFields(
                YRegisterTag,
                saved,
                badmatch,
                fields.Select(f => f.Variable.Name == tested.Name
                ? (f.Key, (int)XRegisterTag, 0) : (f.Key, (int)YRegisterTag, slots[f.Variable.Name])).ToArray()
            );
            owner.EmitConstant(domain, 1);
            EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, errors[0]);
            for (int i = 0; i < requirements.Count; i++)
            {
                int slot = slots[requirements[i].Variable];
                var (test, skip) = alternatives[i];
                owner.Op(IsList, LabelTag, test == 0 ? errors[i + 1] : test);
                owner.Operand(YRegisterTag, slot);
                if (requirements[i].Alternate is { } alternative)
                {
                    JumpTo(skip);
                    Mark(test);
                    owner.Op(ExactEqualTest, LabelTag, errors[i + 1]);
                    owner.Operand(YRegisterTag, slot);
                    owner.LiteralOperand(alternative);
                    Mark(skip);
                }
            }

            ReloadOutgoingY(saved, 0);
            owner.EmitFrameReturn(frame);
            for (int i = failures.Length - 1; i >= 0; i--)
            {
                Mark(errors[i]);
                var fail = failures[i];
                if (fail.Arguments.Count == 2)
                {
                    ReloadOutgoingY(saved, 1);
                }

                owner.EmitConstant(((Expr.Literal)fail.Arguments[0]).Value, 0);
                EmitBranchTail(fail, frame, location);
            }

            Mark(badmatch);
            owner.EmitLine(match.SourceLine > 0 ? new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine) : location);
            owner.Op(BadMatch, YRegisterTag, saved);
            Mark(mismatch);
            if (CaseSourceLocation(choice) is { } line)
            {
                owner.EmitLine(line);
            }

            owner.Op(CaseEnd, YRegisterTag, saved);

            return true;

            bool IsFailure(Expr.Call call, string map) =>
                call.Function == AutoImportNames.Error && TryResolveOrdinaryCallTarget(call, out var module, true)
                && module == ErlangModuleNames.Module
                && (call.Arguments is [Expr.Literal] || call.Arguments is [Expr.Literal, Expr.Variable arg] && arg.Name == map);
        }

        private bool TryEmitFiniteEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Case { Value: Expr.Variable selector, Clauses: [var a, var b] }, .., Expr.Call last]
                    } sequence
                } row]
                || !HasUnconditionalParameters(row) || selector.Name != first.Name
                || ReadEffectArm(a) is not { } left || ReadEffectArm(b) is not { } right || left.Key == right.Key
                || last.Arguments is not [var final] || !AttributeLiteral.TryNormalizeConstant(final, out Term argument)
                || !TryResolveOrdinaryCallTarget(last, out var module, true) || module is null
                || ReadFiniteAtomArguments(function, 0, requireInferredAtomType: false) is not { } finite
                || !finite.SetEquals([left.Key, right.Key]))
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, Term? Constant, Expr.Call? Nested)>();
            foreach (var expression in sequence.Items.Skip(1).SkipLast(1))
            {
                if (expression is not Expr.Call { Arguments: [var arg] } effect || !TryResolveOrdinaryCallTarget(effect, out _))
                {
                    return false;
                }

                if (arg is Expr.Call { Arguments: [] } nested && TryResolveOrdinaryCallTarget(nested, out _))
                {
                    effects.Add((effect, null, nested));
                }
                else if (AttributeLiteral.TryNormalizeConstant(arg, out var value))
                {
                    effects.Add((effect, value, null));
                }
                else
                {
                    return false;
                }
            }

            // The first call kills every parameter. Allocate only the continuation
            // and keep the selector alive until it has chosen an effect.
            if (TermOrder.Compare(left.Key, right.Key, exact: true) > 0)
            {
                (left, right) = (right, left);
            }

            int fallback = Label();
            int join = Label();
            EmitFrameAllocation(1, 0);
            owner.EmitAtomTest(0, right.Key.Name, fallback);
            owner.EmitConstant(right.Item, 0);
            EmitBranchCall(right.Call, location);
            JumpTo(join);
            Mark(fallback);
            owner.EmitConstant(left.Item, 0);
            EmitBranchCall(left.Call, location);
            Mark(join);
            var at = location;
            foreach (var (call, value, nested) in effects)
            {
                if (nested is not null)
                {
                    at = EmitBranchCall(nested, at);
                }
                else
                {
                    owner.EmitConstant(value!, 0);
                }

                at = EmitBranchCall(call, at);
            }

            owner.EmitConstant(argument, 0);
            EmitBranchTail(last, 0, at);

            return true;

            (Atom Key, Expr.Call Call, Term Item)? ReadEffectArm(Clause arm) =>
                arm is { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }], Body: Expr.Call { Arguments: [var arg] } call }
                    && TryResolveOrdinaryCallTarget(call, out _) && AttributeLiteral.TryNormalizeConstant(arg, out Term item)
                    ? (key, call, item) : null;
        }

        private bool IsBoundMapRead(Expr.Call call, string source) =>
            call is { DynamicRemote: false, Arguments: [Expr.Literal, Expr.Variable input] }
            && source == input.Name && (call is { Module: MapModuleNames.Module, Function: MapModuleNames.Get }
                || call.Function == ErlangModuleNames.MapGet && owner.ResolvesErlangBif(call));

        private BeamSourceLocation EmitBoundMapRead(
            Expr.Call call,
            int sourceTag,
            int source,
            int destination,
            BeamSourceLocation previous
        )
        {
            owner.EmitCallLine(call, previous);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            owner.LiteralOperand(((Expr.Literal)call.Arguments[0]).Value);
            owner.EmitTypedRegister(source, MapTypeBits, registerTag: sourceTag);
            owner.Operand(XRegisterTag, destination);

            return CallLocation(call, previous);
        }

        private bool TryEmitConditionalAppend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable map],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable alternatives, Value: Expr.Case
                            {
                                Value: Expr.Call selector, Clauses: [
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom a }], Body: var first },
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom b }], Body: var second }]
                            } choice
                        },
                        Expr.Match { Pattern: Pattern.Variable option, Value: Expr.Call get },
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.List { Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Call read] }], Tail: Expr.Variable tail },
                            Right: Expr.ListComprehension
                            {
                                Items: [Expr.Tuple { Items: [Expr.Literal key, Expr.Variable item] }],
                                Qualifiers: [ComprehensionQualifier.Filter
                                {
                                    Expression: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom excluded }
                                    }
                                }]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(map, alternatives, option) || a.Name == b.Name || tail.Name != alternatives.Name
                || item.Name != option.Name || tested.Name != option.Name
                || !IsBoundMapRead(selector, map.Name) || !IsBoundMapRead(get, map.Name) || !IsBoundMapRead(read, map.Name)
                || !AttributeLiteral.TryNormalizeConstant(first, out var left) || !AttributeLiteral.TryNormalizeConstant(second, out var right)
                || !Proper(left) || !Proper(right) || !owner.HasMapEntryFact((function.Name, 1), 0))
            {
                return false;
            }

            // Pushing a leading cons through ++ is valid after evaluating the
            // head first. Keep its value across the call, then build the pair.
            if (TermOrder.Compare(a, b, exact: true) > 0)
            {
                (a, b) = (b, a);
                (left, right) = (right, left);
            }

            int high = Label();
            int low = Label();
            int join = Label();
            int include = Label();
            int append = Label();
            int mismatch = Label();
            var at = EmitBoundMapRead(
                selector,
                XRegisterTag,
                0,
                1,
                location
            );
            owner.EmitAtomSelection(
                1,
                mismatch,
                a.Name,
                low,
                b.Name,
                high
            );
            Mark(high);
            owner.EmitConstant(right, 1);
            JumpTo(join);
            Mark(low);
            owner.EmitConstant(left, 1);
            Mark(join);
            at = EmitBoundMapRead(
                get,
                XRegisterTag,
                0,
                2,
                at
            );
            EmitBoundMapRead(
                read,
                XRegisterTag,
                0,
                0,
                at
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(2, excluded.Name, include);
            owner.EmitConstant(Nil.Value, 0);
            JumpTo(append);
            Mark(include);
            EmitOwnedRecordHeap(5, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            Mark(append);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(mismatch);
            if (CaseSourceLocation(choice) is { } source)
            {
                owner.EmitLine(source);
            }

            owner.Op(CaseEnd, XRegisterTag, 1);

            return true;

            static bool Proper(Term value)
            {
                while (value is Cons cell)
                {
                    value = cell.Tail;
                }

                return value is Nil;
            }
        }

        private void EmitKnownMapFields(
            int tag,
            int source,
            int failure,
            params (Atom Key, int Tag, int Register)[] fields
        )
        {
            owner.Op(GetMapElements, LabelTag, failure);
            owner.EmitTypedRegister(source, MapTypeBits, registerTag: tag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            foreach (var field in fields.OrderByDescending(field => field.Key, MapKeyOrder))
            {
                owner.LiteralOperand(field.Key);
                owner.Operand(field.Tag, field.Register);
            }
        }

        private static (Atom Key, Atom Value, Atom Payload, Pattern Target)? ReadKeyedPattern(Clause row)
        {
            if (row.Patterns is not [MapPattern { Fields: [var first, var second] }])
            {
                return null;
            }

            return first.Key is Expr.Literal { Value: Atom key } && first.Value is Pattern.Literal { Value: Atom tag }
                && second.Key is Expr.Literal { Value: Atom payload } && key.Name != payload.Name
                    ? (key, tag, payload, second.Value) : null;
        }

        private bool TryEmitKeyedProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty], Body: Expr.Call
                    { Module: null, DynamicRemote: false, Arguments: [Expr.Call { Arguments: [] } seed] } initial
                },
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable map, Value: Expr.Call
                            {
                                Module: null,
                                DynamicRemote: false, Arguments: [Expr.Variable arg]
                            } producer
                        },
                        var action,
                        Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom expected },
                            Value: Expr.Call { Arguments: [Expr.Call read] } verify
                        } check,
                        Expr.Case { Value: Expr.Variable subject, Clauses.Count: >= 2 } choice]
                    }
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(input, map) || input.Name != arg.Name || subject.Name != map.Name
                || !entries.TryGetValue((initial.Function, 1), out int entry) || !TryResolveOrdinaryCallTarget(seed, out _)
                || !TryResolveOrdinaryCallTarget(verify, out _) || !IsBoundMapRead(read, map.Name)
                || ReadConsArgument(action, map.Name) is not { } effect
                || !entries.ContainsKey((producer.Function, 1)) || owner.IsDeclaredNative((producer.Function, 1))
                || (owner.layoutProbeSource ?? owner).ReadPrivateEntryFacts()?.ProvesMapResult((producer.Function, 1)) != true)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, (Atom Field, Expr.Call Convert, Expr.Call Call)>(MapKeyOrder);
            Atom? selector = null;
            foreach (var row in choice.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Body: Expr.Call
                        {
                            Module: not null, Arguments:
                    [Expr.Variable item, Expr.Call { Arguments: [Expr.Variable state] } convert]
                        } call
                    }
                    || ReadKeyedPattern(row) is not { Target: Pattern.Variable field } pattern
                    || !DistinctBindings(input, map, field) || field.Name != item.Name || map.Name != state.Name
                    || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(call, out _)
                    || selector is not null && pattern.Key.Name != selector.Name
                    || !arms.TryAdd(pattern.Value, (pattern.Payload, convert, call)))
                {
                    return false;
                }

                selector = pattern.Key;
            }

            int other = Label();
            var labels = arms.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int mismatch = Label();
            int badmatch = Label();
            owner.EmitNilTest(XRegisterTag, 0, other);
            EmitFrameAllocation(0, 0);
            EmitBranchCall(seed, location);
            EmitTailLocal(owner.LocalCallTarget(initial.Function, 1, entry), 1, 0);
            Mark(other);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(producer, location);
            EmitOwnedRecordHeap(2, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(effect.Suffix);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(effect.Prefix, 0);
            at = EmitBranchCall(effect.Call, at);
            at = EmitBoundMapRead(
                read,
                YRegisterTag,
                1,
                0,
                at
            );
            at = EmitBranchCall(verify, at);
            owner.EmitAtomTest(0, expected.Name, badmatch);
            EmitKnownMapFields(
                YRegisterTag,
                1,
                mismatch,
                (selector!, XRegisterTag, 0)
            );
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, mismatch);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, arms.Count * 2);
            foreach (var key in arms.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, labels[key]);
            }

            foreach (var (key, arm) in arms.Reverse())
            {
                Mark(labels[key]);
                EmitKnownMapFields(
                    YRegisterTag,
                    1,
                    mismatch,
                    (arm.Field, YRegisterTag, 0)
                );
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                var previous = EmitBranchCall(arm.Convert, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitBranchTail(arm.Call, 1, previous);
            }

            Mark(mismatch);
            if (CaseSourceLocation(choice) is { } line)
            {
                owner.EmitLine(line);
            }

            owner.Op(CaseEnd, YRegisterTag, 1);
            Mark(badmatch);
            EmitAccumulatorMatchFailure(
                check,
                verify,
                XRegisterTag,
                0
            );

            return true;
        }

        private sealed record ConsArgument(Expr.Call Call, Term Prefix, Term Suffix);

        private ConsArgument? ReadConsArgument(Expr expression, string name)
        {
            if (expression is not Expr.Call { Arguments: [var prefix, Expr.List { Items: [Expr.Variable head, ..] } list] } action
                || head.Name != name || !TryResolveOrdinaryCallTarget(action, out _)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term first)
                || !AttributeLiteral.TryNormalizeConstant(new Expr.List(list.Items.Skip(1).ToArray(), list.Tail), out Term rest))
            {
                return null;
            }

            return new(action, first, rest);
        }

        private BeamSourceLocation EmitConsArgument(
            ConsArgument action,
            int sourceTag,
            int? field,
            int expired,
            int kept,
            BeamSourceLocation previous
        )
        {
            EmitOwnedRecordHeap(2, sourceTag == XRegisterTag ? 1 : 0);
            if (field is int index)
            {
                owner.EmitTuplePart(0, index, 0);
            }

            owner.Op(PutList, sourceTag, 0);
            owner.LiteralOperand(action.Suffix);
            owner.Operand(XRegisterTag, 1);
            if (expired > 0)
            {
                EmitRangeTrim(expired, kept);
            }

            owner.EmitConstant(action.Prefix, 0);

            return EmitBranchCall(action.Call, previous);
        }

        private static bool IsNullaryClosureArgument(FunctionDefinition caller, Expr.Call site)
        {
            if (site.Arguments[0] is Expr.Fun { Clauses: [{ Patterns: [] }, ..] } or Expr.FunctionReference { Arity: 0 })
            {
                return true;
            }

            return site.Arguments[0] is Expr.Variable target && caller.Clauses.Any(clause =>
                clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable binding,
                        Value: Expr.Fun { Clauses: [{ Patterns: [] }, ..] }
                    },
                        Expr.Call last]
                } && binding.Name == target.Name && ReferenceEquals(last, site));
        }

        private bool TryEmitCaughtCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity != 1 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }]
                || !DistinctBindings(input))
            {
                return false;
            }

            return body switch
            {
                Expr.Sequence { Items: [Expr.Call { Arguments: [] } before, Expr.Case dispatch] } =>
                    TryEmitCaughtCallback(
                        function,
                        input.Name,
                        before,
                        dispatch
                    ),
                Expr.Case choice => TryEmitNestedCatchDispatch(input.Name, choice),
                _ => false
            };
        }

        private bool TryEmitCaughtCallback(
            FunctionDefinition function,
            string binding,
            Expr.Call before,
            Expr.Case dispatch
        )
        {
            if (dispatch is not
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag },
                        Expr.Apply { Function: Expr.Variable target, Arguments: [] } apply]
                        }
                    },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, var ignored] }],
                        Body: Expr.Call finish
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom fail }, Pattern.Variable reason] }],
                        Body: Expr.Sequence { Items: [var reportReason, Expr.Call terminate] }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Variable any],
                        Body: Expr.Sequence { Items: [var reportOther, Expr.Call other] }
                    }]
                }
                || target.Name != binding || !TryResolveOrdinaryCallTarget(before, out _)
                || success.Name != tag.Name || fail.Name == success.Name || !IsWildcard(ignored)
                || !DistinctBindings(reason) || !DistinctBindings(any) || reason.Name == binding || any.Name == binding
                || ReadConsArgument(reportReason, reason.Name) is not { } first
                || ReadConsArgument(reportOther, any.Name) is not { } second
                || new[] { finish, terminate, other }.Any(call => call is not
                { Arguments: [], Module: null, DynamicRemote: false } || !entries.ContainsKey((call.Function, 0))))
            {
                return false;
            }

            int landing = Label();
            int accepted = Label();
            int rejected = Label();
            int fallback = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(before, location);
            EnterCatch(1, landing);
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            // Keep the arity check unless all incoming edges supply a fun/0.
            bool added = HasOnlyLocalCalls(function, 1, IsNullaryClosureArgument) && owner.provenCallbackSites.Add(apply);

            EmitFunctionValueCallOpcode(apply);
            if (added)
            {
                owner.provenCallbackSites.Remove(apply);
            }

            EmitTaggedRegisterResult(tag);
            EndCatch(1, landing);
            EmitTupleArityGuard(0, 2, fallback);
            owner.EmitTuplePart(0, 0, 1);
            if (TermOrder.Compare(fail, success, exact: true) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    fallback,
                    fail.Name,
                    rejected,
                    success.Name,
                    accepted
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    fallback,
                    success.Name,
                    accepted,
                    fail.Name,
                    rejected
                );
            }

            Mark(accepted);
            Tail(finish);
            Mark(rejected);
            EmitConsArgument(
                first,
                XRegisterTag,
                1,
                0,
                2,
                at
            );
            Tail(terminate);
            Mark(fallback);
            EmitConsArgument(
                second,
                XRegisterTag,
                null,
                0,
                2,
                at
            );
            Tail(other);

            return true;

            void Tail(Expr.Call call) =>
                EmitTailLocal(owner.LocalCallTarget(call.Function, 0, entries[(call.Function, 0)]), 0, 2);
        }

        private bool TryEmitNestedCatchDispatch(string binding, Expr.Case choice)
        {
            if (choice is not
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag },
                        Expr.Call { Arguments: [Expr.Variable argument, var extra] } producer]
                        }
                    },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom accepted }, Pattern.Variable value] }],
                        Body: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable use] } transform },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom rejected }, var ignored] }],
                                Body: Expr.Sequence { Items: [var report, Expr.Call exit] }
                            },
                            { Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable identity }]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom other }, var skipped, Pattern.Variable detail] }],
                        Body: Expr.Sequence { Items: [var log, Expr.Call { Arguments: [Expr.Variable payload] } forward, Expr.Call abort] }
                    }]
                }
                || !DistinctBindings(value, result) || !DistinctBindings(detail)
                || argument.Name != binding || value.Name == binding || result.Name == binding || detail.Name == binding
                || !IsWildcard(ignored) || !IsWildcard(skipped) || tag.Name != accepted.Name
                || payload.Name != detail.Name || identity.Name != result.Name || use.Name != value.Name
                || !AttributeLiteral.TryNormalizeConstant(extra, out Term suffix)
                || !TryResolveOrdinaryCallTarget(producer, out _) || !TryResolveOrdinaryCallTarget(transform, out _)
                || !TryResolveOrdinaryCallTarget(forward, out _)
                || ReadConsArgument(log, binding) is not { } first || ReadConsArgument(report, binding) is not { } second
                || !KnownFailure(exit, out Term failureReason) || !KnownFailure(abort, out Term abortReason))
            {
                return false;
            }

            // The handlers have disjoint extents. Allocate tokens from the upper
            // end and reuse the expired outer token for the long tuple's payload.
            int outer = Label();
            int longArm = Label();
            int shortArm = Label();
            int inner = Label();
            int done = Label();
            int mismatch = Label();
            EmitFrameAllocation(1, 3);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            EnterCatch(2, outer);
            owner.EmitConstant(suffix, 1);
            var at = EmitBranchCall(producer, location);
            EmitTaggedRegisterResult(tag);
            EndCatch(2, outer);
            owner.Op(IsTuple, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                shortArm,
                3,
                longArm,
                mismatch
            );

            Mark(longArm);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 2, 2);
            owner.EmitAtomTest(1, other.Name, mismatch);
            var previous = EmitConsArgument(
                first,
                YRegisterTag,
                null,
                2,
                1,
                at
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            previous = EmitBranchCall(forward, previous);
            owner.EmitConstant(abortReason, 0);
            EmitBranchTail(abort, 0, previous);

            Mark(shortArm);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, accepted.Name, mismatch);
            owner.EmitTuplePart(0, 1, 0);
            EnterCatch(1, inner);
            at = EmitBranchCall(transform, at);
            EndCatch(1, inner);
            owner.EmitCatchTagTest(0, rejected.Name, done);
            at = EmitConsArgument(
                second,
                YRegisterTag,
                null,
                3,
                0,
                at
            );
            owner.EmitConstant(failureReason, 0);
            EmitBranchTail(exit, 0, at);
            Mark(done);
            owner.EmitFrameReturn(3);
            Mark(mismatch);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool KnownFailure(Expr.Call call, out Term reason)
            {
                reason = Nil.Value;

                return call.Arguments is [var item] && IsControlTransfer(call.Function, 1)
                    && TryResolveOrdinaryCallTarget(call, out var module, true) && module == ErlangModuleNames.Module
                    && AttributeLiteral.TryNormalizeConstant(item, out reason);
            }
        }

        private sealed record ProjectedListArm(
            Expr.Call First,
            List<(int Destination, Term Value)> Arguments,
            Expr.Call? Second,
            Term?[] Prefix,
            Term Suffix
        );

        private bool TryEmitProjectedListArms(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable left, Pattern.Literal selector] },
                            Pattern.Variable state
                        ],
                    Body: Expr.List single
                },
                {
                    Guard: null,
                    Patterns: [
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom other }, Pattern.Variable first, Pattern.Variable second] },
                            Pattern.Variable context
                        ],
                    Body: Expr.List both
                }
                ]
                || !tag.Equals(other) || selector.Value is not (Atom or Integer)
                || !DistinctBindings(left, state) || !DistinctBindings(first, second, context)
                || ReadProjectedListArm(
                    single,
                    left,
                    state,
                    null
                ) is not { } shortArm
                || ReadProjectedListArm(
                    both,
                    first,
                    context,
                    second
                ) is not { } longArm)
            {
                return false;
            }

            // The tag check proves both extractions total. Neither clause
            // needs the tuple itself after the shared discriminator.
            int fallback = Label();
            EmitDetailRecordTest(
                0,
                3,
                tag,
                failure
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(selector.Value);
            EmitProjectedListArm(shortArm);
            Mark(fallback);
            EmitProjectedListArm(longArm);

            return true;
        }

        private ProjectedListArm? ReadProjectedListArm(
            Expr.List list,
            Pattern.Variable first,
            Pattern.Variable state,
            Pattern.Variable? second
        )
        {
            Expr.Call? initial = null;
            Expr.Call? final = null;
            var arguments = new List<(int Destination, Term Value)>();
            var prefix = new List<Term?>();
            int last = -1;
            foreach (Expr item in list.Items)
            {
                if (item is not Expr.Call call)
                {
                    if (!TryFoldSourceConstant(item, out var value))
                    {
                        return null;
                    }

                    prefix.Add(value);
                    continue;
                }

                if (final is not null || !TryResolveOrdinaryCallTarget(call, out var module)
                    || call.Arguments.Count >= FirstReservedXRegister)
                {
                    return null;
                }

                if (initial is null)
                {
                    if (call.Arguments is not [Expr.Variable key, Expr.Variable env, ..]
                        || key.Name != first.Name || env.Name != state.Name)
                    {
                        return null;
                    }

                    for (int index = 2; index < call.Arguments.Count; index++)
                    {
                        if (!TryFoldSourceConstant(call.Arguments[index], out var argument))
                        {
                            return null;
                        }

                        arguments.Add((index, argument));
                    }

                    initial = call with { Module = module };
                }
                else
                {
                    if (second is null || !MatchesVariables(call.Arguments, second, state))
                    {
                        return null;
                    }

                    final = call with { Module = module };
                }

                last = prefix.Count;
                prefix.Add(null);
            }

            if (initial is null || second is not null && final is null
                || !AttributeLiteral.TryNormalizeConstant(new Expr.List(list.Items.Skip(last + 1).ToArray(), list.Tail), out Term suffix))
            {
                return null;
            }

            return new ProjectedListArm(
                initial,
                arguments,
                final,
                prefix.Take(last + 1).ToArray(),
                suffix
            );
        }

        private bool TryEmitProjectedConsArms(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not { Count: >= 1 and <= 3 } rows
                || rows[^1] is not
                {
                    Guard: null,
                    Patterns: [
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                        Pattern.Variable context
                    ],
                    Body: Expr.List list
                }
                || !DistinctBindings(head, tail, context)
                || ReadProjectedListArm(
                    list,
                    head,
                    context,
                    tail
                ) is not { } pair)
            {
                return false;
            }

            // Distinct constructor classes can be selected in Core order.
            // Keep the original argument intact along the non-cons edge.
            int index = 0;
            Atom? tag = null;
            Expr.Call? relay = null;
            if (rows[0] is
                {
                    Guard: null,
                    Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable payload] },
                        Pattern.Variable state
                    ],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                }
                && recur.Function == function.Name && DistinctBindings(payload, state)
                && MatchesVariables(recur.Arguments, payload, state))
            {
                tag = key;
                relay = recur;
                index++;
            }

            bool empty = false;
            ProjectedListArm? single = null;
            if (index < rows.Count - 1)
            {
                if (rows[index] is { Guard: null, Patterns: [var nil, Pattern.Variable _], Body: var result }
                    && IsEmptyListPattern(nil) && ReadLocalSingletonArgument(result) is Nil)
                {
                    empty = true;
                }
                else if (rows[index] is
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item], Tail: null }, Pattern.Variable env],
                    Body: Expr.List body
                } && DistinctBindings(item, env))
                {
                    single = ReadProjectedListArm(
                        body,
                        item,
                        env,
                        null
                    );
                }

                if (!empty && single is null)
                {
                    return false;
                }

                index++;
            }

            if (index != rows.Count - 1)
            {
                return false;
            }

            Term? literal = ReadRelayedListContext(function, relay);
            int other = tag is null && !empty ? failure : Label();
            owner.EmitNonemptyList(0, other);
            if (single is not null)
            {
                int many = Label();
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                owner.EmitNilTest(XRegisterTag, 0, many);
                EmitProjectedListArm(single);
                Mark(many);
            }

            EmitProjectedListArm(pair, single is null, literal);
            if (other != failure)
            {
                Mark(other);
            }

            if (tag is not null)
            {
                int nilCase = empty ? Label() : failure;
                if (empty)
                {
                    owner.Op(IsTuple, LabelTag, nilCase);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitDetailRecordTest(
                    0,
                    2,
                    tag,
                    failure,
                    empty ? TupleTypeBits : 0
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entries[(function.Name, 2)]), 2, null);
                if (empty)
                {
                    Mark(nilCase);
                }
            }

            if (empty)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private Term? ReadRelayedListContext(FunctionDefinition function, Expr.Call? relay)
        {
            // The caller has proved that the relay preserves the input.
            // Every other incoming path must agree on one literal.
            Term? literal = null;

            return HasClosedRelayedInputs(function, 1, Accept) ? literal : null;

            bool Accept(FunctionDefinition caller, Expr.Call call, int column)
            {
                if (ReferenceEquals(call, relay))
                {
                    return true;
                }

                if (ReadLocalSingletonArgument(call.Arguments[column]) is not { } value
                    || literal is not null && !literal.Equals(value))
                {
                    return false;
                }

                literal = value;

                return true;
            }
        }

        private bool HasOnlyUnaryListElements(FunctionDefinition function, Expr.Call recur)
        {
            // Trace the source through closed callers. A successful iteration
            // transfers only the tail, so the proof holds inductively.
            bool seeded = false;

            return HasClosedRelayedInputs(function, 0, Accept) && seeded;

            bool Accept(FunctionDefinition caller, Expr.Call site, int column)
            {
                if (ReferenceEquals(site, recur))
                {
                    return true;
                }

                if (IsNilExpression(site.Arguments[column]))
                {
                    seeded = true;

                    return true;
                }

                if (site.Arguments[column] is not Expr.List { Tail: null } list)
                {
                    return false;
                }

                foreach (var item in list.Items)
                {
                    if (ReadFunctionArgument(item) is { Arity: 1 })
                    {
                        continue;
                    }

                    if (item is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard
                        || !caller.Clauses.Any(row => row.Body is Expr.Sequence sequence && HasUnshadowedInvocation(row, site)
                            && sequence.Items.TakeWhile(value => !LocalFunctionEntries.Walk(value).Any(x => ReferenceEquals(x, site)))
                                .Any(value => value is Expr.Match { Pattern: Pattern.Variable name, Value: var source }
                                    && name.Name == variable.Name && ReadFunctionArgument(source) is { Arity: 1 })))
                    {
                        return false;
                    }
                }

                seeded = true;

                return true;
            }
        }

        private bool TryEmitUnaryMapperCall(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.StaticListClosureTarget is not null || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable cursor }, Pattern.Variable captured],
                    Body: Expr.List
                    {
                        Items: [Expr.Apply { Function: Expr.Variable target, Arguments: [Expr.Variable argument] } apply],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }, ..
            ]
                || !DistinctBindings(head, cursor, captured)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, cursor, captured)
                || !(function.Clauses is [_, { Guard: null, Patterns: [Pattern.Variable finish, _], Body: Expr.Variable returned }]
                        && returned.Name == finish.Name && !IsWildcard(finish)
                    || function.Clauses is [_, { Guard: null, Patterns: [var nil, _], Body: var empty }, { Guard: null, Body: Expr.Call }]
                        && IsEmptyListPattern(nil) && ReadLocalSingletonArgument(empty) is Nil))
            {
                return false;
            }

            bool invokeHead = target.Name == head.Name && argument.Name == captured.Name;
            if (!invokeHead && (target.Name != captured.Name || argument.Name != head.Name))
            {
                return false;
            }

            // The input cell dies at extraction. Only the cursor and capture
            // cross the application. An unproven callback must keep call_fun
            // so that badfun and badarity remain observable at this site.
            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            if (invokeHead)
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }

            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            bool proven = invokeHead && HasOnlyUnaryListElements(function, recur);
            if (proven)
            {
                owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
            }
            else
            {
                owner.Op(CallFun, BeamWire.UnsignedTag, 1);
            }

            RestoreListContinuation(null, false);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            Call(null, recur.Function, 2);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            if (proven)
            {
                Mark(done);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitRecursiveListMappingEnd(function, done);
            }

            return true;
        }

        private bool TryEmitDeferredMapperList(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.Clauses is not
                [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }, Pattern.Variable context],
                    Guard: null,
                    Body: Expr.List
                    {
                        Items: [Expr.List { Items: [var prefix, Expr.Call map], Tail: null }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }, ..
                ]
                || !DistinctBindings(head, rest, context) || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, rest, context) || !MatchesVariables(map.Arguments, head, context)
                || !TryResolveOrdinaryCallTarget(map, out var module)
                || function.Clauses is not [
                    _,
                { Guard: null, Patterns: [var nil, _], Body: var empty },
                { Guard: null, Body: Expr.Call }
                ]
                || !IsEmptyListPattern(nil) || ReadLocalSingletonArgument(empty) is not Nil)
            {
                return false;
            }

            // Only sink constructors with total operands. All effectful work
            // stays before recursion, including any failure of the mapper.
            Term[]? outer = null;
            Term[]? inner = null;
            if (!TryFoldSourceConstant(prefix, out var literal))
            {
                if (prefix is not Expr.List { Items.Count: >= 2, Tail: null } list
                    || list.Items[^1] is not Expr.List { Items.Count: > 0, Tail: Expr.Variable capture } nested
                    || capture.Name != context.Name
                    || ReadConstantArguments(list.Items.SkipLast(1)) is not { } leading
                    || ReadConstantArguments(nested.Items) is not { } trailing)
                {
                    return false;
                }

                outer = leading;
                inner = trailing;
            }

            Term? known = outer is null ? ReadRelayedListContext(function, recur) : null;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(2, known is null ? 2 : 1);
            if (known is null)
            {
                SaveOutgoingX(1, 1);
            }

            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var prior = EmitBranchCall(map with { Module = module }, location);
            RestoreListContinuation(known, outer is not null);
            EmitBranchCall(recur, prior);

            int cells = outer is null ? 3 : 4 + outer.Length + inner!.Length;
            owner.Op(TestHeap, BeamWire.UnsignedTag, cells * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            if (outer is null)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
                EmitBranchCons(() => owner.LiteralOperand(literal!), 1, 1);
            }
            else
            {
                // Start with the innermost tail. The next two independent
                // cons cells occupy distinct X registers until the join.
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(inner![^1]);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                for (int i = inner!.Length - 2; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(inner![i]), 1, 1);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
                foreach (var value in outer.Reverse())
                {
                    EmitBranchCons(() => owner.LiteralOperand(value), 1, 1);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(outer is null ? 1 : 2);
            EmitRecursiveListMappingEnd(function, done);

            return true;
        }

        private void RestoreListContinuation(Term? knownContext, bool keepContext)
        {
            if (knownContext is null && !keepContext)
            {
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
                TrimConsumedInput(1);
                owner.MoveToX0(XRegisterTag, 2);

                return;
            }

            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (knownContext is null)
            {
                ReloadOutgoingY(1, 1);
            }
            else
            {
                owner.EmitConstant(knownContext, 1);
            }
        }

        private void EmitProjectedListArm(ProjectedListArm arm, bool splitInFrame = false, Term? knownContext = null)
        {
            // A length test consumes the tail before frame placement.
            // Otherwise split directly into the call and continuation slots.
            int saved = arm.Second is null ? 0 : knownContext is null ? 2 : 1;
            EmitFrameAllocation(splitInFrame ? 2 : 3, saved);
            if (splitInFrame)
            {
                if (knownContext is null)
                {
                    SaveOutgoingX(1, 1);
                }

                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.EmitOrderedTailMoves([], arm.Arguments);
            }
            else
            {
                if (arm.Second is not null)
                {
                    SaveOutgoingX(0, 0);
                    if (knownContext is null)
                    {
                        SaveOutgoingX(1, 1);
                    }
                }

                owner.EmitOrderedTailMoves([(0, 2)], arm.Arguments);
            }

            var prior = EmitBranchCall(arm.First, location);
            if (arm.Second is { } second)
            {
                RestoreListContinuation(knownContext, false);
                saved = 1;
                EmitBranchCall(second, prior);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, arm.Prefix.Length * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = arm.Prefix.Length - 1; index >= 0; index--)
            {
                bool last = index == arm.Prefix.Length - 1;
                owner.instructions.WriteByte(PutList);
                if (arm.Prefix[index] is { } constant)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(last ? XRegisterTag : YRegisterTag, 0);
                }

                if (last)
                {
                    owner.LiteralOperand(arm.Suffix);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitFrameReturn(saved);
        }

        private sealed record LengthListArm(
            LengthField Field,
            Term[] Prefix,
            Expr.Call Tail
        );

        private bool TryEmitLengthListArms(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable length,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Length, DynamicRemote: false,
                                Arguments: [Expr.Variable source]
                            } measure
                        },
                            Expr.If { Clauses: var rows }
                        ]
                    }
                }]
                || !DistinctBindings(input, length) || source.Name != input.Name
                || !owner.ResolvesErlangBif(measure) || rows.Count < 2
                || rows[^1] is not { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } })
            {
                return false;
            }

            Expr last = rows[^1].Body;
            if (last is Expr.Block block)
            {
                last = block.Body;
            }

            if (last is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable bound,
                        Value: Expr.Fun { SelfName: null } callback
                    },
                        Expr.Call { Module: null, DynamicRemote: false } fallback
                    ]
                }
                || !DistinctBindings(input, length, bound)
                || !HasClosureInputs(callback, [input, length])
                || !MatchesVariables(
                    fallback.Arguments,
                    bound,
                    input,
                    length
                )
                || !entries.TryGetValue((fallback.Function, fallback.Arguments.Count), out int target))
            {
                return false;
            }

            // Successful length/1 returns a bounded nonnegative integer.
            // Each failed strict upper bound narrows the next arm from below.
            var arms = new List<LengthListArm>();
            long lower = 0;
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Less, Left: Expr.Variable value,
                            Right: Expr.Literal { Value: Integer limit }
                        },
                        Body: Expr.List
                        {
                            Items.Count: > 0,
                            Tail: Expr.Call { Arguments: [Expr.Variable argument] } map
                        } list
                    }
                    || value.Name != length.Name || argument.Name != input.Name
                    || limit.Value <= lower || limit.Value > ListLengthTypeMaximum
                    || !TryResolveOrdinaryCallTarget(map, out var module)
                    || ReadConstantArguments(list.Items.SkipLast(1)) is not { } prefix)
                {
                    return false;
                }

                if (ReadLengthField(list.Items[^1], length, (long)limit.Value) is not { } field)
                {
                    return false;
                }

                lower = field.Limit;
                arms.Add(new(field, prefix, map with { Module = module }));
            }

            owner.EmitCallLine(measure, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            lower = 0;
            foreach (var arm in arms)
            {
                int next = Label();
                EmitLengthLimit(arm.Field.Limit, lower, next);
                EmitLengthListArm(arm, lower, CallLocation(measure, location));
                Mark(next);
                lower = arm.Field.Limit;
            }

            // The final arm is a tail transfer. Neither the list nor its
            // length crosses a call, but both must survive closure allocation.
            owner.EmitClosureAllocation(0, 2, 1);
            EmitGeneralClosure(callback, heapChecked: true, destination: 2);
            owner.EmitOrderedTailMoves([(0, 2), (1, 0), (2, 1)], []);
            EmitTailLocal(owner.LocalCallTarget(fallback.Function, 3, target), 3, null);

            return true;
        }

        private void EmitLengthListArm(LengthListArm arm, long lower, BeamSourceLocation at)
        {
            EmitLengthField(
                arm.Field,
                lower,
                ref at,
                0
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(arm.Tail, at);
            owner.Op(TestHeap, BeamWire.UnsignedTag, (arm.Prefix.Length + 1) * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            foreach (var value in arm.Prefix.Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(value), 0, 0);
            }

            owner.EmitFrameReturn(1);
        }

        private sealed record LengthField(long Limit, Expr.Bits? Binary, List<BinaryConstructionSegment>? Segments);

        private LengthField? ReadLengthField(Expr item, Pattern.Variable length, long limit)
        {
            List<BinaryConstructionSegment>? segments = null;
            Expr.Bits? binary = item as Expr.Bits;
            if (binary is not null)
            {
                if (binary.Segments.Count == 0 || binary.Segments.Any(segment =>
                    segment.Type != BitSegmentTypes.Integer || FixedSize(segment) is not > 0
                    || segment.Value is not (Expr.Literal { Value: Integer } or Expr.Variable)))
                {
                    return null;
                }

                segments = ReadBinaryConstruction(binary);
                if (segments.Count == 0 || segments.Any(segment => segment.Size is not Expr.Literal
                    || segment.Bytes is null && segment.Value is not Expr.Literal { Value: Integer }
                        && (segment.Value is not Expr.Variable read || read.Name != length.Name)))
                {
                    return null;
                }
            }
            else if (item is not Expr.Variable size || size.Name != length.Name)
            {
                return null;
            }

            return new LengthField(limit, binary, segments);
        }

        private BeamSourceLocation EmitConvertedByteSize(Expr.Call convert, Expr.Call measure, BeamSourceLocation at)
        {
            var previous = EmitBranchCall(convert with { Module = ErlangModuleNames.Module }, at);
            owner.EmitCallLine(measure, previous);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.ByteSize, 1));
            owner.EmitTypedRegister(0, MatchableTypeBits);
            owner.Operand(XRegisterTag, 1);

            return CallLocation(measure, previous);
        }

        private void EmitLengthLimit(long limit, long lower, int next)
        {
            owner.Op(IsGreaterOrEqual, LabelTag, next);
            owner.LiteralOperand(Term.I(limit - 1));
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                lower,
                ListLengthTypeMaximum
            );
        }

        private void EmitLengthField(
            LengthField arm,
            long lower,
            ref BeamSourceLocation at,
            int heapWords
        )
        {
            if (arm.Segments is { } segments)
            {
                owner.EmitArithmeticLine(arm.Binary!.SourceLine, ref at);
                owner.BeginBinaryConstruction(
                    0,
                    2,
                    BinaryConstructionResultUnit(segments),
                    1,
                    segments.Count,
                    heapWords
                );
                foreach (var segment in segments)
                {
                    if (EmitBinaryConstructionSegment(segment))
                    {
                        continue;
                    }

                    if (segment.Value is Expr.Literal constant)
                    {
                        owner.LiteralOperand(constant.Value);
                    }
                    else
                    {
                        owner.EmitTypedRegister(
                            1,
                            IntegerTypeBits,
                            lower,
                            arm.Limit - 1
                        );
                    }

                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }
        }

        private sealed record ByteListArm(
            LengthField Field,
            Term?[] Items
        );

        private bool TryEmitByteListArms(FunctionDefinition function)
        {
            Pattern.Variable input;
            Expr body;
            Expr.Call? recur = null;
            if (function.Clauses is [{ Guard: null, Patterns: [Pattern.Variable variable] } single])
            {
                input = variable;
                body = single.Body;
            }
            else if (function.Clauses is [
            {
                Guard: null,
                Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                Body: Expr.List
                {
                    Items: [var step],
                    Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } again
                }
            },
            {
                Guard: null, Patterns: [Pattern.Variable last], Body: Expr.Variable result
            }]
                && function.IsRecursiveListMapper && DistinctBindings(head, rest)
                && again.Function == function.Name && next.Name == rest.Name
                && last.Name == result.Name && !IsWildcard(last))
            {
                input = head;
                body = step;
                recur = again;
            }
            else
            {
                return false;
            }

            if (body is Expr.Block block)
            {
                body = block.Body;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable bytes,
                        Value: Expr.Call
                        {
                            DynamicRemote: false,
                            Function: AutoImportNames.ListToBinary or AutoImportNames.IolistToBinary,
                            Arguments: [Expr.Variable source]
                        } convert
                    },
                        Expr.Match
                    {
                        Pattern: Pattern.Variable size,
                        Value: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.ByteSize,
                            Arguments: [Expr.Variable binary]
                        } measure
                    },
                        Expr.If { Clauses: var rows }
                    ]
                }
                || !DistinctBindings(input, bytes, size)
                || recur is { Arguments: [Expr.Variable pending] } && (pending.Name == bytes.Name || pending.Name == size.Name)
                || source.Name != input.Name || binary.Name != bytes.Name
                || !owner.ResolvesErlangBif(convert) || !owner.ResolvesErlangBif(measure)
                || rows.Count < 2 || rows[^1] is not
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.List
                    {
                        Items: var prefix,
                        Tail: Expr.Call { Arguments: [Expr.Variable data, Expr.Literal argument] } fallback
                    }
                }
                || data.Name != bytes.Name || !TryResolveOrdinaryCallTarget(fallback, out var module)
                || ReadConstantArguments(prefix) is not { Length: > 0 } constants)
            {
                return false;
            }

            var arms = new List<ByteListArm>();
            long lower = 0;
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Less, Left: Expr.Variable read,
                            Right: Expr.Literal { Value: Integer limit }
                        },
                        Body: Expr.List { Items: var items, Tail: Expr.Variable tail }
                    }
                    || read.Name != size.Name || tail.Name != bytes.Name
                    || limit.Value <= lower || limit.Value > ListLengthTypeMaximum)
                {
                    return false;
                }

                var values = new Term?[items.Count];
                LengthField? field = null;
                for (int i = 0; i < items.Count; i++)
                {
                    if (TryFoldSourceConstant(items[i], out var value))
                    {
                        values[i] = value;
                    }
                    else if (field is not null || (field = ReadLengthField(items[i], size, (long)limit.Value)) is null)
                    {
                        return false;
                    }
                }

                if (field is null)
                {
                    return false;
                }

                arms.Add(new(field, values));
                lower = field.Limit;
            }

            int done = recur is null ? 0 : Label();
            int join = recur is null ? 0 : Label();
            if (recur is null)
            {
                EmitFrameAllocation(1, 0);
            }
            else
            {
                // Keep the remaining input live while the body evaluates.
                // The result slot is uninitialized until a branch completes.
                owner.EmitNonemptyList(0, done);
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 1);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
            }

            var measured = EmitConvertedByteSize(convert, measure, location);
            lower = 0;
            foreach (var arm in arms)
            {
                int next = Label();
                EmitLengthLimit(arm.Field.Limit, lower, next);
                var at = measured;
                int words = ConsHeapWords * arm.Items.Length;
                if (arm.Field.Segments is null)
                {
                    owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                }
                else
                {
                    EmitLengthField(
                        arm.Field,
                        lower,
                        ref at,
                        words
                    );
                }

                foreach (var item in arm.Items.Reverse())
                {
                    if (item is null)
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                    }
                    else
                    {
                        EmitBranchCons(() => owner.LiteralOperand(item), 0, 0);
                    }
                }

                if (recur is null)
                {
                    owner.EmitFrameReturn(0);
                }
                else
                {
                    SaveOutgoingX(0, 0);
                    owner.Op(Jump, LabelTag, join);
                }

                Mark(next);
                lower = arm.Field.Limit;
            }

            owner.EmitConstant(argument.Value, 1);
            EmitBranchCall(fallback with { Module = module }, measured);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords * constants.Length);
            owner.Operand(BeamWire.UnsignedTag, 1);
            foreach (var item in constants.Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(item), 0, 0);
            }

            if (recur is null)
            {
                owner.EmitFrameReturn(0);

                return true;
            }

            SaveOutgoingX(0, 0);
            Mark(join);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            TrimConsumedInput(1);
            owner.EmitLine(location);
            Call(null, recur.Function, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record GuardedBitTail(
            Expr.Binary Shift,
            Expr.Bits Binary,
            List<BinaryConstructionSegment> Segments,
            Expr.Call Exit,
            List<Atom> Tags
        );

        private GuardedBitTail? ReadGuardedBitTail(Expr.If choice, Pattern.Variable field)
        {
            if (choice.Clauses is not [_,
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.ShiftRight, Left: Expr.Variable source,
                            Right: Expr.Literal { Value: Integer amount }
                        } shift,
                        Right: Expr.Literal { Value: Integer zero }
                    },
                    Body: Expr.Bits { Segments: [{ Type: BitSegmentTypes.Integer, Value: Expr.Variable value } segment] } bits
                }, var fallback]
                || source.Name != field.Name || value.Name != field.Name || zero.Value != 0
                || FixedSize(segment) is not int size || size <= 0 || amount.Value != size * segment.Unit
                || ReadTaggedExit(fallback.Body, field.Name) is not { } error
                || !TryResolveOrdinaryCallTarget(error.Call, out var module, allowControlTransfer: true) || module != ErlangModuleNames.Module)
            {
                return null;
            }

            var segments = ReadBinaryConstruction(bits);
            if (segments is not [{ Bytes: null, Size: Expr.Literal }])
            {
                return null;
            }

            return new GuardedBitTail(
                shift,
                bits,
                segments,
                error.Call,
                error.Tags
            );
        }

        // Failure of the shift is guard failure. Only its successful edge
        // establishes integer operands for the test and the construction.
        private void EmitGuardedBitTail(
            GuardedBitTail plan,
            int rejected,
            int words,
            BeamSourceLocation previous
        )
        {
            owner.Op(GcBifTwo, LabelTag, rejected);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Shift.Operator, 2));
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(((Expr.Literal)plan.Shift.Right).Value);
            owner.Operand(XRegisterTag, 2);
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(Term.I(0));
            owner.EmitArithmeticLine(plan.Binary.SourceLine, ref previous);
            owner.BeginBinaryConstruction(
                0,
                2,
                BinaryConstructionResultUnit(plan.Segments),
                1,
                plan.Segments.Count,
                words
            );
            var segment = plan.Segments[0];
            EmitBinaryConstructionSegment(segment);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
        }

        // Each call consumes a field of the same tuple. The first element/2
        // can fail before allocation. Only its normal edge proves a lower
        // bound for subsequent reads, even across a clobbering call.
        private bool TryEmitTupleFieldCallList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.List { Items.Count: > 0 } list
                }] || IsWildcard(input))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { input.Name };
            var prefix = new List<Term>();
            var calls = new List<(Expr.Call Read, int Index, Expr.Call Apply)>();
            // The successful element/2 at the first decision proves the
            // minimum width on both outgoing edges. Do not hoist a later
            // element failure or the conditional tail call above a producer.
            if (list.Items.Count >= 2 && list.Items.Count < FirstReservedXRegister
                && list.Tail is { } tail && ReadChoice(list.Items[0]) is { } flag
                && ReadChoice(tail) is { } suffix && suffix.Position == flag.Position
                && TryFoldSourceConstant(flag.Equal, out var equal)
                && TryFoldSourceConstant(flag.Other, out var other)
                && flag.Decision.Clauses.Count == 2 && IsNilExpression(suffix.Equal))
            {
                var bitTail = ReadGuardedBitTail(suffix.Decision, suffix.Field);
                var terminal = suffix.Other as Expr.Call;
                if (bitTail is null && (suffix.Decision.Clauses.Count != 2 || terminal is null
                    || !MatchesVariables(terminal.Arguments, suffix.Field) || !TryResolveOrdinaryCallTarget(terminal, out _)))
                {
                    return false;
                }

                int first = 1;
                while (first < list.Items.Count && AttributeLiteral.TryNormalizeConstant(list.Items[first], out var literal))
                {
                    prefix.Add(literal);
                    first++;
                }

                if (first == list.Items.Count)
                {
                    return false;
                }

                var sized = ReadSizedField(list.Items[first]);
                if (sized is { } checkedField)
                {
                    if (checkedField.Index > flag.Position)
                    {
                        return false;
                    }

                    first++;
                }

                foreach (var item in list.Items.Skip(first))
                {
                    if (!ReadField(item) || calls[^1].Index > flag.Position)
                    {
                        return false;
                    }
                }

                if (bitTail is not null && (sized is null || calls.Count != 0))
                {
                    return false;
                }

                // Literals are materialized only by put_list. A checked binary
                // must survive until after the tail call, even on its own.
                // With no later producer the binary cannot share the
                // tuple's slot until the suffix has been projected.
                int resultSlots = bitTail is null ? Math.Max(1, calls.Count) : 0;
                int width = resultSlots + (sized.HasValue ? 2 : 1);
                int tupleSlot = width - 1;
                int flagSlot = tupleSlot - 1;
                int alternative = Label();
                int ready = Label();
                int present = Label();
                owner.EmitCallLine(flag.Read, location);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
                owner.LiteralOperand(Term.I(flag.Position));
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitFrameAllocation(2, width);
                EmitFrameInitialization(0, tupleSlot);
                SaveOutgoingX(0, tupleSlot);
                EmitExactInput(1, flag.Key, alternative);
                StoreFlag(equal);
                owner.Op(Jump, LabelTag, ready);
                Mark(alternative);
                StoreFlag(other);
                Mark(ready);

                // Keep the source in X0 for the first argument. At each
                // subsequent call project before saving the previous result.
                var marker = CallLocation(flag.Read, location);
                int failed = 0;
                if (sized is { } field)
                {
                    failed = Label();
                    owner.EmitTuplePart(0, field.Index - 1, 0);
                    marker = EmitConvertedByteSize(field.Convert, field.Measure, marker);
                    // A guarded bit construction never calls out on the
                    // success path, so the measured value stays in X0.
                    if (bitTail is null)
                    {
                        SaveOutgoingX(0, 0);
                    }

                    owner.Op(ExactEqualTest, LabelTag, failed);
                    owner.EmitTypedRegister(
                        1,
                        IntegerTypeBits,
                        0,
                        OtpSizeUpperBound
                    );
                    owner.LiteralOperand(field.Length);
                    int next = calls.Count == 0 ? suffix.Position : calls[0].Index;
                    owner.EmitTuplePart(
                        tupleSlot,
                        next - 1,
                        bitTail is null ? 0 : 1,
                        YRegisterTag
                    );
                }
                else
                {
                    owner.EmitTuplePart(0, calls[0].Index - 1, 0);
                }

                for (int i = 0; i < calls.Count; i++)
                {
                    marker = EmitBranchCall(calls[i].Apply, marker);
                    int position = i + 1 < calls.Count ? calls[i + 1].Index : suffix.Position;
                    owner.EmitTuplePart(
                        tupleSlot,
                        position - 1,
                        1,
                        YRegisterTag
                    );
                    SaveOutgoingX(0, SavedResult(i));
                    if (i + 1 < calls.Count)
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                    }
                }

                // The final projection kills the tuple. Its slot can now
                // hold the last result on both sides of the tail decision.
                bool trim = calls.Count == 0 && bitTail is null;
                if (bitTail is not null)
                {
                    int rejected = Label();
                    EmitExactInput(1, suffix.Key, present);
                    BuildList(false);
                    Mark(present);
                    EmitGuardedBitTail(
                        bitTail,
                        rejected,
                        checked(list.Items.Count * ConsHeapWords),
                        marker
                    );
                    BuildList(true);
                    Mark(rejected);
                    EmitTaggedExit(
                        bitTail.Exit,
                        bitTail.Tags,
                        marker,
                        framed: true,
                        live: 2,
                        source: 1,
                        frameSlots: width
                    );
                }
                else
                {
                    EmitExactInput(trim ? 0 : 1, suffix.Key, present);
                    BuildList(false);
                    Mark(present);
                    if (trim)
                    {
                        // Only the saved binary and flag cross this call. The
                        // tuple is dead, so the lowest slot can move into it.
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            tupleSlot
                        );
                        EmitRangeTrim(1, width - 1);
                    }
                    else
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                    }

                    EmitBranchCall(terminal!, marker);
                    BuildList(true);
                }

                if (sized is { Check: var check })
                {
                    Mark(failed);
                    if (check.SourceLine > 0)
                    {
                        owner.EmitLine(new BeamSourceLocation(check.PreprocessorFile ?? location.File, check.SourceLine));
                    }

                    owner.instructions.WriteByte(IfEnd);
                }

                return true;

                int SavedResult(int index) => index == calls.Count - 1 ? tupleSlot : flagSlot - 1 - index;

                void StoreFlag(Term value)
                {
                    owner.instructions.WriteByte(Move);
                    owner.LiteralOperand(value);
                    owner.Operand(YRegisterTag, flagSlot);
                }

                void BuildList(bool hasTail)
                {
                    if (!hasTail || bitTail is null)
                    {
                        EmitOwnedRecordHeap(checked(list.Items.Count * ConsHeapWords), hasTail || bitTail is not null ? 1 : 0);
                    }

                    int? rest = hasTail ? bitTail is null ? 0 : 1 : null;
                    for (int i = calls.Count - 1; i >= 0; i--)
                    {
                        int slot = SavedResult(i);
                        EmitBranchCons(() => owner.Operand(YRegisterTag, slot), rest, 0);
                        rest = 0;
                    }

                    int removed = hasTail && trim ? 1 : 0;
                    if (bitTail is not null)
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), rest, 0);
                    }
                    else if (sized.HasValue)
                    {
                        int binarySlot = removed == 0 ? 0 : tupleSlot - removed;
                        EmitBranchCons(() => owner.Operand(YRegisterTag, binarySlot), rest, 0);
                    }

                    for (int i = prefix.Count - 1; i >= 0; i--)
                    {
                        var constant = prefix[i];
                        EmitBranchCons(() => owner.LiteralOperand(constant), 0, 0);
                    }

                    EmitBranchCons(() => owner.Operand(YRegisterTag, flagSlot - removed), 0, 0);
                    owner.EmitFrameReturn(width - removed);
                }
            }

            names.Clear();
            names.Add(input.Name);
            foreach (var item in list.Items)
            {
                if (calls.Count == 0 && AttributeLiteral.TryNormalizeConstant(item, out var value))
                {
                    prefix.Add(value);
                }
                else if (!ReadField(item))
                {
                    return false;
                }
            }

            bool proper = list.Tail is null || IsNilExpression(list.Tail);
            if (!proper && !ReadField(list.Tail!) || calls.Count < 2 || calls.Count >= FirstReservedXRegister)
            {
                return false;
            }

            // beam_ssa_pre_codegen reserves one interval per result that
            // crosses a call. The input dies before the penultimate result
            // needs a Y register, so those two intervals share the high slot.
            int slots = calls.Count - 1;
            int source = slots - 1;
            int minimum = 0;
            var at = location;
            for (int i = 0; i < calls.Count; i++)
            {
                var (read, index, apply) = calls[i];
                if (index <= minimum)
                {
                    owner.EmitTuplePart(
                        source,
                        index - 1,
                        1,
                        YRegisterTag
                    );
                }
                else
                {
                    owner.EmitCallLine(read, at);
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
                    owner.LiteralOperand(Term.I(index));
                    if (i == 0)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.EmitTypedRegister(source, TupleTypeBits, registerTag: YRegisterTag);
                    }

                    owner.Operand(XRegisterTag, 1);
                    at = CallLocation(read, at);
                    minimum = index;
                }

                if (i == 0)
                {
                    EmitFrameAllocation(2, slots);
                    EmitFrameInitialization(0, source);
                    SaveOutgoingX(0, source);
                }
                else
                {
                    SaveOutgoingX(0, ResultSlot(i - 1));
                }

                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(apply, at);
            }

            EmitOwnedRecordHeap(checked(list.Items.Count * ConsHeapWords), 1);
            if (proper)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            }

            for (int i = slots - 1; i >= 0; i--)
            {
                int slot = ResultSlot(i);
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, 0);
            }

            for (int i = prefix.Count - 1; i >= 0; i--)
            {
                var literal = prefix[i];
                EmitBranchCons(() => owner.LiteralOperand(literal), 0, 0);
            }

            owner.EmitFrameReturn(slots);

            return true;

            int ResultSlot(int i) => i == slots - 1 ? source : source - 1 - i;

            (Expr.Call Read, Pattern.Variable Field, int Position, Atom Key, Expr Equal, Expr Other, Expr.If Decision)? ReadChoice(Expr value)
            {
                while (value is Expr.Block block)
                {
                    value = block.Body;
                }

                if (value is not Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable field, Value: Expr.Call
                            {
                                Function: AutoImportNames.Element,
                                Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable tuple]
                            } read
                        },
                            Expr.If { Clauses: var branches } decision
                        ]
                    }
                    || branches.Count is not (2 or 3)
                    || branches[0] is not { Guard: { } test, Body: var yes }
                    || branches[^1] is not { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var no }
                    || tuple.Name != input.Name || index.Value <= 0 || index.Value > int.MaxValue
                    || IsWildcard(field) || !names.Add(field.Name) || !owner.ResolvesErlangBif(read)
                    || ReadSavedAtomEquality(test) is not { } check || check.Variable != field.Name)
                {
                    return null;
                }

                return (read, field, (int)index.Value, check.Key, yes, no, decision);
            }

            (int Index, Expr.Call Convert, Expr.Call Measure, Integer Length, Expr.If Check)? ReadSizedField(Expr value)
            {
                while (value is Expr.Block block)
                {
                    value = block.Body;
                }

                if (value is not Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable field,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Element,
                                Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable tuple]
                            } access
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable data,
                            Value: Expr.Call
                            {
                                DynamicRemote: false,
                                Function: AutoImportNames.IolistToBinary or AutoImportNames.ListToBinary,
                                Arguments: [Expr.Variable source]
                            } convert
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable size,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.ByteSize,
                                Arguments: [Expr.Variable binary]
                            } measure
                        },
                            Expr.If
                        {
                            Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable count,
                                        Right: Expr.Literal { Value: Integer length }
                                    },
                                    Body: Expr.Variable result
                                }]
                        } check
                        ]
                    }
                    || tuple.Name != input.Name || index.Value <= 0 || index.Value > int.MaxValue
                    || source.Name != field.Name || binary.Name != data.Name || count.Name != size.Name || result.Name != data.Name
                    || !DistinctBindings(field, data, size) || length.Value < 0 || length.Value > OtpSizeUpperBound
                    || !owner.ResolvesErlangBif(access) || !owner.ResolvesErlangBif(convert) || !owner.ResolvesErlangBif(measure)
                    || !names.Add(field.Name) || !names.Add(data.Name) || !names.Add(size.Name))
                {
                    return null;
                }

                return ((int)index.Value, convert, measure, length, check);
            }

            bool ReadField(Expr expression)
            {
                while (expression is Expr.Block block)
                {
                    expression = block.Body;
                }

                Expr.Call read;
                Expr.Call apply;
                if (expression is Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call access },
                            Expr.Call { Arguments: [Expr.Variable forwarded] } consumer
                        ]
                    } && !IsWildcard(binding) && names.Add(binding.Name) && forwarded.Name == binding.Name)
                {
                    read = access;
                    apply = consumer;
                }
                else if (expression is Expr.Call { Arguments: [Expr.Call direct] } outer)
                {
                    read = direct;
                    apply = outer;
                }
                else
                {
                    return false;
                }

                if (read is not
                    {
                        Function: AutoImportNames.Element,
                        Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable tuple]
                    } || tuple.Name != input.Name || position.Value <= 0 || position.Value > int.MaxValue
                    || !owner.ResolvesErlangBif(read) || !TryResolveOrdinaryCallTarget(apply, out _))
                {
                    return false;
                }

                calls.Add((read, (int)position.Value, apply));

                return true;
            }
        }

        // The tuple match and the exhaustion of the if guards have
        // different failure operands. Only a selected arm needs a frame.
        private bool TryEmitAtomSelectedConsCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] },
                            Value: Expr.Variable source
                        } unpack,
                            Expr.If { Clauses.Count: >= 2 } choice
                        ]
                    }
                }] || !DistinctBindings(input, key, value) || source.Name != input.Name)
            {
                return false;
            }

            var arms = new List<(Atom Tag, Term[] Prefix, Expr.Call Apply)>();
            var keys = new HashSet<Atom>();
            foreach (var row in choice.Clauses)
            {
                if (row.Guard is null || ReadSavedAtomEquality(row.Guard) is not { } equality
                    || equality.Variable != key.Name || !keys.Add(equality.Key)
                    || row.Body is not Expr.List { Items.Count: > 0, Tail: Expr.Call apply } list
                    || !MatchesVariables(apply.Arguments, value) || !TryResolveOrdinaryCallTarget(apply, out _)
                    || ReadConstantArguments(list.Items) is not { } prefix)
                {
                    return false;
                }

                arms.Add((equality.Key, prefix, apply));
            }

            // combine_eqs forms a switch. Its table is in term order and
            // the success blocks are laid out in reverse postorder.
            var ordered = arms.OrderByDescending(arm => arm.Tag, Comparer<Atom>.Create(CompareAtoms)).ToArray();
            var labels = ordered.Select(arm => ((Term)arm.Tag, Label())).ToArray();
            int exhausted = Label();
            int invalid = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                invalid
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitLiteralBranches(1, exhausted, labels);
            for (int i = 0; i < ordered.Length; i++)
            {
                var arm = ordered[i];
                Mark(labels[i].Item2);
                EmitFrameAllocation(1, 0);
                EmitBranchCall(arm.Apply, location);
                EmitOwnedRecordHeap(checked(arm.Prefix.Length * ConsHeapWords), 1);
                for (int j = arm.Prefix.Length - 1; j >= 0; j--)
                {
                    var item = arm.Prefix[j];
                    EmitBranchCons(() => owner.LiteralOperand(item), 0, 0);
                }

                owner.EmitFrameReturn(0);
            }

            Mark(exhausted);
            if (choice.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(choice.PreprocessorFile ?? location.File, choice.SourceLine));
            }

            owner.instructions.WriteByte(IfEnd);
            Mark(invalid);
            if (unpack.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(unpack.PreprocessorFile ?? location.File, unpack.SourceLine));
            }

            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitClosedListCalls(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitListResultDispatch(function) || TryEmitByteListArms(function) || recursiveClosure is null &&
                    (TryEmitTupleFieldCallList(function) || TryEmitAtomSelectedConsCalls(function)
                        || TryEmitConsCallArms(function, failure)
                        || TryEmitConstantCallChain(function) || TryEmitLengthListArms(function)),
                2 when recursiveClosure is null => TryEmitUnaryMapperCall(function) || TryEmitDeferredMapperList(function)
                    || TryEmitProjectedListArms(function, failure)
                    || TryEmitProjectedConsArms(function, failure) || TryEmitRecordUnpackDispatch(function, failure),
                _ => false
            };
        }

        private bool TryEmitListResultDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } producer,
                        Clauses: [_, ..,
                        {
                            Guard: null, Patterns: [var ignored],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [var reason, Expr.Variable original]
                            } reject
                        }]
                    } choice
                }]
                || !DistinctBindings(input) || argument.Name != input.Name || original.Name != input.Name
                || !IsWildcard(ignored) || !entries.TryGetValue((reject.Function, 2), out int local)
                || !AttributeLiteral.TryNormalizeConstant(reason, out var constant)
                || !ReturnsClosedList(producer, []))
            {
                return false;
            }

            var arms = new SortedDictionary<int, (Expr.Call Call, List<(int, Term)> Defaults)>();
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.List { Items.Count: > 0, Tail: null } list],
                        Body: Expr.Call { Module: not null } call
                    }
                    || list.Items.Count >= FirstReservedXRegister - 1 || call.Arguments.Count >= FirstReservedXRegister
                    || call.Arguments.Count < list.Items.Count || !TryResolveOrdinaryCallTarget(call, out _)
                    || list.Items.Any(item => item is not Erlang.Pattern.Variable)
                    || !DistinctBindings([input, .. list.Items.Cast<Pattern.Variable>()]))
                {
                    return false;
                }

                var defaults = new List<(int, Term)>();
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (i < list.Items.Count)
                    {
                        if (call.Arguments[i] is not Expr.Variable use || use.Name != ((Pattern.Variable)list.Items[i]).Name)
                        {
                            return false;
                        }
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(call.Arguments[i], out var value))
                    {
                        defaults.Add((i, value));
                    }
                    else
                    {
                        return false;
                    }
                }

                if (!arms.TryAdd(list.Items.Count, (call, defaults)))
                {
                    return false;
                }
            }

            // Each remaining tail is proper by the producer's return proof. Failure
            // of is_nonempty_list can therefore select the shorter row directly.
            int longest = arms.Keys.Last();
            var shorter = arms.Keys.Reverse().Skip(1).ToDictionary(length => length, _ => Label());
            int invalid = Label();
            EmitBranchFrame(1, 0);
            var at = EmitBranchCall(producer, location);
            for (int depth = 0; depth < longest; depth++)
            {
                owner.EmitNonemptyList(0, shorter.GetValueOrDefault(depth, invalid));
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    depth + 1,
                    XRegisterTag,
                    0
                );
            }

            owner.Op(IsNil, LabelTag, invalid);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            foreach (var (length, plan) in arms.Reverse())
            {
                if (length != longest)
                {
                    Mark(shorter[length]);
                }

                for (int i = 0; i < length; i++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 1,
                        XRegisterTag,
                        i
                    );
                }

                foreach (var (index, value) in plan.Defaults)
                {
                    owner.EmitConstant(value, index);
                }

                EmitBranchTail(plan.Call, 1, at);
            }

            Mark(invalid);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(constant, 0);
            EmitTailLocal(owner.LocalCallTarget(reject.Function, 2, local), 2, 1);

            return true;
        }

        private bool TryEmitConsCallArms(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: Expr.Call { Function: AutoImportNames.IsAtom, Arguments: [Expr.Variable tested] } guard },
                { Guard: null },
                { Patterns: [var empty], Guard: null, Body: Expr.List { Items: [], Tail: null } or Expr.Literal { Value: Nil } }]
                || !owner.ResolvesErlangBif(guard) || !IsEmptyListPattern(empty))
            {
                return false;
            }

            var arms = new List<(Expr.Call? Prepare, Expr.Call Map, Expr.Call Recur)>();
            foreach (var row in function.Clauses.Take(2))
            {
                if (row is not
                    {
                        Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                        Body: Expr.List
                        {
                            Items: [Expr.Call { Arguments: [var argument] } map],
                            Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable more] } recur
                        }
                    }
                    || !DistinctBindings(head, rest) || more.Name != rest.Name || recur.Function != function.Name
                    || !TryResolveOrdinaryCallTarget(map, out _)
                    || (row.Guard is not null && tested.Name != head.Name))
                {
                    return false;
                }

                var prepare = argument as Expr.Call;
                if (prepare is not null)
                {
                    if (prepare.Arguments is not [Expr.Variable item] || item.Name != head.Name
                        || !TryResolveOrdinaryCallTarget(prepare, out _))
                    {
                        return false;
                    }
                }
                else if (argument is not Expr.Variable field || field.Name != head.Name)
                {
                    return false;
                }

                arms.Add((prepare, map, recur));
            }

            int plain = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsAtom, LabelTag, plain);
            owner.Operand(XRegisterTag, 1);
            for (int i = 0; i < arms.Count; i++)
            {
                if (i != 0)
                {
                    Mark(plain);
                }

                var (prepare, map, recur) = arms[i];
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                var at = prepare is null ? location : EmitBranchCall(prepare, location);
                at = EmitBranchCall(map, at);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(recur, at);
                EmitOwnedRecordHeap(2, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitConstantCallChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable initial, Value: var seed },
                    Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Call
                            {
                                Arguments: [var prefix,
                            Expr.Call { Arguments: [Expr.Variable subject, Expr.Variable state] } start]
                            } middle]
                        } last]
                    }
                }]
                || !DistinctBindings(input, initial) || input.Name != subject.Name || initial.Name != state.Name
                || !entries.TryGetValue((last.Function, 1), out int local)
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(middle, out _)
                || !AttributeLiteral.TryNormalizeConstant(seed, out var first)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var second))
            {
                return false;
            }

            // The seed is used exactly once and can occupy its outgoing register.
            // The constant prefix can be materialized after the nested call.
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(first, 1);
            var at = EmitBranchCall(start, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(second, 0);
            EmitBranchCall(middle, at);
            EmitTailLocal(owner.LocalCallTarget(last.Function, 1, local), 1, 0);

            return true;
        }

        private bool TryEmitRecordUnpackDispatch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var first, Pattern.Variable context],
                    Body: Expr.Call { Arguments: [.., Expr.Variable forwarded] } call
                },
                {
                    Guard: null, Patterns: [var second, Pattern.Variable unused],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Literal reason]
                    } error
                }]
                || ReadStateHead(first) is not { } record || ReadStateHead(second) is not { } other
                || !ContainsOnlyFields(record) || !ContainsOnlyFields(other)
                || !DistinctBindings(record.Alias, context) || other.Alias.Name == unused.Name
                || record.Width <= other.Width || record.Width < 3 || record.Width >= FirstReservedXRegister
                || call.Arguments.Count != record.Width || context.Name != forwarded.Name
                || !TryResolveOrdinaryCallTarget(call, out _) || !owner.ResolvesErlangBif(error))
            {
                return false;
            }

            // A successful tag and arity test dominates every projection.
            int width = record.Width;
            for (int i = 0; i < width - 1; i++)
            {
                if (call.Arguments[i] is not Expr.RecordAccess { Value: Expr.Variable source } access
                    || source.Name != record.Alias.Name || record.Tag.Name != access.Name
                    || access.Arity != width || access.Index != i + 1)
                {
                    return false;
                }
            }

            int unpack = Label();
            int reject = Label();
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                other.Width,
                reject,
                width,
                unpack,
                failure
            );
            Mark(unpack);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, record.Tag.Name, failure);
            var moves = new List<(int, int)>();
            for (int i = 1; i < width; i++)
            {
                int slot = i == width - 1 ? 0 : i + 1;
                owner.EmitTuplePart(0, i, slot);
                moves.Add((i - 1, slot));
            }

            moves.Add((width - 1, 1));
            owner.EmitOrderedTailMoves(moves, []);
            EmitPreparedTail(call, location);
            Mark(reject);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, other.Tag.Name, failure);
            owner.EmitConstant(reason.Value, 0);
            EmitPreparedTail(error, location);

            return true;
        }

        private bool TryEmitCallListResultTail(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable tags],
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable result,
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable left, Expr.Variable right]
                                } call
                            },
                                Expr.Case
                            {
                                Value: Expr.Variable tested,
                                Clauses:
                                    [
                                    {
                                        Guard: null, Patterns: [AliasPattern alias],
                                        Body: Expr.Call
                                        {
                                            Module: null, DynamicRemote: false,
                                            Arguments: [Expr.Variable forwarded]
                                        } consumer
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable unchanged
                                    }
                                    ]
                            }
                            ]
                    }
                }
                ]
                || !TryReadPatternAlias(alias, out var binding, out var shape)
                || shape is not Pattern.List
                {
                    Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
                }
                || !DistinctBindings(
                    input,
                    tags,
                    result,
                    binding,
                    fallback
                )
                || left.Name != input.Name || right.Name != tags.Name || tested.Name != result.Name
                || forwarded.Name != binding.Name || unchanged.Name != fallback.Name
                || !entries.TryGetValue((call.Function, 2), out int entry)
                || !entries.TryGetValue((consumer.Function, 1), out int tail))
            {
                return false;
            }

            int direct = Label();
            EmitFrameAllocation(2, 0);
            owner.EmitCallLine(call, location);
            owner.EmitFieldCall(2, entry);
            owner.EmitNonemptyList(0, direct);
            owner.EmitCallLine(consumer, CallLocation(call, location));
            EmitTailLocal(tail, 1, 0);
            Mark(direct);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
