using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private const int ConsTypeBits = 1 << 2;
    private const int ProperListTypeBits = ConsTypeBits | (1 << 7);
    private const int NonNilTypeBits = AnyTypeBits & ~(ProperListTypeBits & ~ConsTypeBits);

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitListInputColumn(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || owner.receiveScratchRegisters is not null || !CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [var first], Tail: Pattern.Variable rest }],
                    Body: var body
                }] && !IsWildcard(rest))
            {
                Pattern.Variable? alias = null;
                if (first is AliasPattern pair && TryReadPatternAlias(pair, out var name, out var shape))
                {
                    alias = name;
                    first = shape;
                }

                if (first is not Pattern.Literal value || alias is not null && !DistinctBindings(alias, rest))
                {
                    return false;
                }

                if (body is Expr.Call tail && MatchesVariables(tail.Arguments, rest)
                    && TryResolveOrdinaryCallTarget(tail, out _))
                {
                    EmitHeadTest(value.Value);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitPreparedTail(tail, location);

                    return true;
                }

                if (body is not Expr.List
                    {
                        Items: [Expr.Variable retained], Tail: Expr.Call
                        {
                            Arguments: [Expr.FunctionReference reference, Expr.Variable input, ..]
                        } combine
                    } || alias?.Name != retained.Name || input.Name != rest.Name
                    || !entries.TryGetValue((reference.Name, reference.Arity), out int target)
                    || !TryResolveOrdinaryCallTarget(combine, out _)
                    || ReadConstantArguments(combine.Arguments.Skip(2)) is not { } constants)
                {
                    return false;
                }

                EmitHeadTest(value.Value);
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                owner.EmitClosureHeap(0, 3, 1);
                owner.EmitDeclaredFunctionReference(reference, target, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                for (int i = constants.Length - 1; i >= 0; i--)
                {
                    owner.EmitConstant(constants[i], i + 2);
                }

                EmitBranchCall(combine, location);
                EmitOwnedRecordHeap(2, 1);
                EmitBranchCons(() => owner.LiteralOperand(value.Value), 0, 0);
                owner.EmitFrameReturn(0);

                return true;
            }

            // After the list test the cons itself is dead. Preserve the
            // context before overwriting X1 and project the tail into Y0.
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable suffix }, Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable item, ..] } query,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal expected], Body: var done },
                        { Guard: null, Patterns: [var fallback], Body: Expr.Call { Module: null, DynamicRemote: false } retry }
                        ]
                    }
                },
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable or Erlang.Pattern.Any], Body: var exhausted }
            ] || !DistinctBindings(head, suffix, context) || !IsEmptyListPattern(empty)
                || source.Name != context.Name || item.Name != head.Name || retry.Function != function.Name
                || !MatchesVariables(retry.Arguments, suffix, context)
                || !IsWildcard(fallback) && fallback is not Erlang.Pattern.Any
                || !TryResolveOrdinaryCallTarget(query, out _)
                || ReadConstantArguments(query.Arguments.Skip(2)) is not { } options
                || !entries.TryGetValue((function.Name, function.Arity), out int loop)
                || !TryFoldSourceConstant(done, out var answer) || !TryFoldSourceConstant(exhausted, out var absent))
            {
                return false;
            }

            int nil = Label();
            int more = Label();
            owner.EmitNonemptyList(0, nil);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            for (int i = options.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(options[i], i + 2);
            }

            ReloadOutgoingY(1, 0);
            EmitBranchCall(query, location);
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(2);
            Mark(more);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(retry.Function, 2, loop), 2, 2);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(absent);

            return true;

            void EmitHeadTest(Term literal)
            {
                // The function_clause exit still needs the incoming X0.
                owner.EmitNonemptyList(0, failure);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(literal);
            }
        }

        private bool TryEmitBoundedListPrefix(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso,
                                Left: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable first, Right: var high },
                                Right: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable second, Right: var low }
                            },
                            Body: Expr.List
                            {
                                Items: [Expr.Variable value], Tail: Expr.Call
                                { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest] } recur
                            }
                        },
                        {
                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.List { Items: [], Tail: null }
                        }]
                    }
                }]
                || !DistinctBindings(head, tail) || first.Name != head.Name || second.Name != head.Name
                || value.Name != head.Name || rest.Name != tail.Name || recur.Function != function.Name
                || !AttributeLiteral.TryNormalizeConstant(high, out var upper) || upper is not Integer maximum
                || !AttributeLiteral.TryNormalizeConstant(low, out var lower) || lower is not Integer minimum
                || !CanUseEntryTypeFacts()
                || owner.ReadResultAlternatives()?.ReadListElements((function.Name, 1), 0) is not { } elements
                || maximum.Value > elements.Upper || minimum.Value < elements.Lower - 1L
                || minimum.Value + 1 >= maximum.Value)
            {
                return false;
            }

            // Only integer elements permit replacing strict comparisons with
            // inclusive bounds. The second test sees the first test's interval.
            int stop = Label();
            owner.EmitNonemptyList(0, failure);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, stop);
            owner.LiteralOperand(Term.I((long)maximum.Value - 1));
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                elements.Lower,
                elements.Upper
            );
            owner.Op(IsGreaterOrEqual, LabelTag, stop);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                elements.Lower,
                (long)maximum.Value - 1
            );
            owner.LiteralOperand(Term.I((long)(minimum.Value + 1)));
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(stop);
            owner.EmitLiteralReturn(Nil.Value);

            return true;
        }

        private bool TryEmitCountedListTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer stop }, Erlang.Pattern.Variable last, var unused],
                    Body: Expr.List { Items: [Expr.Variable terminal], Tail: null }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.Variable data, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                            Value: Expr.Call read
                        } match,
                            Expr.List
                        {
                            Items: [Expr.Variable item], Tail: Expr.Case
                            {
                                Value: Expr.Variable rest, Clauses: [
                                { Guard: null, Patterns: [var empty], Body: var nil },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable part], Tail: null }],
                                    Body: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [
                                        Expr.Binary
                                        {
                                            Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable index,
                                            Right: Expr.Literal { Value: Integer stride }
                                        } advance,
                                        Expr.Variable next, Expr.Variable context]
                                    } recurse
                                }
                            ]
                            } choice
                        }
                        ]
                    }
                }
                ]
                || !IsEffectWildcard(unused) || terminal.Name != last.Name || !IsEmptyListPattern(empty)
                || !DistinctBindings(
                    count,
                    data,
                    state,
                    head,
                    tail,
                    part
                )
                || !MatchesVariables(read.Arguments, data, state) || !TryResolveOrdinaryCallTarget(read, out _)
                || item.Name != head.Name || rest.Name != tail.Name
                || !IsNilExpression(nil) && !(nil is Expr.Variable returned && returned.Name == tail.Name)
                || recurse.Function != function.Name || index.Name != count.Name || next.Name != part.Name || context.Name != state.Name
                || !HasOnlyLocalCalls(function, function.Arity, (_, call) =>
                    ReferenceEquals(call, recurse) || call.Arguments[0] is Expr.Literal { Value: Integer }))
            {
                return false;
            }

            // A literal forwarded unchanged at the back edge needs no slot.
            Atom? invariant = null;
            bool constant = HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
            {
                if (ReferenceEquals(call, recurse))
                {
                    return true;
                }
                if (call.Arguments[2] is not Expr.Literal { Value: Atom atom })
                {
                    return false;
                }

                invariant ??= atom;

                return invariant.Equals(atom);
            }
            ) && invariant is not null;
            int frame = constant ? 2 : 3;
            int counter = frame - 1;
            int step = Label();
            int done = Label();
            int invalidTail = Label();
            int invalidResult = Label();
            owner.Op(ExactEqualTest, LabelTag, step);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(stop);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            owner.instructions.WriteByte(Return);

            // Allocate on the call edge only. The second input dies here.
            Mark(step);
            EmitFrameAllocation(frame, frame);
            EmitFrameInitialization(0, 1);
            if (!constant)
            {
                SaveOutgoingX(2, 1);
            }

            SaveOutgoingX(0, counter);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            if (constant)
            {
                owner.EmitConstant(invariant!, 1);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
            }

            var at = EmitBranchCall(read, location);
            owner.Op(IsNonemptyList, LabelTag, invalidResult);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);

            // Keep the entire tail in X0 until both singleton checks succeed.
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsNil, LabelTag, invalidTail);
            owner.Operand(XRegisterTag, 2);
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, 2);
            owner.EmitTypedRegister(counter, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(stride);
            owner.Operand(XRegisterTag, 0);
            if (constant)
            {
                owner.EmitConstant(invariant!, 2);
            }
            else
            {
                ReloadOutgoingY(1, 2);
            }

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                counter
            );
            EmitRangeTrim(counter, 1);
            EmitBranchCall(recurse, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);

            Mark(done);
            owner.Op(IsNil, LabelTag, invalidTail);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(frame);
            EmitBinaryCaseFailure(choice, invalidTail, 0);
            Mark(invalidResult);
            EmitAccumulatorMatchFailure(
                match,
                read,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitResultListLoop(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || !owner.SsaTypeInferenceEnabled
                || owner.ModuleOptimizationDisabled || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [Pattern.List { Items: [Pattern.Literal { Value: Integer delimiter }], Tail: Pattern.Variable ignored }], Body: var stop },
                { Guard: null, Patterns: [var nil], Body: var end },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable h], Tail: Pattern.Variable t }],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable head], Tail: Expr.Call
                        { Module: null, DynamicRemote: false, Arguments: [Expr.Variable remaining] } recurse
                    }
                }
                ] && IsNilExpression(stop) && IsEmptyListPattern(nil) && IsNilExpression(end) && DistinctBindings(h, t)
                && h.Name == head.Name && t.Name == remaining.Name && recurse.Function == function.Name
                && owner.ReadResultAlternatives()?.ReadListElements((function.Name, 1), 0) is { } range)
            {
                int more = Label();
                int done = Label();
                owner.Op(IsNonemptyList, LabelTag, done);
                owner.Operand(XRegisterTag, 0);
                owner.Op(GetList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactEqualTest, LabelTag, more);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    range.Lower,
                    range.Upper
                );
                owner.LiteralOperand(delimiter);
                owner.EmitConstant(Nil.Value, 0);
                owner.instructions.WriteByte(Return);
                Mark(more);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                FinishCons(recurse);
                Mark(done);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [{ Guard: null } empty, { Guard: null } step] || !IsNilExpression(empty.Body)
                || empty.Patterns is not [var blank, ..] || !IsEmptyListPattern(blank)
                || empty.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !HasDistinctUnusedArguments(empty.Patterns.Skip(1)))
            {
                return false;
            }

            if (function.Arity == 3)
            {
                return TryEmitObservedListStep(
                    function,
                    step,
                    entry,
                    failure
                );
            }

            if (step.Patterns is not [Pattern.List { Items: [Pattern.Variable item], Tail: Pattern.Variable rest }, Pattern.Variable context]
                || !DistinctBindings(item, rest, context)
                || step.Body is not Expr.Case
                {
                    Value: Expr.Call
                    { Arguments: [Expr.Variable arg, Expr.Variable state] } test, Clauses: [{ Guard: null } first, { Guard: null } second]
                }
                || arg.Name != item.Name || state.Name != context.Name || !TryResolveOrdinaryCallTarget(test, out var module))
            {
                return false;
            }

            if (first is { Patterns: [Pattern.Literal { Value: Atom omit }], Body: Expr.Call discard }
                && second is { Patterns: [Pattern.Variable output], Body: Expr.List { Items: [Expr.Variable saved], Tail: Expr.Call append } }
                && DistinctBindings(
                    item,
                    rest,
                    context,
                    output
                ) && output.Name == saved.Name && Recurs(discard) && Recurs(append)
                && module is null && owner.ReadResultAlternatives()?.ReturnsAtomOrList((test.Function, 2)) == true)
            {
                int keep = Label();
                int endList = Label();
                Enter(endList, false);
                SaveOutgoingX(0, 0);
                owner.EmitAtomTest(
                    0,
                    omit.Name,
                    keep,
                    AtomTypeBits | ProperListTypeBits
                );
                Prepare(1);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 3);
                Mark(keep);
                Prepare(1);
                CompactCallSlots(new Dictionary<string, int> { [saved.Name] = 0 }, 3);
                FinishCons(append);
                End(endList);

                return true;
            }

            if (module != ListModuleNames.Module || test.Function != ListModuleNames.Member
                || first is not
                {
                    Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                    Body: Expr.List { Items: [Expr.Variable included], Tail: Expr.Call recur }
                }
                || included.Name != item.Name || !Recurs(recur)
                || second is not
                {
                    Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable checkedItem] } check,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom match }], Body: Expr.List { Items: [Expr.Variable chosen], Tail: null } },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom skip }], Body: Expr.Call next }
                        ]
                    }
                }
                || chosen.Name != item.Name || checkedItem.Name != item.Name || !Recurs(next) || !ClosedAtomChoice(check, match, skip))
            {
                return false;
            }

            owner.exhaustedAtomSelections.Add((failure + 1, check.Function, 1));
            int absent = Label();
            int rejected = Label();
            int terminal = Label();
            Enter(terminal, true);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);
            Prepare(0);
            CompactCallSlots(new Dictionary<string, int> { [item.Name] = 1 }, 3);
            FinishCons(recur);
            Mark(absent);
            owner.MoveToX0(YRegisterTag, 1);
            owner.EmitLine(CallLocation(check, location));
            Call(null, check.Function, 1);
            owner.EmitAtomTest(0, match.Name, rejected);
            EmitOwnedRecordHeap(2, 0);
            owner.Op(PutList, YRegisterTag, 1);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(rejected);
            Prepare(0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 3);
            End(terminal);

            return true;

            bool Recurs(Expr.Call call) => call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable xs, Expr.Variable c] }
                && call.Function == function.Name && xs.Name == rest.Name && c.Name == context.Name;

            void Enter(int done, bool retainHead)
            {
                owner.Op(IsNonemptyList, LabelTag, done);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(2, 3);
                if (!retainHead)
                {
                    EmitFrameInitialization(0, 1);
                }

                SaveOutgoingX(1, 2);
                owner.Op(GetList, XRegisterTag, 0);
                owner.Operand(retainHead ? YRegisterTag : XRegisterTag, retainHead ? 1 : 0);
                owner.Operand(YRegisterTag, retainHead ? 0 : 1);
                if (retainHead)
                {
                    owner.MoveToX0(YRegisterTag, 1);
                }

                owner.EmitCallLine(test, location);
                Call(module, test.Function, 2);
            }

            void Prepare(int slot)
            {
                ReloadOutgoingY(2, 1);
                owner.MoveToX0(YRegisterTag, slot);
            }

            void End(int label)
            {
                Mark(label);
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            static bool HasDistinctUnusedArguments(IEnumerable<Pattern> patterns)
            {
                var names = patterns.Cast<Pattern.Variable>().Where(value => value.Name != VariableScopeNames.Wildcard).ToArray();

                return DistinctBindings(names);
            }
        }

        private void FinishCons(Expr.Call recur)
        {
            owner.EmitLine(CallLocation(recur, location));
            Call(null, recur.Function, recur.Arguments.Count);
            EmitOwnedRecordHeap(2, 1);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private bool ClosedAtomChoice(Expr.Call check, Atom first, Atom second) =>
            check is { Module: null, DynamicRemote: false } && owner.ReadResultAlternatives()
                ?.ReturnsOnly((check.Function, check.Arguments.Count), first, second) == true;

        private bool TryEmitObservedListStep(
            FunctionDefinition function,
            Clause step,
            int entry,
            int failure
        )
        {
            if (step.Patterns is not [Pattern.List
                {
                    Items: [Pattern.Tuple { Items: [Pattern.Variable prefix, Pattern.Variable unused] }],
                    Tail: Pattern.Variable rest
                }, Pattern.Variable context, Pattern.Variable observer]
                || step.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable built, Value: Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Variable left, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Literal { Value: Cons { Tail: Nil } separator },
                                    Right: Expr.Call { Arguments: [Expr.Variable source] } suffix
                                }
                            }]
                        } convert
                    },
                    Expr.Call before,
                    Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call { Arguments: [Expr.Variable argument] } test },
                    Expr.Call after,
                    Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom keep }], Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Call recur } },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom reject }], Body: Expr.Call next }
                    ]
                    }
                ]
                } || !DistinctBindings(
                    prefix,
                    rest,
                    context,
                    observer,
                    built,
                    result
                )
                || unused.Name != VariableScopeNames.Wildcard && !DistinctBindings(
                    prefix,
                    unused,
                    rest,
                    context,
                    observer,
                    built,
                    result
                )
                || prefix.Name != left.Name || context.Name != source.Name || argument.Name != built.Name
                || selector.Name != result.Name || value.Name != built.Name
                || !TryResolveOrdinaryCallTarget(suffix, out var suffixModule) || !TryResolveOrdinaryCallTarget(convert, out var converter)
                || !Recurs(recur) || !Recurs(next) || !ClosedAtomChoice(test, keep, reject)
                || ReadObserver(before, built.Name) is not { } initial || ReadObserver(after, result.Name) is not { } final)
            {
                return false;
            }

            int skip = Label();
            int done = Label();
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            EmitTupleShapeTest(
                XRegisterTag,
                3,
                2,
                failure
            );
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitCallLine(suffix, location);
            Call(suffixModule, suffix.Function, 1);
            EmitOwnedRecordHeap(2, 1);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(separator.Head);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitSavedRecordField(1, 0, 0);
            EmitFrameInitialization(1, 2);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.EmitCallLine(convert, CallLocation(suffix, location));
            Call(converter, convert.Function, 1);
            Observe(before, initial, 1);
            owner.MoveToX0(YRegisterTag, 1);
            owner.EmitCallLine(test, CallLocation(before, location));
            Call(null, test.Function, 1);
            Observe(after, final, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(keep);
            Prepare();
            CompactCallSlots(new Dictionary<string, int> { [built.Name] = 1 }, 5);
            FinishCons(recur);
            Mark(skip);
            Prepare();
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 5);
            Mark(done);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool Recurs(Expr.Call call) => call is
            {
                Module: null, DynamicRemote: false, Arguments: [
                Expr.Variable xs, Expr.Variable c, Expr.Variable o]
            } && call.Function == function.Name
                && xs.Name == rest.Name && c.Name == context.Name && o.Name == observer.Name;

            (string? Module, Term Key)? ReadObserver(Expr.Call call, string expected)
            {
                if (call.Arguments is not [Expr.Variable target, var key, Expr.List { Items: [Expr.Variable data], Tail: null }]
                    || target.Name != observer.Name || data.Name != expected || !AttributeLiteral.TryNormalizeConstant(key, out var literal)
                    || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }

                return (module, literal);
            }

            void Observe(Expr.Call call, (string? Module, Term Key) probe, int slot)
            {
                EmitOwnedRecordHeap(2, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(AtomTag, NilAtomIndex);
                owner.Operand(XRegisterTag, 2);
                SaveOutgoingX(0, slot);
                owner.MoveToX0(YRegisterTag, 3);
                owner.EmitConstant(probe.Key, 1);
                owner.EmitLine(CallLocation(call, location));
                Call(probe.Module, call.Function, 3);
            }

            void Prepare()
            {
                ReloadOutgoingY(3, 2);
                ReloadOutgoingY(4, 1);
                owner.MoveToX0(YRegisterTag, 2);
            }
        }

        private bool TryEmitSingletonListResultPrefix(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call read,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: null }],
                        Body: Expr.List { Items: [var prefix, Expr.Variable last], Tail: null }
                    },
                    { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returned }
                    ]
                }
                || head.Name != last.Name || fallback.Name != returned.Name
                || head.Name == VariableScopeNames.Wildcard || fallback.Name == VariableScopeNames.Wildcard
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term constant))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(head.Name) || parameters.Contains(fallback.Name)
                || ReadEntryCall(read, parameters) is not { } producer)
            {
                return false;
            }

            bool knownNonemptyList = producer.Module == ErlangModuleNames.Module
                && read is { Function: AutoImportNames.IntegerToList, Arguments.Count: 1 };
            EmitFrameAllocation(EntryCallLiveCount(producer, parameters), 0);
            EmitEntryCall(producer);
            int unchanged = Label();
            if (!knownNonemptyList)
            {
                owner.EmitNonemptyList(0, unchanged);
            }

            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsNil, LabelTag, unchanged);
            if (knownNonemptyList)
            {
                owner.EmitTypedRegister(1, ProperListTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            // A singleton can reuse the original list as the tail of the result.
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(PutList);
            owner.EmitPatternOperand(constant);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();
            Mark(unchanged);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitEntryLookupProjection(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Case { Value: Expr.Call read, Clauses: [var first, var second] })
            {
                return false;
            }

            var (projection, fallback) = first.Patterns is [Pattern.Tuple { }] ? (first, second) : (second, first);
            if (projection is not { Patterns: [Pattern.Tuple tuple], Guard: null, Body: Expr.Variable returned }
                || ReadSingleTupleField(tuple) is not { Field: Pattern.Variable field } access
                || field.Name != returned.Name
                || fallback is not { Patterns: [Pattern.Literal { Value: Atom missing }], Guard: null, Body: var unmatched }
                || !AttributeLiteral.TryNormalizeConstant(unmatched, out Term otherwise))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(field.Name) || ReadEntrySelector(read, parameters, []) is not { } selector)
            {
                return false;
            }

            if (!HasKnownNonTupleResult(selector.Call, missing))
            {
                return false;
            }

            int trimmed = EmitEntrySelector(selector, read, parameters);
            int frame = selector.Saved.Length - trimmed;
            int absent = Label();
            int wrongShape = Label();
            owner.Op(IsTuple, LabelTag, absent);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                access.Tag,
                wrongShape,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, access.Index, 0);
            owner.EmitFrameReturn(frame);
            Mark(absent);
            owner.EmitConstant(otherwise, 0);
            owner.EmitFrameReturn(frame);
            Mark(wrongShape);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitListLookup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Case
                    {
                        Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [var argument] } input,
                        Clauses: [
                        {
                            Patterns: [Pattern.Variable list], Guard: Expr.Call listGuard,
                            Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: "lists", Function: "keyfind", DynamicRemote: false,
                                    Arguments: [var key, Expr.Literal { Value: Integer position }, Expr.Variable source]
                                } find,
                                Clauses: [
                                {
                                    Patterns: [Pattern.Tuple
                                    {
                                        Items: [
                                    Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable value]
                                    }],
                                    Guard: Expr.Call valueGuard, Body: Expr.Variable result
                                },
                                var missingValue]
                            }
                        },
                        var missingList]
                    }
                }]
                || !DistinctBindings(list, value) || source.Name != list.Name || result.Name != value.Name
                || !IsListGuard(listGuard, list.Name) || !IsListGuard(valueGuard, value.Name)
                || !IsNilFallback(missingList) || !IsNilFallback(missingValue)
                || !AttributeLiteral.TryNormalizeConstant(argument, out Term constant)
                || !AttributeLiteral.TryNormalizeConstant(key, out Term literalKey))
            {
                return false;
            }

            int missing = Label();
            owner.EmitEmptyFrame();
            owner.EmitConstant(constant, 0);
            owner.EmitCallLine(input, location);
            Call(input.Module, input.Function, 1);
            owner.Op(IsList, LabelTag, missing);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(position, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(literalKey, 0);
            owner.EmitCallLine(find, CallLocation(input, location));
            Call(find.Module, find.Function, 3);
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, missing);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTupleElement(1, 0);
            owner.Op(IsList, LabelTag, missing);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            Mark(missing);
            owner.EmitConstant(Nil.Value, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private bool IsListGuard(Expr.Call guard, string variable) =>
            guard is
            {
                Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "is_list",
                Arguments: [Expr.Variable tested]
            } && tested.Name == variable
            && owner.ResolvesErlangBif(guard);

        private static bool IsNilFallback(Clause clause) =>
            clause is { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }] }
            && AttributeLiteral.TryNormalizeConstant(clause.Body, out Term fallback) && fallback is Nil;

        private bool TryEmitSignedListLength(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable bytes, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable tested,
                                        Right: Expr.Literal { Value: Integer zero }
                                    },
                                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable pos, var posSeed] } positive
                                },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: "true" } },
                                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable neg, var negSeed] } negative
                                }
                    ]
                            }
                        },
                    Expr.Tuple
                        {
                            Items: [Expr.Variable result, Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "length",
                                Arguments: [Expr.Variable measured]
                            } length]
                        }]
                    }
                }]
                || !DistinctBindings(input, bytes) || !zero.Value.IsZero
                || tested.Name != input.Name || pos.Name != input.Name || neg.Name != input.Name
                || result.Name != bytes.Name || measured.Name != bytes.Name
                || !AttributeLiteral.TryNormalizeConstant(posSeed, out Term posConstant) || posConstant is not Nil
                || !AttributeLiteral.TryNormalizeConstant(negSeed, out Term negConstant) || negConstant is not Nil
                || length.Module is null && entries.ContainsKey(("length", 1))
                || !entries.TryGetValue((positive.Function, 2), out int posEntry)
                || !entries.TryGetValue((negative.Function, 2), out int negEntry))
            {
                return false;
            }

            int negativeBranch = Label();
            int join = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, negativeBranch);
            if (HasOnlyLocalCalls(function, 1, IsGuardedIntegerCall))
            {
                owner.EmitTypedRegister(0, IntegerTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.LiteralOperand(zero);
            owner.EmitConstant(posConstant, 1);
            owner.EmitCallLine(positive, location);
            owner.EmitFieldCall(2, posEntry);
            JumpTo(join);

            Mark(negativeBranch);
            owner.EmitConstant(negConstant, 1);
            owner.EmitCallLine(negative, location);
            owner.EmitFieldCall(2, negEntry);

            Mark(join);
            owner.EmitCallLine(length, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
            if (ReadSignedOctetAccumulator(localFunctions[(positive.Function, 2)]) is not null
                && ReadSignedOctetAccumulator(localFunctions[(negative.Function, 2)]) is not null)
            {
                owner.EmitTypedRegister(0, ConsTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn();

            return true;
        }
    }
}
