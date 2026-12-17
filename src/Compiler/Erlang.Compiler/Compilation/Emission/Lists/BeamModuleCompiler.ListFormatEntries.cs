using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitListFormatEntries(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitSingletonPrefixReuse(function) || TryEmitConditionalHead(function),
                2 => TryEmitPairedChoiceAppend(function),
                3 => TryEmitRecursiveFormatAppend(function),
                4 => TryEmitConsConsumer(function),
                _ => false
            };
        }

        private bool TryEmitSingletonPrefixReuse(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: null }],
                    Body: Expr.List { Items: [Expr.Literal prefix, Expr.Variable item], Tail: null }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable list], Body: Expr.Variable original }]
                || IsWildcard(head) || IsWildcard(list) || head.Name != item.Name || list.Name != original.Name
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (_, site) => site.Arguments[0] is Expr.Call
                    {
                        Function: AutoImportNames.IntegerToList, Arguments.Count: 1 or 2
                    } convert && owner.ResolvesErlangBif(convert)
                ))
            {
                return false;
            }

            // A successful integer conversion always yields a non-empty proper
            // list. Reuse it instead of reconstructing [Head] after the length test.
            int other = Label();
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsNil, LabelTag, other);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            EmitOwnedRecordHeap(2, 1);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(other);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitConditionalHead(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal setting] } probe,
                        Clauses: [
                        {
                            Guard: null, Patterns: [var marker], Body: Expr.Case
                            {
                                Value: Expr.Call transform, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List
                                    {
                                        Items: [Erlang.Pattern.Variable only], Tail: null
                                    }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable one] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List
                                    {
                                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable next], Tail: null
                                    }],
                                    Body: Expr.Tuple { Items: [Expr.Literal same, Expr.Variable two] }
                                },
                                { Guard: null, Patterns: [var nil], Body: Expr.Variable empty }]
                            }
                        },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Variable other }]
                    }
                }]
                || !DistinctBindings(input, only) || !DistinctBindings(input, first)
                || !IsWildcard(next) && !DistinctBindings(input, first, next)
                || !TryResolveOrdinaryCallTarget(probe, out _) || !TryResolveOrdinaryCallTarget(transform, out _)
                || ReadClosedPattern(marker) is not { } expected || !MatchesVariables(transform.Arguments, input)
                || !tag.Equals(same.Value) || one.Name != only.Name || two.Name != first.Name
                || !IsWildcard(ignored) || ReadClosedListPattern(nil) is not Nil
                || empty.Name != input.Name || other.Name != input.Name)
            {
                return false;
            }

            int singleton = Label();
            int success = Label();
            int emptyList = Label();
            int unchanged = Label();
            int bad = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(setting.Value, 1);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(probe, location);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(transform, at);
            EmitProjectList(
                0,
                1,
                2,
                emptyList
            );
            EmitProjectionTest(IsNonemptyList, 2, singleton);
            owner.Op(GetTail, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            EmitProjectionTest(IsNil, 2, bad);
            JumpTo(success);
            Mark(singleton);
            EmitProjectionTest(IsNil, 2, bad);
            Mark(success);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(tag, 1);
            owner.EmitFrameReturn(1);
            Mark(emptyList);
            EmitProjectionTest(IsNil, 0, bad);
            Mark(unchanged);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(bad, null);

            return true;
        }

        private void EmitFormatCons(
            int headTag,
            int head,
            int? tailTag,
            int tail,
            int target,
            int targetTag = XRegisterTag
        )
        {
            owner.Op(PutList, headTag, head);
            if (tailTag is int tag)
            {
                owner.Operand(tag, tail);
            }
            else
            {
                owner.LiteralOperand(Nil.Value);
            }

            owner.Operand(targetTag, target);
        }

        private void EmitPairedFormatResult(int saved, int slots)
        {
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, saved);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitPairedChoiceAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable choice],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable letter, Erlang.Pattern.Variable tail] },
                            Value: Expr.Case
                            {
                                Value: Expr.Variable tested, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal marker],
                                    Body: Expr.Tuple { Items: [var initial, var rest] }
                                },
                                {
                                    Guard: null, Patterns: [var ignored],
                                    Body: Expr.Tuple { Items: [var fallback, Expr.List { Items: [Expr.Variable retained], Tail: null }] }
                                }]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Call prefix, Right: Expr.Variable suffix
                            } append
                        },
                        Expr.Tuple { Items: [Expr.Variable value, Expr.Variable last] }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    choice,
                    letter,
                    tail,
                    result
                ) || !IsWildcard(ignored)
                || choice.Name != tested.Name || choice.Name != retained.Name || letter.Name != suffix.Name
                || result.Name != value.Name || tail.Name != last.Name || !MatchesVariables(prefix.Arguments, input)
                || !TryResolveOrdinaryCallTarget(prefix, out _) || !TryFoldSourceConstant(initial, out var left)
                || !TryFoldSourceConstant(rest, out var saved) || !TryFoldSourceConstant(fallback, out var right))
            {
                return false;
            }

            int other = Label();
            int join = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 2);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(marker.Value);
            owner.EmitConstant(saved, 0, YRegisterTag);
            owner.EmitConstant(left, 1, YRegisterTag);
            JumpTo(join);
            Mark(other);
            EmitOwnedRecordHeap(2, 2);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                1
            );
            SaveOutgoingX(1, 0);
            owner.EmitConstant(right, 1, YRegisterTag);
            Mark(join);
            var at = EmitBranchCall(prefix, location);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 2);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitPairedFormatResult(0, 2);

            return true;
        }

        private bool TryEmitRecursiveFormatAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable token, Erlang.Pattern.Variable suffix],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Left: Expr.Call
                        {
                            Arguments: [
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable parameter, Right: var end
                                } inner
                            } outer,
                                Expr.List { Tail: Expr.Variable tail } arguments]
                        } render,
                        Right: Expr.Call { Module: null, DynamicRemote: false } recur
                    } combine
                },
                { Guard: null, Body: var fallback } other]
                || !HasUnconditionalParameters(other) || !TryFoldSourceConstant(fallback, out var done)
                || !TryFoldSourceConstant(prefix, out var leading) || !TryFoldSourceConstant(end, out var trailing)
                || parameter.Name != token.Name || tail.Name != suffix.Name
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable) || tuple.Items.Count != arguments.Items.Count
                || !TryResolveOrdinaryCallTarget(render, out _) || !MatchesVariables(
                    recur.Arguments,
                    rest,
                    token,
                    suffix
                )
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, 3)))
            {
                return false;
            }

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([rest, token, suffix, .. fields]) || !MatchesVariables(arguments.Items, fields))
            {
                return false;
            }

            // Save the carrier once, then extract its fields at the first
            // construction. Preserve the cursor for the recursive call.
            int stop = Label();
            EmitProjectList(
                0,
                3,
                0,
                stop
            );
            EmitTupleArityGuard(3, fields.Length, stop);
            EmitFrameAllocation(4, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(trailing, 1);
            var at = location;
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(leading, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(2 * fields.Length, 1);
            for (int index = 0; index < fields.Length; index++)
            {
                owner.EmitTuplePart(
                    0,
                    index,
                    index + 1,
                    YRegisterTag
                );
            }

            for (int index = fields.Length; index > 0; index--)
            {
                bool last = index == fields.Length;
                EmitFormatCons(
                    XRegisterTag,
                    index,
                    last ? YRegisterTag : XRegisterTag,
                    last ? 2 : index + 1,
                    index
                );
            }

            EmitRangeTrim(1, 3);
            at = EmitBranchCall(render, at);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(recur, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(combine.SourceLine, ref at);
            EmitAppendTail(1);
            Mark(stop);
            owner.EmitLiteralReturn(done);

            return true;
        }

        // Prove a closed two-way dispatch recursively. A function reference,
        // exported caller or lexical shadowing invalidates the proof.
        private bool HasForwardedSelector(FunctionDefinition target, Atom first, Atom second)
        {
            var visited = new HashSet<(string, int)>();
            var seen = new HashSet<Atom>();

            return Track(target) && seen.Count == 2;

            bool Track(FunctionDefinition function)
            {
                if (!visited.Add((function.Name, function.Arity)))
                {
                    return true;
                }

                return !function.IsInlineFailure && !owner.IsDeclaredNative((function.Name, function.Arity))
                    && HasOnlyLocalCalls(
                        function,
                        function.Arity,
                        (caller, site) =>
                    {
                        if (site.Arguments[0] is Expr.Literal { Value: Atom choice })
                        {
                            seen.Add(choice);

                            return choice.Equals(first) || choice.Equals(second);
                        }

                        if (site.Arguments[0] is not Expr.Variable argument || caller.Arity == 0)
                        {
                            return false;
                        }

                        var rows = caller.Clauses.Where(row => LocalFunctionEntries.Walk(row.Body)
                            .Any(node => ReferenceEquals(node, site))).ToArray();

                        return rows.Length == 1 && rows[0].Patterns[0] is Erlang.Pattern.Variable value
                            && !IsWildcard(value) && argument.Name == value.Name
                            && !LocalFunctionEntries.Walk(rows[0].Body).Any(node => node is Expr.Fun
                                or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension)
                            && Track(caller);
                    }
                    );
            }
        }

        private bool TryEmitConsConsumer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable mode, Erlang.Pattern.Variable destination,
                        Erlang.Pattern.Variable head, Erlang.Pattern.Variable tail],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable list, Value: Expr.List
                            {
                                Items: [Expr.Variable first], Tail: Expr.Variable rest
                            }
                        },
                            Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom invoke }],
                                Body: Expr.Call consume
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom retain }],
                                Body: Expr.Variable result
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    mode,
                    destination,
                    head,
                    tail,
                    list
                ) || mode.Name != selected.Name
                || first.Name != head.Name || rest.Name != tail.Name || result.Name != list.Name
                || !MatchesVariables(consume.Arguments, destination, list) || !TryResolveOrdinaryCallTarget(consume, out _)
                || invoke.Equals(retain) || !HasForwardedSelector(function, invoke, retain))
            {
                return false;
            }

            int apply = Label();
            EmitOwnedRecordHeap(2, 4);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                3,
                2
            );
            owner.EmitAtomTest(0, retain.Name, apply);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(apply);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            EmitPreparedTail(consume, location);

            return true;
        }
    }
}
