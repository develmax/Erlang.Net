using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A one-argument wrapper seeds its accumulator with a proper list.  Every returning
        // edge either preserves that list or constructs a new prefix ahead of the previous one.
        private bool HasListCursorResult(Expr.Call wrapper)
        {
            return HasFixedCallResult(
                wrapper,
                body =>
            {
                if (body is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, var initial] } call
                    || !Proper(initial, null) || owner.IsDeclaredNative((call.Function, 2))
                    || !localFunctions.TryGetValue((call.Function, 2), out var worker))
                {
                    return false;
                }

                return worker.Clauses.All(row => row.Patterns is [_, Erlang.Pattern.Variable acc]
                    && !IsWildcard(acc) && Returns(row.Body, acc.Name, worker.Name));
            }
            );

            static bool Returns(Expr value, string acc, string worker) => value switch
            {
                Expr.Case branch => branch.Clauses.All(row => Returns(row.Body, acc, worker)),
                Expr.Tuple { Items: [var result, _] } => Proper(result, acc),
                Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, var update] } next =>
                    next.Function == worker && Proper(update, acc),
                _ => false
            };

            static bool Proper(Expr value, string? acc)
            {
                while (value is Expr.List list)
                {
                    if (list.Tail is null)
                    {
                        return true;
                    }
                    value = list.Tail;
                }
                if (value is Expr.Variable item)
                {
                    return item.Name == acc;
                }
                if (value is not Expr.Literal literal)
                {
                    return false;
                }
                var tail = literal.Value;
                while (tail is Cons cell)
                {
                    tail = cell.Tail;
                }

                return tail is Nil;
            }
        }

        private sealed record ComparedCursor(
            Expr.Call First,
            Expr.Call Second,
            Expr.Call Form,
            Term Token,
            Term Insert,
            Atom Miss
        );

        private ComparedCursor? ReadComparedCursor(FunctionDefinition function)
        {
            if (owner.IsDeclaredNative((function.Name, 3)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable previous, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable rest] },
                            Value: Expr.Call read
                        }, Expr.Case
                        {
                            Value: Expr.Variable candidate, Clauses: [
                            { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Atom miss } },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable old], Body: Expr.Literal duplicate },
                            {
                                Guard: null, Patterns: [var alternative], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                        Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable after]
                                        }, Value: Expr.Call trim
                                    },
                                    Expr.Case
                                    {
                                        Value: Expr.Variable suffix, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.List
                                            {
                                                Items: [Erlang.Pattern.Literal token],
                                                Tail: Erlang.Pattern.Variable tail
                                            }], Body: Expr.Tuple
                                            {
                                                Items: [Expr.Variable found,
                                                Expr.Call
                                                {
                                                    Arguments: [Expr.List
                                                    {
                                                        Items: [Expr.Literal insert, Expr.Variable left,
                                                    Expr.Variable right], Tail: null
                                                    }, Expr.Variable handle]
                                                } join]
                                            }
                                        },
                                        { Guard: null, Patterns: [var other], Body: Expr.Literal error }]
                                    }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    previous,
                    context,
                    name,
                    rest,
                    prefix,
                    after
                ) || !IsEmptyListPattern(nil)
                || !IsWildcard(alternative) || !IsWildcard(other) || !IsWildcard(tail) || old.Name != previous.Name
                || candidate.Name != name.Name || found.Name != name.Name || suffix.Name != after.Name
                || !duplicate.Value.Equals(miss) || !error.Value.Equals(miss) || left.Name != prefix.Name || right.Name != name.Name
                || handle.Name != context.Name || !MatchesVariables(read.Arguments, input) || !MatchesVariables(trim.Arguments, rest)
                || !HasListCursorResult(read) || !HasListCursorResult(trim) || !TryResolveOrdinaryCallTarget(join, out _))
            {
                return null;
            }

            return new(
                read,
                trim,
                join,
                token.Value,
                insert.Value,
                miss
            );
        }

        private bool TryEmitComparedCursor(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadComparedCursor(function) is not { } plan
                || !HasFramedCursorInput(function))
            {
                return false;
            }
            int miss = Label();
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            var at = EmitBranchCall(plan.First, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                0
            );
            owner.Op(ExactNotEqualTest, LabelTag, miss);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(Nil.Value);
            owner.Op(ExactNotEqualTest, LabelTag, miss);
            owner.EmitTypedRegister(0, ConsTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(2, ProperListTypeBits, registerTag: YRegisterTag);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitSlotKills([2]);
            at = EmitBranchCall(plan.Second, at);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, miss);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Token);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.LiteralOperand(plan.Insert), 0, 0);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(plan.Form, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(plan.Miss, 0);
            owner.EmitFrameReturn(3);

            return true;
        }

        private sealed record PrefixedCursor(
            Term Marker,
            Expr.Call Parse,
            Expr.Call Next,
            Expr.Call Skip,
            Expr.Call Read,
            Expr.Call Form,
            Term Token,
            Term Join,
            Term End,
            Term Miss,
            (Integer Key, Term Tail)[] Keys
        );

        private PrefixedCursor? ReadPrefixedCursor(FunctionDefinition function)
        {
            if (owner.IsDeclaredNative((function.Name, 2)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal marker],
                        Tail: Erlang.Pattern.Variable input
                    }, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable label,
                                Erlang.Pattern.Variable tail]
                            }, Value: Expr.Call parse
                        },
                            Expr.Case
                        {
                            Value: Expr.Case { Value: Expr.Variable selector, Clauses: var options }, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal rejected], Body: Expr.Literal miss },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal selected], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Variable a,
                                        Erlang.Pattern.Variable left]
                                        }, Value: Expr.Call next
                                    },
                                    Expr.Case
                                    {
                                        Value: Expr.Variable tested, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.List
                                            {
                                                Items: [Erlang.Pattern.Literal token],
                                                Tail: Erlang.Pattern.Variable right
                                            }], Body: Expr.Sequence
                                            {
                                                Items: [
                                                Expr.Match
                                                {
                                                    Pattern: Erlang.Pattern.Tuple
                                                    {
                                                        Items: [Erlang.Pattern.Variable b,
                                                    Erlang.Pattern.Variable rest]
                                                    }, Value: Expr.Call skip
                                                },
                                                Expr.Match
                                                {
                                                    Pattern: Erlang.Pattern.Tuple
                                                    {
                                                        Items: [Erlang.Pattern.Variable name,
                                                    Erlang.Pattern.Variable unused]
                                                    }, Value: Expr.Call read
                                                },
                                                Expr.Case
                                                {
                                                    Value: Expr.Variable key, Clauses: [
                                                    { Guard: null, Patterns: [var nil], Body: Expr.Literal absent },
                                                    {
                                                        Guard: null, Patterns: [var any], Body: Expr.Call
                                                        {
                                                            Arguments: [
                                                        Expr.List
                                                            {
                                                                Items: [Expr.Variable value, Expr.Variable second, Expr.Literal insert,
                                                            Expr.Variable first, Expr.Variable original, Expr.Literal end], Tail: null
                                                            },
                                                        Expr.Variable handle]
                                                        } form
                                                    }]
                                                }]
                                            }
                                        },
                                        { Guard: null, Patterns: [var other], Body: Expr.Literal invalid }]
                                    }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    context,
                    label,
                    tail,
                    a,
                    left,
                    right,
                    b,
                    rest,
                    name
                )
                || !IndependentVariables(
                    [unused],
                    input,
                    context,
                    label,
                    tail,
                    a,
                    left,
                    right,
                    b,
                    rest,
                    name
                )
                || selector.Name != label.Name || tested.Name != left.Name || key.Name != name.Name
                || !IsEmptyListPattern(nil) || !IsWildcard(any) || !IsWildcard(other) || selected.Value.Equals(rejected.Value)
                || !absent.Value.Equals(miss.Value) || !invalid.Value.Equals(miss.Value)
                || handle.Name != context.Name || value.Name != name.Name || original.Name != label.Name || first.Name != a.Name || second.Name != b.Name
                || !MatchesVariables(parse.Arguments, input) || !MatchesVariables(next.Arguments, tail)
                || !MatchesVariables(skip.Arguments, right) || !MatchesVariables(read.Arguments, rest)
                || !HasListCursorResult(parse) || !HasListCursorResult(next) || !HasListCursorResult(skip) || !HasListCursorResult(read)
                || !TryResolveOrdinaryCallTarget(form, out _)
                || options is not [_, _, .., { Guard: null, Patterns: [var fallback], Body: Expr.Literal never }]
                || !IsWildcard(fallback) || !never.Value.Equals(rejected.Value))
            {
                return null;
            }
            var keys = new List<(Integer Key, Term Tail)>();
            foreach (var row in options.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons { Head: Integer head, Tail: Cons suffix } }],
                        Body: Expr.Literal match
                    } || !match.Value.Equals(selected.Value) || keys.Any(k => k.Key.Equals(head)))
                {
                    return null;
                }
                keys.Add((head, suffix));
            }

            return new(
                marker.Value,
                parse,
                next,
                skip,
                read,
                form,
                token.Value,
                insert.Value,
                Term.List(end.Value),
                miss.Value,
                keys.OrderByDescending(k => k.Key.Value).ToArray()
            );
        }

        private bool TryEmitPrefixedCursor(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadPrefixedCursor(function) is not { } plan
                || !HasFramedCursorInput(function))
            {
                return false;
            }

            var labels = plan.Keys.Select(_ => Label()).ToArray();
            int proceed = Label();
            int miss = Label();
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(plan.Marker);
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 3);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(plan.Parse, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                2
            );
            owner.Op(IsNonemptyList, LabelTag, miss);
            owner.Operand(YRegisterTag, 2);
            owner.Op(GetList, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitMembershipSelect(1, miss, plan.Keys.Select((pair, i) => ((Term)pair.Key, labels[i])).Reverse());
            for (int i = 0; i < labels.Length; ++i)
            {
                Mark(labels[i]);
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.EmitTypedRegister(2, ProperListTypeBits);
                owner.LiteralOperand(plan.Keys[i].Tail);
                if (i + 1 < labels.Length)
                {
                    JumpTo(proceed);
                }
            }
            Mark(proceed);
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(plan.Next, at);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Token);
            at = EmitBranchCall(plan.Skip, at);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                0
            );
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(plan.Read, at);
            owner.EmitTuplePart(0, 0, 0);
            owner.Op(ExactNotEqualTest, LabelTag, miss);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.LiteralOperand(Nil.Value);
            EmitOwnedRecordHeap(5 * ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, 2);
            owner.LiteralOperand(plan.End);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 1, 1);
            EmitBranchCons(() => owner.LiteralOperand(plan.Join), 1, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            ReloadOutgoingY(3, 1);
            EmitRetiredBranch(plan.Form, 4, at);
            Mark(miss);
            owner.EmitConstant(plan.Miss, 0);
            owner.EmitFrameReturn(4);

            return true;
        }
    }
}
