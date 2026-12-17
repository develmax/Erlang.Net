using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Integer[]? ReadNumericAlternatives(Expr? expression, Erlang.Pattern.Variable input)
        {
            if (expression is not Expr.GuardAlternatives { Items.Count: >= 2 } alternatives || IsWildcard(input))
            {
                return null;
            }

            var values = new List<Integer>();
            foreach (var branch in alternatives.Items)
            {
                if (branch is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual, Left: Expr.Variable test,
                        Right: Expr.Literal { Value: Integer key }
                    } || test.Name != input.Name)
                {
                    return null;
                }

                values.Add(key);
            }

            return values.ToArray();
        }

        private bool TryEmitPaddedPrefix(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer first },
                        Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest
                    }],
                    Guard: var guard, Body: Expr.List { Items: [var copied, Expr.Variable kept], Tail: Expr.Variable returned }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer same }],
                        Tail: Erlang.Pattern.Variable a
                    }], Body: Expr.List { Items: [var original, var insert], Tail: Expr.Variable x }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer next }],
                        Tail: Erlang.Pattern.Variable b
                    }], Body: Expr.List { Items: [var prepend, var retained], Tail: Expr.Variable y }
                },
                { Guard: null, Patterns: [AliasPattern alias], Body: Expr.List { Items: [var one, var two], Tail: Expr.Variable whole } }]
                || !first.Equals(same) || first.Value <= next.Value || !DistinctBindings(item, rest)
                || kept.Name != item.Name || returned.Name != rest.Name || x.Name != a.Name || y.Name != b.Name
                || IsWildcard(a) || IsWildcard(b) || ReadNumericAlternatives(guard, item) is not { } tests
                || !TryFoldSourceConstant(copied, out var copy) || !copy.Equals(first)
                || !TryFoldSourceConstant(original, out var prefix) || !prefix.Equals(first)
                || !TryFoldSourceConstant(retained, out var adjacent) || !adjacent.Equals(next)
                || !TryFoldSourceConstant(insert, out var padding) || !TryFoldSourceConstant(prepend, out var before)
                || !TryFoldSourceConstant(one, out var front) || !TryFoldSourceConstant(two, out var back)
                || !TryReadPatternAlias(alias, out var bound, out var pattern) || IsWildcard(bound) || bound.Name != whole.Name
                || pattern is not Erlang.Pattern.List { Items: [var head], Tail: { } tail }
                || !IndependentVariables([head, tail], bound))
            {
                return false;
            }

            int leading = Label();
            int identity = Label();
            int pad = Label();
            int secondary = Label();
            int other = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitIntegerColumn(1, other, [(first, leading), (next, secondary)]);
            Mark(leading);
            owner.EmitNonemptyList(2, pad);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            foreach (var key in tests.SkipLast(1))
            {
                EmitColumnComparison(
                    1,
                    key,
                    identity,
                    NumericNotEqualTest
                );
            }

            EmitColumnComparison(
                1,
                tests[^1],
                pad,
                NumericEqualTest
            );
            Mark(identity);
            owner.instructions.WriteByte(Return);
            Mark(pad);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 3);
            EmitBranchCons(() => owner.LiteralOperand(padding), 2, 0);
            EmitFormattingCons(() => owner.LiteralOperand(first));
            owner.instructions.WriteByte(Return);
            Mark(secondary);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormattingCons(() => owner.LiteralOperand(before));
            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitFormattingCons(() => owner.LiteralOperand(back));
            EmitFormattingCons(() => owner.LiteralOperand(front));
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitComparedPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.List
                                {
                                    Items: [Erlang.Pattern.Variable head,
                            Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable tail
                                }, Value: Expr.Call prepare
                            } match,
                        Expr.List
                            {
                                Tail: null, Items: [Expr.Variable original, var before, Expr.Variable a, Expr.Variable b,
                            Expr.Call
                                {
                                    Arguments: [Expr.Variable cursor,
                                Expr.Binary { Operator: ErlangOperators.NumericNotEqual, Left: Expr.Variable check, Right: var nil },
                                Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable key, Right: var compare }]
                                } call,
                            var after]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    context,
                    head,
                    second,
                    tail
                ) || !MatchesVariables(prepare.Arguments, input)
                || !HasOrdinaryClosedTryTarget(prepare) || !HasOrdinaryClosedTryTarget(call)
                || original.Name != context.Name || check.Name != context.Name || a.Name != head.Name || b.Name != second.Name
                || cursor.Name != tail.Name || key.Name != head.Name || !IsNilExpression(nil)
                || !TryFoldSourceConstant(before, out var prefix) || !TryFoldSourceConstant(after, out var suffix)
                || !TryFoldSourceConstant(compare, out var expected)
                || localFunctions[(prepare.Function, 1)].Clauses.Any(row => row.Body is not Expr.List { Items.Count: > 0 }))
            {
                return false;
            }

            int bad = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            var at = EmitBranchCall(prepare, location);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.EmitNonemptyList(1, bad);
            owner.EmitListParts(
                1,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactNotEqual, 2));
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.NumericEqual, 2));
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(expected);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCall(call, at);
            EmitOwnedRecordHeap(5 * ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0, new Cons(suffix, Nil.Value));
            EmitDigitCons(YRegisterTag, 0);
            EmitDigitCons(YRegisterTag, 1);
            EmitFormattingCons(() => owner.LiteralOperand(prefix));
            EmitDigitCons(YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            EmitBinaryDetailBadMatch(bad, match, prepare);

            return true;
        }

        private bool TryEmitListGuardColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: null }],
                    Guard: var test, Body: var constant
                }, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer dispatch },
                        Erlang.Pattern.Literal { Value: Integer prefix }], Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Call delegateCall
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Tuple { Items: [var tag, Expr.Variable original] }]
                    } reject
                }]
                || ReadNumericAlternatives(test, first) is not { } initial || !TryFoldSourceConstant(constant, out var accepted)
                || IsWildcard(tail) || IsWildcard(input) || !MatchesVariables(delegateCall.Arguments, tail)
                || original.Name != input.Name || !TryFoldSourceConstant(tag, out var reason)
                || !HasOrdinaryClosedTryTarget(delegateCall) || !HasOrdinaryClosedTryTarget(reject))
            {
                return false;
            }

            var choices = new Dictionary<Integer, Integer[]> { [dispatch] = [] };
            foreach (var row in function.Clauses.Skip(1).SkipLast(2))
            {
                if (row.Patterns is not [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer key },
                        Erlang.Pattern.Variable member], Tail: null
                    }]
                    || ReadNumericAlternatives(row.Guard, member) is not { } tests || !TryFoldSourceConstant(row.Body, out var value)
                    || !value.Equals(accepted) || !choices.TryAdd(key, tests))
                {
                    return false;
                }
            }

            // Share identical final guard tests only after the proper-tail
            // check. All paths use the same register and continuations.
            int pairs = Label();
            var keys = choices.Keys.OrderByDescending(key => key.Value).ToArray();
            var labels = keys.ToDictionary(key => key, _ => Label());
            var shared = choices.Where(pair => pair.Value.Length != 0)
                .GroupBy(pair => pair.Value[^1])
                .Where(group => group.Count() > 1)
                .ToDictionary(group => group.Key, group => (Site: group.Min(pair => pair.Key.Value), Target: Label()));
            int success = Label();
            int failure = Label();

            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, pairs);
            foreach (var key in initial)
            {
                EmitColumnComparison(
                    1,
                    key,
                    success,
                    NumericNotEqualTest
                );
            }

            Mark(pairs);
            EmitIntegerColumn(1, failure, keys.Select(key => (key, labels[key])));
            foreach (var key in keys)
            {
                Mark(labels[key]);
                owner.EmitNonemptyList(2, failure);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                var chain = choices[key];
                if (chain.Length == 0)
                {
                    EmitColumnComparison(1, prefix, failure);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitPreparedTail(delegateCall, location);
                    continue;
                }

                owner.EmitNilTest(XRegisterTag, 2, failure);
                bool common = shared.TryGetValue(chain[^1], out var suffix);
                bool branch = common && suffix.Site != key.Value;
                for (int i = 0; i < chain.Length - 1; i++)
                {
                    if (branch && i == chain.Length - 2)
                    {
                        EmitColumnComparison(
                            1,
                            chain[i],
                            suffix.Target,
                            NumericEqualTest
                        );
                    }
                    else
                    {
                        EmitColumnComparison(
                            1,
                            chain[i],
                            success,
                            NumericNotEqualTest
                        );
                    }
                }

                if (!branch)
                {
                    if (common)
                    {
                        Mark(suffix.Target);
                    }

                    EmitColumnComparison(
                        1,
                        chain[^1],
                        failure,
                        NumericEqualTest
                    );
                }

                if (!key.Equals(keys[^1]))
                {
                    JumpTo(success);
                }
            }

            Mark(success);
            owner.EmitLiteralReturn(accepted);
            Mark(failure);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reason);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(reject, location);

            return true;
        }
    }
}
