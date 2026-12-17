using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorStackTest(
            Expr.Call Call,
            Expr Yes,
            Expr No,
            Expr Empty
        );

        private CursorStackTest? ReadCursorStackTest(
            FunctionDefinition function,
            Expr.Case choice,
            Erlang.Pattern.Variable stack,
            params Erlang.Pattern.Variable[] live
        )
        {
            if (choice is not
                {
                    Value: Expr.Variable input, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Variable tag, ..]
                            } tuple], Tail: { } ignore
                        }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } test, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var no },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var yes }]
                        }
                    },
                    { Guard: null, Patterns: [var other], Body: var empty }]
                }
                || !IsWildcard(ignore) || !IsWildcard(other) || !tuple.Items.Skip(1).All(IsWildcard)
                || input.Name != stack.Name || !DistinctBindings([tag, stack, .. live]) || !MatchesVariables(test.Arguments, tag)
                || !localFunctions.TryGetValue((test.Function, 1), out var local) || owner.IsDeclaredNative((local.Name, 1))
                || !local.Clauses.All(row => row.Body is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False or ErlangBooleanAtoms.True } })
                || !HasCursorProducts(function, tuple.Items.Count))
            {
                return null;
            }

            return new(
                test,
                yes,
                no,
                empty
            );
        }

        private Action? PlanCursorLiteral(FunctionDefinition function, Clause clause, int register)
        {
            if (clause is not { Guard: null, Patterns: [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable suffix }, var state] }
                || !IndependentVariables([state], suffix) || IsWildcard(suffix))
            {
                return null;
            }
            if (clause.Body is Expr.Tuple tuple)
            {
                var scope = new CursorBindings();
                scope.Bind(suffix, register);

                return ReadCursorExit(tuple, scope) is { } exit ? PlanCursorExit(exit) : null;
            }
            if (register != 3 || state is not Erlang.Pattern.Variable stack || clause.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Case choice }, Expr.Tuple value]
                }
                || !DistinctBindings(stack, suffix, result) || !MatchesVariables(value.Items, result, suffix)
                || ReadCursorStackTest(
                    function,
                    choice,
                    stack,
                    suffix
                ) is not { } branch
                || !AttributeLiteral.TryNormalizeConstant(branch.Yes, out var yes)
                || !AttributeLiteral.TryNormalizeConstant(branch.No, out var no)
                || !AttributeLiteral.TryNormalizeConstant(branch.Empty, out var initial))
            {
                return null;
            }

            return () =>
            {
                int negative = Label();
                int start = Label();
                owner.EmitNonemptyList(1, start);
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(3, 0);
                owner.Op(GetHead, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTuplePart(0, 0, 0);
                EmitBranchCall(branch.Call, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
                ReturnPair(yes, true);
                Mark(negative);
                ReturnPair(no, true);
                Mark(start);
                ReturnPair(initial, false);
            };

            void ReturnPair(Term term, bool saved)
            {
                EmitOwnedRecordHeap(3, saved ? 0 : 4);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(term);
                owner.Operand(saved ? YRegisterTag : XRegisterTag, saved ? 0 : 3);
                if (saved)
                {
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }

        private Action<int>? PlanCursorPrefix(FunctionDefinition function, List<Clause> rows)
        {
            if (rows.Count == 1 && rows[0].Patterns[0] is Erlang.Pattern.List { Items.Count: 1 })
            {
                var step = PlanCursorLiteral(function, rows[0], 3);

                return step is null ? null : _ => step();
            }
            if (rows.Count is < 1 or > 2 || rows[0].Patterns[0] is not Erlang.Pattern.List { Items: [_, Erlang.Pattern.Literal key] }
                || PlanCursorLiteral(function, rows[0], rows.Count == 1 ? 5 : 1) is not { } longer)
            {
                return null;
            }

            Action? shorter = null;
            if (rows.Count == 2 && (rows[1].Body is not Expr.Tuple || rows[1].Patterns[0] is not Erlang.Pattern.List { Items.Count: 1 }
                || (shorter = PlanCursorLiteral(function, rows[1], 3)) is null))
            {
                return null;
            }

            return next =>
            {
                int alternate = shorter is null ? next : Label();
                int scratch = shorter is null ? 4 : 0;
                owner.EmitNonemptyList(3, alternate);
                owner.EmitListParts(
                    3,
                    XRegisterTag,
                    scratch,
                    XRegisterTag,
                    scratch + 1
                );
                owner.Op(ExactEqualTest, LabelTag, alternate);
                owner.Operand(XRegisterTag, scratch);
                owner.LiteralOperand(key.Value);
                longer();
                if (shorter is not null)
                {
                    Mark(alternate);
                    shorter();
                }
            };
        }

        private sealed record CursorFields(
            Expr.Call Read,
            Erlang.Pattern.Variable Prefix,
            Erlang.Pattern.Variable Name,
            Erlang.Pattern.Variable Tail,
            Expr.Case Choice
        );

        private CursorFields? ReadCursorFields(Expr body, Erlang.Pattern.Variable input, params Erlang.Pattern.Variable[] values)
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable name] },
                    Erlang.Pattern.Variable tail]
                        }, Value: Expr.Call read
                    }, Expr.Case choice]
                }
                || !DistinctBindings([input, prefix, name, tail, .. values]) || !MatchesVariables(read.Arguments, input)
                || !TryResolveOrdinaryCallTarget(read, out _) || !ProvesCursorResult(read, [], 2) || !ProvesCursorResult(read, [0], 2)
                || !ProvesCursorResult(read, [0, 0], null))
            {
                return null;
            }

            return new(
                read,
                prefix,
                name,
                tail,
                choice
            );
        }

        private Action? PlanCursorFallback(FunctionDefinition function, Clause row)
        {
            if (row is not { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable stack] }
                || ReadCursorFields(row.Body, input, stack) is not { } fields
                || ReadCursorStackTest(
                    function,
                    fields.Choice,
                    stack,
                    input,
                    fields.Prefix,
                    fields.Name,
                    fields.Tail
                ) is not { } branch
                || branch.Empty is not Expr.Call empty || branch.No is not Expr.Call no
                || branch.Yes is not Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, Expr.Call prepare] } yes
                || first.Name != fields.Prefix.Name || second.Name != fields.Name.Name || !MatchesVariables(prepare.Arguments, fields.Tail)
                || !MatchesVariables(
                    no.Arguments,
                    fields.Prefix,
                    fields.Name,
                    fields.Tail
                )
                || !MatchesVariables(
                    empty.Arguments,
                    fields.Prefix,
                    fields.Name,
                    fields.Tail
                )
                || new[] { empty, no, yes, prepare }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return () =>
            {
                int negative = Label();
                int start = Label();
                EmitFrameAllocation(2, 4);
                EmitFrameInitialization(0, 3);
                SaveOutgoingX(1, 3);
                var at = EmitBranchCall(fields.Read, location);
                owner.EmitTuplePart(0, 0, 1);
                SavePart(0, 1, 2);
                SavePart(1, 0, 1);
                SavePart(1, 1, 0);
                owner.Op(IsNonemptyList, LabelTag, start);
                owner.Operand(YRegisterTag, 3);
                owner.Op(GetHead, YRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTuplePart(0, 0, 0);
                owner.EmitSlotKills([3]);
                var test = EmitBranchCall(branch.Call, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
                ReloadOutgoingY(2, 0);
                owner.EmitSlotKills([2]);
                var prepared = EmitBranchCall(prepare, test);
                Forward(yes, true, prepared);
                Mark(negative);
                Forward(no, false, test);
                Mark(start);
                Forward(empty, false, at);
            };

            void SavePart(int inputRegister, int index, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, inputRegister);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, slot);
            }

            void Forward(Expr.Call action, bool transformed, BeamSourceLocation previous)
            {
                ReloadOutgoingY(0, 1);
                owner.MoveRegister(
                    transformed ? XRegisterTag : YRegisterTag,
                    transformed ? 0 : 2,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(1, 0);
                EmitBranchTail(action, 4, previous);
            }
        }

        private sealed record CursorWrapper(Expr.Call Convert, Term[] Prefix);

        private CursorWrapper? ReadCursorWrapper(Expr body, Erlang.Pattern.Variable suffix)
        {
            if (body is not Expr.Tuple
                {
                    Items: [Expr.Tuple { Items: [.., Expr.Call { Arguments.Count: 1 } convert] } inner,
                    Expr.Variable tail]
                } || tail.Name != suffix.Name || !TryResolveOrdinaryCallTarget(convert, out _))
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var item in inner.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(item, out var field))
                {
                    return null;
                }
                prefix.Add(field);
            }

            return new(convert, prefix.ToArray());
        }

        private Action? PlanCursorConversion(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [_], Tail: Erlang.Pattern.Variable input },
                    Erlang.Pattern.Variable unused]
                }
                || !IndependentVariables([unused], input)
                || ReadCursorFields(row.Body, input) is not { } fields
                || !IndependentVariables(
                    [unused],
                    fields.Prefix,
                    fields.Name,
                    fields.Tail
                )
                || fields.Choice is not
                {
                    Value: Expr.Variable key, Clauses: [
                    { Guard: null, Patterns: [var nil], Body: var shortBody },
                    { Guard: null, Patterns: [var fallback], Body: var longBody }]
                }
                || key.Name != fields.Prefix.Name || !IsEmptyListPattern(nil) || !IsWildcard(fallback)
                || ReadCursorWrapper(shortBody, fields.Tail) is not { } simple
                || !MatchesVariables(simple.Convert.Arguments, fields.Name)
                || ReadCursorWrapper(longBody, fields.Tail) is not { } qualified
                || qualified.Convert.Arguments[0] is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable first,
                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable second }
                } join
                || first.Name != fields.Prefix.Name || second.Name != fields.Name.Name || AppendPrefix(prefix) is not [Expr.Literal separator])
            {
                return null;
            }

            return () =>
            {
                int more = Label();
                EmitFrameAllocation(4, 1);
                EmitFrameInitialization(0, 1);
                owner.MoveToX0(XRegisterTag, 3);
                var at = EmitBranchCall(fields.Read, location);
                owner.EmitTuplePart(0, 0, 1);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(1, 0, 0);
                owner.EmitTuplePart(1, 1, 1);
                owner.Op(IsNil, LabelTag, more);
                owner.EmitTypedRegister(0, ProperListTypeBits);
                owner.MoveToX0(XRegisterTag, 1);
                Wrap(simple, at);
                Mark(more);
                EmitOwnedRecordHeap(ConsHeapWords, 2);
                EmitBranchCons(() => owner.LiteralOperand(separator.Value), 1, 1);
                owner.EmitArithmeticLine(join.SourceLine, ref at);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                Wrap(qualified, at);
            };

            void Wrap(CursorWrapper wrapper, BeamSourceLocation previous)
            {
                EmitBranchCall(wrapper.Convert, previous);
                EmitOwnedRecordHeap(wrapper.Prefix.Length + 2 + 3, 1);
                owner.EmitTupleHeader(XRegisterTag, wrapper.Prefix.Length + 1);
                foreach (var field in wrapper.Prefix)
                {
                    owner.LiteralOperand(field);
                }
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private Action<int>? PlanCursorQuote(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head],
                        Tail: Erlang.Pattern.Variable rest
                    }, var unused], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable tail] },
                            Value: Expr.Call { Arguments: [Expr.Variable suffix, Expr.Variable quote, var initial] } read
                        },
                        Expr.Tuple { Items: [Expr.Tuple { Items: [.., Expr.Variable value] } inner, Expr.Variable remaining] }]
                    }
                }
                || !DistinctBindings(
                    head,
                    rest,
                    key,
                    tail
                ) || !IndependentVariables(
                    [unused],
                    head,
                    rest,
                    key,
                    tail
                )
                || suffix.Name != rest.Name || quote.Name != head.Name || !AttributeLiteral.TryNormalizeConstant(initial, out var seed)
                || value.Name != key.Name || remaining.Name != tail.Name || ReadNumericGuardChoices(row.Guard, head) is not { } terms
                || !TryResolveOrdinaryCallTarget(read, out _) || !ProvesCursorResult(read, [], 2))
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var item in inner.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(item, out var literal))
                {
                    return null;
                }
                prefix.Add(literal);
            }

            return miss =>
            {
                EmitNumericGuardChoices(
                    2,
                    0,
                    terms,
                    Label(),
                    miss
                );
                EmitFrameAllocation(4, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(seed, 2);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(read, location);
                EmitOwnedRecordHeap(inner.Items.Count + 1 + 3, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, inner.Items.Count, 1);
                foreach (var field in prefix)
                {
                    owner.LiteralOperand(field);
                }
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            };
        }

        private static (long Low, long High)? CursorBounds(Expr? guard, Erlang.Pattern.Variable key)
        {
            if (guard is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b }
                || ReadInclusiveListIntegerBound(a, key.Name, true) is not long low
                || ReadInclusiveListIntegerBound(b, key.Name, false) is not long high || low > high)
            {
                return null;
            }

            return (low, high);
        }

        private void EmitCursorBounds((long Low, long High) bounds, int below, int above)
        {
            owner.Op(IsGreaterOrEqual, LabelTag, below);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(new Integer(bounds.Low));
            owner.Op(IsGreaterOrEqual, LabelTag, above);
            owner.LiteralOperand(new Integer(bounds.High));
            owner.EmitTypedRegister(2, AnyTypeBits, lower: bounds.Low);
        }

        private Action<int>? PlanCursorAlternatives(FunctionDefinition function, Clause[] rows)
        {
            if (rows is not [
                {
                    Patterns: [AliasPattern
                    {
                        Left: Erlang.Pattern.Variable original,
                        Right: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: { } ignore }
                    }, var unused],
                    Body: Expr.Call direct
                },
                {
                    Patterns: [AliasPattern
                    {
                        Left: Erlang.Pattern.Variable buffered,
                        Right: Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Literal { Value: Integer lookahead },
                            Erlang.Pattern.Variable second], Tail: { } skip
                        }
                    }, Erlang.Pattern.Variable stack], Body: Expr.Call extended
                },
                { Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer same }] }, _], Body: Expr.Tuple },
                { Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer other }] }, _] }, _, _]
                || !DistinctBindings(original, first) || !IndependentVariables([unused], original, first)
                || !DistinctBindings(buffered, second, stack) || !IsWildcard(ignore) || !IsWildcard(skip)
                || !MatchesVariables(direct.Arguments, original) || !MatchesVariables(extended.Arguments, buffered, stack)
                || !TryResolveOrdinaryCallTarget(direct, out _) || !TryResolveOrdinaryCallTarget(extended, out _)
                || CursorBounds(rows[0].Guard, first) is not { } baseRange
                || CursorBounds(rows[1].Guard, second) is not { } extendedRange
                || !same.Equals(lookahead) || other.Value >= lookahead.Value || lookahead.Value >= baseRange.Low
                || PlanCursorLiteral(function, rows[2], 3) is not { } shortForm
                || PlanCursorConversion(rows[3]) is not { } convert
                || PlanCursorQuote(rows[4]) is not { } quoted)
            {
                return null;
            }

            return miss =>
            {
                int select = Label();
                int check = Label();
                int shorter = Label();
                int special = Label();
                int guards = owner.nextLabel + 1;
                EmitCursorBounds(baseRange, select, guards);
                EmitPreparedTail(direct, location);
                Mark(select);
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(2, NumberTypeBits, upper: baseRange.Low);
                owner.EmitMembershipSelectTable(guards, [(other, special), (lookahead, check)]);
                Mark(check);
                owner.EmitNonemptyList(3, shorter);
                owner.Op(GetHead, XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                EmitCursorBounds(extendedRange, shorter, shorter);
                EmitPreparedTail(extended, location);
                Mark(shorter);
                shortForm();
                Mark(special);
                convert();
                Mark(Label());
                quoted(miss);
            };
        }

        private bool TryEmitCursorProducer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[0].Patterns[0] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer }, ..] })
            {
                return false;
            }

            var groups = new Dictionary<Integer, List<Clause>>();
            int count = 0;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null || row.Patterns[0] is not Erlang.Pattern.List
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Integer head }, ..]
                    })
                {
                    break;
                }

                if (!groups.TryGetValue(head, out var group))
                {
                    group = [];
                    groups.Add(head, group);
                }
                group.Add(row);
                ++count;
            }

            if (groups.Count < 2 || PlanCursorAlternatives(function, function.Clauses.Skip(count).ToArray()) is not { } remainder
                || PlanCursorFallback(function, function.Clauses[^1]) is not { } fallback)
            {
                return false;
            }

            int cursor = owner.nextLabel;
            var branches = new List<(Integer Key, int Target, Action<int> Emit)>();
            foreach (var pair in groups.OrderByDescending(pair => pair.Key.Value))
            {
                if (PlanCursorPrefix(function, pair.Value) is not { } emit)
                {
                    return false;
                }

                branches.Add((pair.Key, cursor++, emit));
                if (pair.Value.Count > 1)
                {
                    ++cursor;
                }
                if (pair.Value.Any(row => row.Body is Expr.Sequence))
                {
                    cursor += 2;
                }
            }

            int guards = cursor;
            // Range dispatch, long and short lookahead arms, conversion
            // and its alternative, then the quote guard and its success.
            int miss = guards + 2 + 2 + 2 + 2;
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitMembershipSelect(2, guards, branches.AsEnumerable().Reverse().Select(branch => ((Term)branch.Key, branch.Target)));
            foreach (var branch in branches)
            {
                Mark(Label());
                branch.Emit(guards);
            }
            Mark(Label());
            remainder(miss);
            Mark(Label());
            fallback();

            return true;
        }
    }
}
