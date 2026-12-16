using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProductPrinter(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.IsInlineFailure
                || function.Clauses is not [..,
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable _], Body: var nil },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable only], Tail: null },
                        Erlang.Pattern.Variable single], Body: Expr.Call done
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable param], Body: Expr.List { Tail: null, Items: [Expr.Call front, var gap, Expr.Call rest] }
                }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !DistinctBindings(only, single)
                || !DistinctBindings(head, tail, param) || !MatchesVariables(done.Arguments, only, single)
                || !MatchesVariables(front.Arguments, head, param) || !MatchesVariables(rest.Arguments, tail, param)
                || !TryFoldSourceConstant(gap, out var separator)
                || !HasOrdinaryClosedTryTarget(done) || !HasOrdinaryClosedTryTarget(front) || !HasOrdinaryClosedTryTarget(rest))
            {
                return false;
            }

            var source = function.Clauses.SkipLast(3).ToArray();
            if (source.Any(row => row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                Erlang.Pattern.Literal { Value: Atom }, ..]
                    }, Erlang.Pattern.Variable]
                }))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, Action>>();
            foreach (var group in source.GroupBy(row => ((Erlang.Pattern.Tuple)row.Patterns[0]).Items.Count))
            {
                if (group.Key < 2 || group.Key + 2 >= FirstReservedXRegister)
                {
                    return false;
                }

                var children = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
                foreach (var arm in group.GroupBy(row => (Atom)((Erlang.Pattern.Literal)
                    ((Erlang.Pattern.Tuple)row.Patterns[0]).Items[0]).Value))
                {
                    if (ReadFormattingRows(arm.ToArray(), failure) is not { } action)
                    {
                        return false;
                    }

                    children.Add(arm.Key, action);
                }

                if (children.Count < 2)
                {
                    return false;
                }

                groups.Add(group.Key, children);
            }

            if (groups.Count < 2)
            {
                return false;
            }

            int multiple = Label();
            int tuple = Label();
            var widths = groups.Keys.Reverse().ToDictionary(size => size, _ => Label());
            int exhausted = Label();
            owner.EmitNonemptyList(0, tuple);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitNilTest(XRegisterTag, 0, multiple);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(done, location);
            Mark(multiple);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(front, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(rest, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0);
            EmitFormattingCons(() => owner.LiteralOperand(separator));
            EmitFormattingCons(() => owner.Operand(YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(tuple);
            owner.EmitTupleArityDispatch(failure, groups.Keys.Select(size => (size, widths[size])).ToArray(), typeFailure: exhausted);
            foreach (var (size, children) in groups.Reverse())
            {
                Mark(widths[size]);
                for (int i = 0; i < size; i++)
                {
                    owner.EmitTuplePart(0, i, i + 2);
                }

                EmitFormattingChoices(children, failure);
            }

            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitFormattingChoices(SortedDictionary<Atom, Action> choices, int failure)
        {
            var labels = choices.Keys.Reverse().ToDictionary(key => key, _ => Label());
            EmitAtomMatrixSelection(2, failure, choices.Keys.Select(key => (key, labels[key])));
            foreach (var (key, emit) in choices.Reverse())
            {
                Mark(labels[key]);
                emit();
            }
        }

        private Action? ReadFormattingRows(Clause[] rows, int failure)
        {
            if (rows is [{ Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable parameter] } one])
            {
                var args = tuple.Items.Skip(1).Append(parameter).ToArray();
                if (!IndependentVariables(args))
                {
                    return null;
                }

                if (args is [Erlang.Pattern.Variable name, _] && DistinctBindings(name) && one.Body is Expr.List { Tail: null } list)
                {
                    if (list.Items is [Expr.Variable value] && value.Name == name.Name)
                    {
                        return () =>
                        {
                            EmitOwnedRecordHeap(ConsHeapWords, 4);
                            EmitFormattingSingleton(XRegisterTag, 3);
                            owner.instructions.WriteByte(Return);
                        };
                    }

                    if (list.Items is [var start, Expr.Call { Arguments: [Expr.Variable item, var depth] } call, var end]
                        && name.Name == item.Name && HasOrdinaryClosedTryTarget(call)
                        && TryFoldSourceConstant(start, out var prefix) && TryFoldSourceConstant(end, out var suffix)
                        && TryFoldSourceConstant(depth, out var level))
                    {
                        return () =>
                        {
                            EmitFrameAllocation(4, 0);
                            owner.EmitConstant(level, 1);
                            owner.MoveToX0(XRegisterTag, 3);
                            EmitBranchCall(call, location);
                            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                            EmitFormattingSingleton(XRegisterTag, 0, new Cons(suffix, Nil.Value));
                            EmitFormattingCons(() => owner.LiteralOperand(prefix));
                            owner.EmitFrameReturn(0);
                        };
                    }
                }

                return ReadFormattingSeries(one, args.Cast<Erlang.Pattern.Variable>().ToArray());
            }

            if (ReadFormattingEdges(rows, failure) is { } edges)
            {
                return edges;
            }

            if (ReadFormattingSubproducts(rows, failure) is { } nested)
            {
                return nested;
            }

            var choices = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in rows)
            {
                if (row.Patterns is not [Erlang.Pattern.Tuple
                    {
                        Items: [_, Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable member]
                        }, Erlang.Pattern.Variable input]
                    },
                    Erlang.Pattern.Variable context]
                    || ReadFormattingSeries(row, [member, input, context]) is not { } emit || !choices.TryAdd(tag, emit))
                {
                    return null;
                }
            }

            return () =>
            {
                EmitTupleArityGuard(3, 2, failure);
                owner.EmitTuplePart(3, 0, 2);
                owner.EmitTuplePart(3, 1, 3);
                EmitFormattingChoices(choices, failure);
            };
        }

        private Action? ReadFormattingSeries(Clause row, Erlang.Pattern.Variable[] arguments)
        {
            if (!DistinctBindings(arguments))
            {
                return null;
            }

            Expr body = row.Body;
            Erlang.Pattern.Variable? bound = null;
            Integer? constant = null;
            Expr.Call? compute = null;
            int source = -1;
            (long Lower, long Upper) range = default;
            if (body is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: var rhs }, var continuation] })
            {
                if (!DistinctBindings([.. arguments, local]) || ReadFormattingLevel(row, rhs) is not { } interval)
                {
                    return null;
                }

                bound = local;
                range = interval;
                body = continuation;
                if (rhs is Expr.Call { Arguments: [Expr.Variable field] } initial)
                {
                    source = Array.FindIndex(arguments, item => item.Name == field.Name);
                    if (source < 0 || source + 1 == arguments.Length)
                    {
                        return null;
                    }

                    compute = initial;
                }
                else if (rhs is Expr.Literal { Value: Integer number })
                {
                    constant = number;
                }
                else
                {
                    return null;
                }
            }

            if (body is not Expr.List { Items: [Expr.Call, .., Expr.Call], Tail: null } result)
            {
                return null;
            }

            // Preserve projected fields and the context parameter across the
            // first call. Each subsequent call consumes one previously saved
            // value. Its slot can hold the preceding result instead.
            int reserve = compute is null ? 0 : 1;
            int context = arguments.Length - 1;
            var consumed = new HashSet<int>();
            var calls = new List<(Expr.Call Call, int Slot, Integer? Level, Integer? Increment)>();
            var output = new List<Action>();
            for (int i = 0; i < result.Items.Count; i++)
            {
                var item = result.Items[i];
                if (TryFoldSourceConstant(item, out var literal))
                {
                    output.Add(() => owner.LiteralOperand(literal));
                    continue;
                }

                if (item is Expr.Variable plain)
                {
                    int saved = Array.FindIndex(arguments, member => member.Name == plain.Name);
                    if (saved < 0 || saved == context || !consumed.Add(saved))
                    {
                        return null;
                    }

                    output.Add(() => owner.Operand(YRegisterTag, saved));
                    continue;
                }

                if (item is not Expr.Call { Arguments: [Expr.Variable input, ..] } call || !HasOrdinaryClosedTryTarget(call)
                    || call.Arguments.Count > 2)
                {
                    return null;
                }

                int argument = Array.FindIndex(arguments, member => member.Name == input.Name);
                if (argument < 0 || (i == 0 || i == result.Items.Count - 1 ? argument != context : argument == context || !consumed.Add(argument)))
                {
                    return null;
                }

                Integer? level = null;
                Integer? increment = null;
                if (call.Arguments.Count == 2)
                {
                    var second = call.Arguments[1];
                    if (second is Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: var original,
                            Right: Expr.Literal { Value: Integer amount }
                        })
                    {
                        second = original;
                        increment = amount;
                    }

                    if (second is Expr.Variable variable && variable.Name == bound?.Name)
                    {
                        level = constant;
                    }
                    else if (second is Expr.Literal { Value: Integer number } && increment is null)
                    {
                        level = number;
                    }
                    else
                    {
                        return null;
                    }

                    if (increment is not null && level is not null)
                    {
                        level = new Integer(level.Value + increment.Value);
                        increment = null;
                    }
                }

                if (i == 0 && compute is not null && (call.Arguments.Count != 2 || level is not null || increment is not null))
                {
                    return null;
                }

                int index = calls.Count;
                calls.Add((call, reserve + argument, level, increment));
                if (i + 1 < result.Items.Count)
                {
                    output.Add(() => owner.Operand(YRegisterTag, calls[index + 1].Slot - reserve));
                }
            }

            if (consumed.Count != context)
            {
                return null;
            }

            return () =>
            {
                int frame = arguments.Length + reserve;
                EmitFrameAllocation(arguments.Length + 2, frame);
                if (reserve != 0)
                {
                    EmitFrameInitialization(0, reserve);
                }

                for (int i = 0; i < context; i++)
                {
                    SaveOutgoingX(i + 3, i + reserve);
                }

                SaveOutgoingX(1, frame - 1);
                var at = location;
                if (compute is not null)
                {
                    owner.MoveToX0(XRegisterTag, 3 + source);
                    at = EmitBranchCall(compute, at);
                    SaveOutgoingX(0, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(frame - 1, 0);
                }
                else
                {
                    owner.MoveToX0(XRegisterTag, 1);
                }

                for (int i = 0; i < calls.Count; i++)
                {
                    var step = calls[i];
                    if (step.Increment is not null)
                    {
                        owner.Op(GcBifTwo, LabelTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, 1);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
                        owner.EmitTypedRegister(
                            0,
                            IntegerTypeBits,
                            range.Lower,
                            range.Upper,
                            registerTag: YRegisterTag
                        );
                        owner.LiteralOperand(step.Increment);
                        owner.Operand(XRegisterTag, 1);
                    }

                    if (i != 0)
                    {
                        owner.Op(Swap, YRegisterTag, step.Slot);
                        owner.Operand(XRegisterTag, 0);
                    }

                    if (step.Level is not null)
                    {
                        owner.EmitConstant(step.Level, 1);
                    }
                    else if (step.Call.Arguments.Count == 2 && i > 0 && step.Increment is null)
                    {
                        ReloadOutgoingY(0, 1);
                    }

                    if (i + 1 == calls.Count && reserve > 0)
                    {
                        frame -= reserve;
                        EmitRangeTrim(reserve, frame);
                    }

                    at = EmitBranchCall(step.Call, at);
                }

                EmitOwnedRecordHeap(ConsHeapWords * result.Items.Count, 1);
                EmitFormattingSingleton(XRegisterTag, 0);
                foreach (var emit in output.AsEnumerable().Reverse())
                {
                    EmitFormattingCons(emit);
                }

                owner.EmitFrameReturn(frame);
            };
        }

        private Action? ReadFormattingEdges(Clause[] rows, int failure)
        {
            if (rows is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, Erlang.Pattern.Literal { Value: Atom key },
                    Erlang.Pattern.Literal { Value: Atom singleton }, Erlang.Pattern.Variable input]
                    }, var unused],
                    Body: Expr.Call terminal
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, var any, Erlang.Pattern.Literal { Value: Atom plain },
                    Erlang.Pattern.Variable value]
                    }, var context],
                    Body: Expr.List { Tail: null, Items: [Expr.Call single] }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, Erlang.Pattern.Literal { Value: Atom repeated },
                    Erlang.Pattern.Literal { Value: Atom product }, _]
                    }, _]
                } selected,
                { Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable, Erlang.Pattern.Literal { Value: Atom alternate }, _] }, _] } fallback]
                || !key.Equals(repeated) || !singleton.Equals(plain) || !product.Equals(alternate) || product.Equals(singleton)
                || !IndependentVariables([unused], input) || !IndependentVariables([any, context], value)
                || !DistinctBindings(input) || !DistinctBindings(value)
                || !MatchesVariables(terminal.Arguments, input) || !MatchesVariables(single.Arguments, value)
                || !HasOrdinaryClosedTryTarget(terminal) || !HasOrdinaryClosedTryTarget(single)
                || ReadPair(selected) is not { } exact || ReadPair(fallback) is not { } general)
            {
                return null;
            }

            return () =>
            {
                int wrapped = Label();
                int pairs = Label();
                int other = Label();

                owner.EmitAtomTest(3, key.Name, wrapped);
                owner.EmitAtomTest(4, singleton.Name, pairs);
                owner.MoveToX0(XRegisterTag, 5);
                EmitPreparedTail(terminal, location);
                Mark(wrapped);
                owner.EmitAtomTest(4, singleton.Name, pairs);
                EmitFrameAllocation(6, 0);
                owner.MoveToX0(XRegisterTag, 5);
                EmitBranchCall(single, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitFormattingSingleton(XRegisterTag, 0);
                owner.EmitFrameReturn(0);

                Mark(pairs);
                owner.EmitAtomTest(3, key.Name, other);
                owner.EmitAtomTest(4, product.Name, failure);
                exact(other);
                Mark(other);
                owner.EmitAtomTest(4, product.Name, failure);
                general(failure);
            };

            Action<int>? ReadPair(Clause row)
            {
                if (row.Patterns is not [Erlang.Pattern.Tuple
                    {
                        Items: [_, var condition, _,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }]
                    }, var ignored]
                    || !DistinctBindings(left, right)
                    || !IndependentVariables(condition is Erlang.Pattern.Variable ? [condition, ignored] : [ignored], left, right)
                    || row.Body is not Expr.List { Tail: null, Items: [Expr.Call first, var gap, Expr.Call last] }
                    || !MatchesVariables(first.Arguments, left) || !MatchesVariables(last.Arguments, right)
                    || !HasOrdinaryClosedTryTarget(first) || !HasOrdinaryClosedTryTarget(last)
                    || !TryFoldSourceConstant(gap, out var separator))
                {
                    return null;
                }

                return widthFailure =>
                {
                    owner.Op(IsTuple, LabelTag, failure);
                    owner.Operand(XRegisterTag, 5);
                    owner.Op(TestArity, LabelTag, widthFailure);
                    owner.Operand(XRegisterTag, 5);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    EmitFrameAllocation(6, 1);
                    owner.EmitTuplePart(5, 0, 0);
                    SaveRequestField(5, 1, 0);
                    var at = EmitBranchCall(first, location);
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitBranchCall(last, at);
                    EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
                    EmitFormattingSingleton(XRegisterTag, 0);
                    EmitFormattingCons(() => owner.LiteralOperand(separator));
                    EmitFormattingCons(() => owner.Operand(YRegisterTag, 0));
                    owner.EmitFrameReturn(1);
                };
            }
        }

        private Action? ReadFormattingSubproducts(Clause[] rows, int failure)
        {
            if (rows is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [_, AliasPattern alias, var skipped] }, var unused],
                    Body: Expr.List { Tail: null, Items: [Expr.Call wrapped] }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Variable left, Erlang.Pattern.Variable center, Erlang.Pattern.Variable right]
                        }, var ignored]
                    }, var context],
                    Body: Expr.List { Tail: null, Items: [Expr.Call first, var before, Expr.Call middle, var after, Expr.Call last] }
                }]
                || !TryReadPatternAlias(alias, out var value, out var shape) || !DistinctBindings(value)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var other] }
                || !IndependentVariables([other, skipped, unused], value)
                || !DistinctBindings(left, center, right) || !IndependentVariables(
                    [ignored, context],
                    left,
                    center,
                    right
                )
                || !MatchesVariables(wrapped.Arguments, value) || !MatchesVariables(first.Arguments, left)
                || !MatchesVariables(middle.Arguments, center) || !MatchesVariables(last.Arguments, right)
                || !HasOrdinaryClosedTryTarget(wrapped) || !HasOrdinaryClosedTryTarget(first)
                || !HasOrdinaryClosedTryTarget(middle) || !HasOrdinaryClosedTryTarget(last)
                || !TryFoldSourceConstant(before, out var firstSeparator) || !TryFoldSourceConstant(after, out var lastSeparator))
            {
                return null;
            }

            return () =>
            {
                int large = Label();
                int small = Label();
                owner.EmitTupleArityDispatch(failure, [(2, small), (3, large)], 3);
                Mark(large);
                EmitFrameAllocation(4, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(3, 1);
                owner.EmitTuplePart(3, 0, 0);
                var at = EmitBranchCall(first, location);
                EmitSavedRecordField(1, 1, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(middle, at);
                EmitSavedRecordField(1, 2, 1);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(last, at);
                EmitOwnedRecordHeap(5 * ConsHeapWords, 1);
                EmitFormattingSingleton(XRegisterTag, 0);
                EmitFormattingCons(() => owner.LiteralOperand(lastSeparator));
                EmitFormattingCons(() => owner.Operand(YRegisterTag, 1));
                EmitFormattingCons(() => owner.LiteralOperand(firstSeparator));
                EmitFormattingCons(() => owner.Operand(YRegisterTag, 0));
                owner.EmitFrameReturn(2);

                Mark(small);
                owner.EmitTuplePart(3, 0, 2);
                owner.EmitAtomTest(2, tag.Name, failure);
                EmitFrameAllocation(4, 0);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(wrapped, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitFormattingSingleton(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            };
        }

        private bool TryEmitRecursiveFormatting(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitPairConversion(function) || TryEmitDecoratedPair(function, failure),
                2 => TryEmitRejectedLookup(function) || TryEmitBoundedDecoration(function),
                3 => TryEmitGuardedProduct(function),
                _ => false
            };
        }

        private void EmitFormattingCons(Action head, int destination = 0)
        {
            owner.instructions.WriteByte(PutList);
            head();
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, destination);
        }

        private void EmitFormattingSingleton(int tag, int input, Term? tail = null)
        {
            owner.Op(PutList, tag, input);
            owner.LiteralOperand(tail ?? Nil.Value);
            owner.Operand(XRegisterTag, 0);
        }

        private void EmitFormattingError(
            Expr.Call tail,
            Term prefix,
            Term position,
            int frame,
            int tag,
            int input
        )
        {
            EmitOwnedRecordHeap(2 * ConsHeapWords, tag == XRegisterTag ? input + 1 : 0);
            EmitFormattingSingleton(tag, input);
            EmitFormattingCons(() => owner.LiteralOperand(prefix), 1);
            owner.EmitConstant(position, 0);
            EmitProtectedProjectionTail(tail, frame, owner.lastEmittedLine);
        }

        private sealed record DecoratedFailure(
            Expr.Call Tail,
            Term Prefix,
            Term Position,
            Expr.Call Render,
            Expr Input
        );

        private DecoratedFailure? ReadDecoratedFailure(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [var pos,
                Expr.List { Tail: null, Items: [var prefix, Expr.Call { Arguments: [var input] } render] }]
                } tail
                || !TryFoldSourceConstant(pos, out var position) || !TryFoldSourceConstant(prefix, out var text)
                || !HasOrdinaryClosedTryTarget(tail) || !HasOrdinaryClosedTryTarget(render))
            {
                return null;
            }

            return new(
                tail,
                text,
                position,
                render,
                input
            );
        }

        private bool TryEmitRejectedLookup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom rejected }],
                            Body: Expr.Call { Arguments: [var pos, Expr.List { Items: [var text, Expr.Variable key], Tail: null }] } fail
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable accepted], Body: Expr.Tuple product }]
                    }
                }]
                || !DistinctBindings(first, second, accepted) || !MatchesVariables(lookup.Arguments, first)
                || key.Name != first.Name || !MatchesVariables(
                    product.Items,
                    accepted,
                    first,
                    second
                )
                || !HasOrdinaryClosedTryTarget(lookup) || !HasOrdinaryClosedTryTarget(fail)
                || !TryFoldSourceConstant(pos, out var position) || !TryFoldSourceConstant(text, out var prefix)
                || localFunctions[(lookup.Function, 1)].Clauses.Any(row => ReadResult(row.Body) is not Atom))
            {
                return false;
            }

            int keep = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            EmitBranchCall(lookup, location);
            owner.EmitAtomTest(
                0,
                rejected.Name,
                keep,
                AtomTypeBits
            );
            EmitFormattingError(
                fail,
                prefix,
                position,
                2,
                YRegisterTag,
                1
            );
            Mark(keep);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 0),
                (YRegisterTag, 1),
                (YRegisterTag, 0)
            );
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitPairConversion(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, var args] } operation, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom yes }, var ignored]
                            }],
                            Body: Expr.Tuple { Items: [var key, Expr.Variable retained] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom no }, Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Variable description, Erlang.Pattern.Variable offset]
                                }]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable pos, Expr.List
                                {
                                    Tail: null, Items: [
                            var msg, Expr.Variable original, Expr.Variable detail]
                                }]
                            } fail
                        }
                ]
                    } decision
                }]
                || input.Name != source.Name || retained.Name != input.Name || original.Name != input.Name
                || detail.Name != description.Name || pos.Name != offset.Name || !IndependentVariables([ignored], source)
                || !DistinctBindings(source, description, offset) || AtomDispatchOrder.Compare(yes, no) <= 0
                || !TryFoldSourceConstant(args, out var options) || !TryFoldSourceConstant(key, out var tag)
                || !TryFoldSourceConstant(msg, out var text) || !BindActionCall(ref operation)
                || !HasOrdinaryClosedTryTarget(fail))
            {
                return false;
            }

            int success = Label();
            int error = Label();
            int bad = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(options, 1);
            var at = EmitBranchCall(operation, location);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            EmitTagPair(
                1,
                yes,
                success,
                no,
                error,
                bad
            );
            Mark(success);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(error);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, bad);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 2);
            owner.EmitTuplePart(1, 0, 0);
            EmitFormattingSingleton(XRegisterTag, 0);
            EmitFormattingCons(() => owner.Operand(YRegisterTag, 0));
            EmitFormattingCons(() => owner.LiteralOperand(text));
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitProtectedProjectionTail(fail, 1, at);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(decision) == at ? null : CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitDecoratedPair(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var alternative },
                ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom special }, Erlang.Pattern.Variable input]
                    }],
                    Body: Expr.List { Tail: null, Items: [var start, Expr.Call convert, var end] }
                }]
                || function.Clauses.Count < 3 || IsWildcard(input) || !MatchesVariables(convert.Arguments, input)
                || !TryFoldSourceConstant(alternative, out var fallback) || !TryFoldSourceConstant(start, out var prefix)
                || !TryFoldSourceConstant(end, out var suffix)
                || convert is not { Module: ErlangModuleNames.Module, Function: AutoImportNames.ListToAtom, DynamicRemote: false }
                    && !BindActionCall(ref convert))
            {
                return false;
            }

            var tags = new SortedSet<Atom>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                        }],
                        Body: Expr.List { Tail: null, Items: [Expr.Variable value] }
                    }
                    || field.Name != value.Name || IsWildcard(field) || !tags.Add(tag))
                {
                    return false;
                }
            }

            if (tags.Contains(special) || CompareAtoms(tags.Min!, special) >= 0)
            {
                return false;
            }

            int wrapped = Label();
            int plain = Label();
            int atom = Label();
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            tags.Add(special);
            EmitAtomMatrixSelection(1, failure, tags.Select(tag => (tag, tag.Equals(special) ? wrapped : plain)));
            Mark(wrapped);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(convert, location);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0, new Cons(suffix, Nil.Value));
            EmitFormattingCons(() => owner.LiteralOperand(prefix));
            owner.EmitFrameReturn(0);
            Mark(plain);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitFormattingSingleton(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(atom);
            owner.EmitAtomTest(0, key.Name, failure);
            owner.EmitConstant(fallback, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private (long Lower, long Upper)? ReadFormattingLevel(Clause row, Expr operand)
        {
            long? lower = null;
            long? upper = null;
            if (operand is Expr.Variable reference && row.Body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable captured, Value: var bound }, _]
                }
                && captured.Name == reference.Name)
            {
                operand = bound;
            }

            if (operand is Expr.Call operation && HasOrdinaryClosedTryTarget(operation))
            {
                foreach (var branch in localFunctions[(operation.Function, operation.Arguments.Count)].Clauses)
                {
                    if (ReadResult(branch.Body) is not Integer number || !Add(number))
                    {
                        return null;
                    }
                }
            }
            else if (!TryFoldSourceConstant(operand, out var literal) || literal is not Integer value || !Add(value))
            {
                return null;
            }

            return lower is long minimum && upper is long maximum ? (minimum, maximum) : null;

            bool Add(Integer number)
            {
                if (number.Value < 0 || number.Value > int.MaxValue)
                {
                    return false;
                }

                long input = (long)number.Value;
                lower = Math.Min(lower ?? input, input);
                upper = Math.Max(upper ?? input, input);

                return true;
            }
        }

        private bool TryEmitBoundedDecoration(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable left, Right: Expr.Variable right },
                    Body: var yes
                },
                { Guard: null, Body: var no } other]
                || !DistinctBindings(a, b) || left.Name != a.Name || right.Name != b.Name
                || !IndependentVariables(other.Patterns) || !TryFoldSourceConstant(yes, out var positive)
                || !TryFoldSourceConstant(no, out var negative))
            {
                return false;
            }

            long lower = long.MaxValue;
            long upper = long.MinValue;
            long seed = long.MaxValue;
            bool recursive = false;
            // The outer comparison receives the recursively forwarded level.
            // Keep a finite interval for the local operand and widen the
            // recursive upper endpoint. A reference escape cancels the proof.
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, site) =>
                {
                    if (site.Arguments is not [Expr.Variable input, var term] || caller.Arity != 2
                        || owner.IsDeclaredNative((caller.Name, 2))
                        || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, site)) is not { } arm
                        || arm.Patterns[1] is not Erlang.Pattern.Variable arg || arg.Name != input.Name
                        || term is Expr.Variable && arm.Body is Expr.Sequence { Items: [_, var continuation] }
                            && !LocalFunctionEntries.Walk(continuation).Any(node => ReferenceEquals(node, site))
                        || ReadFormattingLevel(arm, term) is not { } range)
                    {
                        return false;
                    }

                    lower = Math.Min(lower, range.Lower);
                    upper = Math.Max(upper, range.Upper);

                    return HasOnlyLocalCalls(
                        caller,
                        2,
                        (origin, application) =>
                    {
                        if (origin.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, application)) is not { } source)
                        {
                            return false;
                        }

                        var value = application.Arguments[1];
                        if (origin.Name == caller.Name && origin.Arity == caller.Arity
                            && source.Patterns[1] is Erlang.Pattern.Variable retained
                            && value is Expr.Variable passed && passed.Name == retained.Name)
                        {
                            recursive = true;

                            return true;
                        }

                        if (value is Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: var original,
                                Right: Expr.Literal { Value: Integer delta }
                            } && delta.Value >= 0)
                        {
                            value = original;
                        }

                        if (value is Expr.Variable && source.Body is Expr.Sequence { Items: [_, var rest] }
                                && !LocalFunctionEntries.Walk(rest).Any(node => ReferenceEquals(node, application))
                            || ReadFormattingLevel(source, value) is not { } incoming)
                        {
                            return false;
                        }

                        seed = Math.Min(seed, incoming.Lower);

                        return true;
                    }
                    );
                }
            ) || seed == long.MaxValue || !recursive)
            {
                return false;
            }

            int fallback = Label();
            owner.Op(IsLess, LabelTag, fallback);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                lower,
                upper
            );
            owner.EmitTypedRegister(0, IntegerTypeBits, seed);
            owner.EmitConstant(positive, 0);
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            owner.EmitConstant(negative, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitGuardedProduct(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom primary }, Erlang.Pattern.Variable item,
                        Erlang.Pattern.Literal { Value: Atom unset }],
                    Body: Expr.Tuple { Items: [var label, Expr.Variable returned, var final] }
                },
                {
                    Guard: null, Patterns: [var skip, Erlang.Pattern.Variable value, Erlang.Pattern.Literal { Value: Atom empty }],
                    Body: var missing
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable input, Erlang.Pattern.Variable type],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Tuple
                            {
                                Items: [
                            var outer, Expr.Tuple { Items: [var constraint, Expr.Variable checkedType] },
                            Expr.Tuple { Items: [var name, Expr.Variable saved, Expr.Variable required] }]
                            }
                        },
                        Expr.Case { Value: Expr.Variable test, Clauses: [_, .., { Guard: null, Patterns: [var unused], Body: var rejected }] } branch]
                    }
                }]
                || !unset.Equals(empty) || !IndependentVariables([skip], value) || item.Name != returned.Name
                || !DistinctBindings(
                    kind,
                    input,
                    type,
                    result
                ) || !IndependentVariables(
                    [unused],
                    kind,
                    input,
                    type,
                    result
                )
                || test.Name != type.Name || required.Name != test.Name || checkedType.Name != test.Name || saved.Name != input.Name
                || !TryFoldSourceConstant(label, out var tag) || !TryFoldSourceConstant(final, out var defined)
                || !TryFoldSourceConstant(outer, out var outerTag) || !TryFoldSourceConstant(constraint, out var innerTag)
                || !TryFoldSourceConstant(name, out var category)
                || ReadDecoratedFailure(missing) is not { Input: Expr.Tuple { Items: [var head, Expr.Variable data, var end] } } first
                || data.Name != value.Name || !TryFoldSourceConstant(head, out var errorTag)
                || !TryFoldSourceConstant(end, out var errorType)
                || ReadDecoratedFailure(rejected) is not { Input: Expr.Variable projected } last || projected.Name != result.Name)
            {
                return false;
            }

            var selectors = new SortedDictionary<Atom, Atom>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in branch.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable check,
                            Right: Expr.Literal { Value: Atom expected }
                        }, Body: Expr.Variable output
                    }
                    || check.Name != kind.Name || output.Name != result.Name || !selectors.TryAdd(key, expected))
                {
                    return false;
                }
            }

            int bits = owner.ReadProjectedArgumentType((function.Name, function.Arity), 0);
            int alternative = Label();
            int regular = Label();
            var order = selectors.Values.Distinct().Reverse().ToArray();
            var labels = order.ToDictionary(atom => atom, _ => Label());
            int valid = Label();
            int bad = Label();
            owner.EmitAtomTest(
                0,
                primary.Name,
                alternative,
                bits
            );
            owner.EmitAtomTest(2, unset.Name, regular);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(defined);
            owner.instructions.WriteByte(Return);
            Mark(alternative);
            owner.EmitAtomTest(2, unset.Name, regular);
            EmitFrameAllocation(2, 0, 4);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(errorTag);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(errorType);
            EmitBranchCall(first.Render, location);
            EmitFormattingError(
                first.Tail,
                first.Prefix,
                first.Position,
                0,
                XRegisterTag,
                0
            );
            Mark(regular);
            EmitOwnedRecordHeap(11, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.LiteralOperand(innerTag);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(category);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(outerTag);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            EmitAtomMatrixSelection(2, bad, selectors.Select(pair => (pair.Key, labels[pair.Value])));
            foreach (var atom in order)
            {
                Mark(labels[atom]);
                owner.EmitAtomTest(
                    0,
                    atom.Name,
                    bad,
                    bits
                );
                if (!atom.Equals(order[^1]))
                {
                    JumpTo(valid);
                }
            }

            Mark(valid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(last.Render, location);
            EmitFormattingError(
                last.Tail,
                last.Prefix,
                last.Position,
                0,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitRecursiveProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.IsInlineFailure
                || function.Clauses is not [_, ..,
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable repeated, var ignored],
                    Body: Expr.Variable same
                },
                { Guard: null, Patterns: [var skip, Erlang.Pattern.Variable kind, Erlang.Pattern.Variable extra], Body: var rejected }]
                || !TryReadPatternAlias(alias, out var binding, out var shape) || same.Name != binding.Name
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Variable key, var third, var fourth]
                }
                || key.Name != repeated.Name || !DistinctBindings(binding, repeated) || !IndependentVariables([third, fourth, ignored], binding, repeated)
                || !IndependentVariables([skip], kind, extra) || !DistinctBindings(kind, extra)
                || ReadDecoratedFailure(rejected) is not
                {
                    Input: Expr.Tuple
                    {
                        Items: [
                    var outer, Expr.Tuple { Items: [var inner, Expr.Variable first] }, Expr.Variable second]
                    }
                } error
                || first.Name != kind.Name || second.Name != extra.Name || !TryFoldSourceConstant(outer, out var outerTag)
                || !TryFoldSourceConstant(inner, out var innerTag))
            {
                return false;
            }

            var pairs = new SortedDictionary<Atom, Expr.Call>(Comparer<Atom>.Create(CompareAtoms));
            var replacements = new SortedSet<Atom>(Comparer<Atom>.Create(CompareAtoms));
            Expr.Call? visit = null;
            Expr.Call? continueWith = null;
            Atom? empty = null;
            bool nil = false;
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row.Guard is not null)
                {
                    return false;
                }

                if (IsEmptyListPattern(row.Patterns[0]) && IndependentVariables(row.Patterns.Skip(1))
                    && IsNilExpression(row.Body) && !nil)
                {
                    nil = true;
                }
                else if (row.Patterns is [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t },
                    Erlang.Pattern.Variable k, Erlang.Pattern.Variable context] && visit is null
                    && row.Body is Expr.List { Items: [Expr.Call call], Tail: Expr.Call rest }
                    && DistinctBindings(
                        h,
                        t,
                        k,
                        context
                    ) && MatchesVariables(
                        call.Arguments,
                        h,
                        k,
                        context
                    )
                    && MatchesVariables(
                        rest.Arguments,
                        t,
                        k,
                        context
                    )
                    && HasOrdinaryClosedTryTarget(call) && HasOrdinaryClosedTryTarget(rest))
                {
                    visit = call;
                    continueWith = rest;
                }
                else if (row.Patterns is [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom label },
                    Erlang.Pattern.Variable child]
                }, Erlang.Pattern.Variable value, Erlang.Pattern.Variable data]
                    && row.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Call nested] }
                    && label.Equals(returned) && DistinctBindings(child, value, data)
                    && MatchesVariables(
                        nested.Arguments,
                        child,
                        value,
                        data
                    ) && HasOrdinaryClosedTryTarget(nested)
                    && pairs.TryAdd(label, nested))
                {
                    continue;
                }
                else if (row.Patterns is [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom original },
                    Erlang.Pattern.Literal { Value: Atom old }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                },
                    Erlang.Pattern.Literal { Value: Atom current }, var unused]
                    && row.Body is Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom updated }, Expr.Literal { Value: Atom replacement },
                        Expr.Variable x, Expr.Variable y]
                    }
                    && original.Equals(tag) && updated.Equals(tag) && replacement.Equals(current)
                    && (empty is null || empty.Equals(old)) && IndependentVariables([unused], a, b)
                    && DistinctBindings(a, b) && x.Name == a.Name && y.Name == b.Name && replacements.Add(current))
                {
                    empty = old;
                }
                else
                {
                    return false;
                }
            }

            if (!nil || visit is null || continueWith is null || empty is null || pairs.Count < 2 || replacements.Count < 2)
            {
                return false;
            }

            int products = Label();
            int wide = Label();
            var update = replacements.Reverse().ToDictionary(atom => atom, _ => Label());
            int existing = Label();
            int narrow = Label();
            var wrapped = pairs.Keys.Reverse().ToDictionary(atom => atom, _ => Label());
            int exhausted = Label();
            int bad = Label();

            owner.EmitNonemptyList(0, products);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(visit, location);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(continueWith, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitDigitCons(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(products);
            owner.EmitTupleArityDispatch(bad, [(2, narrow), (4, wide)], typeFailure: exhausted);
            Mark(wide);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitAtomTest(3, tag.Name, bad);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitAtomTest(3, empty.Name, existing);
            owner.EmitTuplePart(0, 2, 4);
            owner.EmitTuplePart(0, 3, 5);
            EmitAtomMatrixSelection(1, existing, replacements.Select(atom => (atom, update[atom])));
            foreach (var atom in replacements.Reverse())
            {
                Mark(update[atom]);
                EmitOwnedRecordHeap(5, 6);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(atom);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 5);
                owner.instructions.WriteByte(Return);
            }

            Mark(existing);
            owner.Op(ExactEqualTest, LabelTag, bad);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
            Mark(narrow);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 0);
            EmitAtomMatrixSelection(3, bad, pairs.Keys.Select(atom => (atom, wrapped[atom])));
            foreach (var (label, call) in pairs.Reverse())
            {
                Mark(wrapped[label]);
                EmitFrameAllocation(3, 0);
                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(label);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }

            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 0, bad);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            EmitFrameAllocation(3, 0, 7);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(innerTag);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(outerTag);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCall(error.Render, location);
            EmitFormattingError(
                error.Tail,
                error.Prefix,
                error.Position,
                0,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
