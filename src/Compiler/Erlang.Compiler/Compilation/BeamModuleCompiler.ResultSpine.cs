using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitResultSpine(int frame, IReadOnlyList<(int Saved, Term? Constant)> prefix)
        {
            EmitOwnedRecordHeap((prefix.Count + 1) * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            foreach (var (slot, constant) in prefix.Reverse())
            {
                if (constant is not null)
                {
                    EmitBranchCons(() => owner.LiteralOperand(constant), 0, 0);
                }
                else
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, 0);
                }
            }
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitCallSpine(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable parameter],
                    Body: Expr.List
                    {
                        Tail: null, Items: [Expr.Call { Arguments.Count: 0 } start,
                        Expr.Call { Arguments: [Expr.Literal title] } second,
                        Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable source, Right: Expr.Literal suffix } append,
                        Expr.Call { Arguments.Count: 0 } finish]
                    }
                }]
                && !IsWildcard(parameter) && source.Name == parameter.Name
                && new[] { start, second, finish }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                EmitBranchFrame(1, 2);
                var at = EmitBranchCall(start, location);
                SaveOutgoingX(0, 1);
                owner.EmitConstant(title.Value, 0);
                at = EmitBranchCall(second, at);
                owner.Op(Swap, YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(suffix.Value, 1);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                SaveOutgoingX(0, 0);
                EmitBranchCall(finish, at);
                EmitResultSpine(3, [(1, null), (2, null), (0, null)]);

                return true;
            }

            if (function.Clauses is [
                {
                    Guard: null, Body: Expr.List
                    {
                        Tail: null, Items: [
                    Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Literal input] } create] } first,
                    Expr.Call { Function: AutoImportNames.ListToBinary, Arguments: [var list] } convert,
                    Expr.Call { Arguments: [Expr.Call { Arguments.Count: 0 } done] } last]
                    }
                } only]
                && HasUnconditionalParameters(only) && owner.ResolvesErlangBif(convert)
                && AttributeLiteral.TryNormalizeConstant(list, out var bytes)
                && new[] { create, first, done, last }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                var data = new List<byte>();
                while (bytes is Cons { Head: Integer octet } cell && octet.Value >= byte.MinValue && octet.Value <= byte.MaxValue)
                {
                    data.Add((byte)octet.Value);
                    bytes = cell.Tail;
                }
                if (bytes is not Nil)
                {
                    return false;
                }

                EmitFrameAllocation(0, 1);
                EmitFrameInitialization(0, 1);
                owner.EmitConstant(input.Value, 0);
                var at = EmitBranchCall(create, location);
                at = EmitBranchCall(first, at);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(done, at);
                EmitBranchCall(last, at);
                EmitResultSpine(1, [(0, null), (0, new BitString(data.ToArray()))]);

                return true;
            }

            if (function.Clauses is [{ Guard: null, Patterns: [Erlang.Pattern.Variable arg, var ignored], Body: Expr.Sequence peer }]
                && !IsWildcard(arg) && IndependentVariables([ignored], arg))
            {
                return TryEmitConditionalSpine(arg, ignored, peer);
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable context, var empty], Body: var body },
                { Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Call fallback }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(a, b)
                || !MatchesVariables(fallback.Arguments, a, b) || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            var expressions = body is Expr.Sequence sequence ? sequence.Items : new Expr[] { body };
            if (expressions is not [.., Expr.List
                {
                    Tail: null, Items: [Expr.Call init,
                    Expr.Call { Arguments: [Expr.Literal value] } top, var middle, Expr.Call { Arguments.Count: 0 } end]
                }]
                || !AttributeLiteral.TryNormalizeConstant(middle, out var literal)
                || new[] { init, top, end }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            Func<BeamSourceLocation>? prepare = null;
            if (expressions.Count != 1 || init.Arguments.Count > 0)
            {
                prepare = ReadSpinePrefix(context, expressions, init);
                if (prepare is null)
                {
                    return false;
                }
            }

            int alternative = Label();
            owner.EmitNilTest(XRegisterTag, 1, alternative);
            EmitFrameAllocation(prepare is null ? 0 : 1, 2);
            EmitFrameInitialization(0, prepare is null ? 2 : 1);
            var previous = EmitBranchCall(init, prepare?.Invoke() ?? location);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(value.Value, 0);
            previous = EmitBranchCall(top, previous);
            SaveOutgoingX(0, 0);
            EmitBranchCall(end, previous);
            EmitResultSpine(2, [(1, null), (0, null), (0, literal)]);
            Mark(alternative);
            EmitPreparedTail(fallback, location);

            return true;
        }

        private Func<BeamSourceLocation>? ReadSpinePrefix(
            Erlang.Pattern.Variable context,
            IReadOnlyList<Expr> statements,
            Expr.Call init
        )
        {
            if (statements is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable a, Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Literal first, Expr.Variable src]
                    } read
                },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable b, Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Literal second, Expr.Variable same]
                    } select
                },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable c, Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Literal third, Expr.Variable part]
                    } inspect
                }, _]
                || !DistinctBindings(
                    context,
                    a,
                    b,
                    c
                ) || context.Name != src.Name || same.Name != src.Name || part.Name != b.Name
                || init.Arguments is not [Expr.Literal format, Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable x, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Literal label, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Variable y, Right: Expr.Literal suffix
                                } inner
                            } secondAppend
                        }
                    } firstAppend
                } outer]
                || x.Name != a.Name || y.Name != c.Name || AppendPrefix(separator) is not { Count: > 0 } cells
                || cells.Any(item => item is not Expr.Literal)
                || new[] { read, select, inspect }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return () =>
            {
                SaveOutgoingX(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(first.Value, 0);
                var at = EmitBranchCall(read, location);
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
                owner.EmitConstant(second.Value, 0);
                at = EmitBranchCall(select, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(third.Value, 0);
                at = EmitBranchCall(inspect, at);
                owner.EmitConstant(suffix.Value, 1);
                owner.EmitArithmeticLine(inner.SourceLine, ref at);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(label.Value, 0);
                owner.EmitArithmeticLine(secondAppend.SourceLine, ref at);
                EmitAppend();
                EmitOwnedRecordHeap(cells.Count * ConsHeapWords, 1);
                for (int i = cells.Count - 1; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(((Expr.Literal)cells[i]).Value), 0, i == 0 ? 1 : 0);
                }
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1]);
                owner.EmitArithmeticLine(firstAppend.SourceLine, ref at);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(prefix.Value, 0);
                owner.EmitArithmeticLine(outer.SourceLine, ref at);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(format.Value, 0);

                return at;
            };
        }

        private bool TryEmitConditionalSpine(Erlang.Pattern.Variable arg, Erlang.Pattern ignored, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable head, Value: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Literal key, Expr.Variable source]
                        } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Literal first, Expr.Literal left]
                            } one
                        },
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Literal second, Expr.Literal right]
                            } two
                        }]
                    }
                },
                    Expr.List
                {
                    Tail: null, Items: [Expr.Variable retained, Expr.Call { Arguments: [Expr.Literal input] } make,
                        Expr.Literal before, Expr.Call
                    {
                        Arguments: [Expr.Literal format, Expr.List
                        {
                            Tail: null, Items: [
                            Expr.Call { Arguments: [Expr.Literal lookup, Expr.Variable again] } read]
                        }]
                    } display,
                        Expr.Literal after, Expr.Call { Arguments.Count: 0 } finish]
                }]
                || !DistinctBindings(head, arg) || !IndependentVariables([ignored], arg, head) || !IsWildcard(any)
                || retained.Name != head.Name || source.Name != arg.Name || again.Name != arg.Name
                || new[] { query, one, two, make, read, display, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int other = Label();
            int resume = Label();
            EmitBranchFrame(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            var previous = EmitBranchCall(query, location);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            owner.EmitConstant(left.Value, 1);
            owner.EmitConstant(first.Value, 0);
            EmitBranchCall(one, previous);
            SaveOutgoingX(0, 1);
            JumpTo(resume);
            Mark(other);
            owner.EmitConstant(right.Value, 1);
            owner.EmitConstant(second.Value, 0);
            EmitBranchCall(two, previous);
            SaveOutgoingX(0, 1);
            Mark(resume);
            owner.EmitConstant(input.Value, 0);
            var at = EmitBranchCall(make, location);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(lookup.Value, 0);
            at = EmitBranchCall(read, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(format.Value, 0);
            at = EmitBranchCall(display, at);
            SaveOutgoingX(0, 0);
            EmitBranchCall(finish, at);
            EmitResultSpine(3, [(1, null), (2, null), (0, before.Value), (0, null), (0, after.Value)]);

            return true;
        }
    }
}
