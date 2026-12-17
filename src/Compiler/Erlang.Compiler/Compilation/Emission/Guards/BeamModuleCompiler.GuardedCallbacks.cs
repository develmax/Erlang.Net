using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedCallbackRows(FunctionDefinition function)
        {
            var tags = new List<Atom>();
            if (recursiveClosure is not { GuardFailure: not null, SelfName: null, CaptureCount: 2 }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable discriminator,
                            Erlang.Pattern.Variable rows, Erlang.Pattern.Variable ignored]
                        }]
                    },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Arguments: [Expr.Tuple
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [Expr.Literal label,
                            Expr.Variable keyInput]
                                }, Expr.Variable tagInput]
                            }]
                        } notify,
                        Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable same], Guard: { } guard, Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable context, Value: Expr.Call
                                        {
                                            Arguments: [Expr.Literal option, Expr.Variable from]
                                        } lookup
                                    },
                                Expr.Match { Pattern: Erlang.Pattern.Variable outer, Value: Expr.Call a },
                                Expr.Match { Pattern: Erlang.Pattern.Variable inner, Value: Expr.Call b },
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable name, Value: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Variable start,
                                            Right: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Append,
                                                Left: Expr.Literal { Value: Cons { Head: var separator, Tail: Nil } },
                                                Right: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Append, Left: Expr.Variable end,
                                                    Right: Expr.Literal extension
                                                } suffix
                                            }
                                        } full
                                    },
                                Expr.Match { Pattern: Erlang.Pattern.Variable extra, Value: Expr.Call merge },
                                Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.Call collect },
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable text, Value: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Literal header, Right: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Append, Left: Expr.Variable body, Right: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Append, Left: Expr.Literal separatorText,
                                                    Right: Expr.Call format
                                                } trailing
                                            } middle
                                        } leading
                                    },
                                Expr.Call { Arguments: [Expr.Variable rendered, var values, var options] } emit,
                                Expr.Tuple
                                    {
                                        Items: [Expr.Variable kept, Expr.Tuple
                                        {
                                            Items: [
                                    Expr.Variable returned, Expr.Variable output]
                                        }]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Tuple
                                {
                                    Items: [
                                Expr.Variable other, Expr.Tuple { Items: [Expr.Variable fallback, var defaultValue] }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    first,
                    second,
                    key,
                    discriminator,
                    rows,
                    context,
                    outer,
                    inner,
                    name,
                    extra,
                    list,
                    text
                )
                || !IndependentVariables(
                    [ignored],
                    first,
                    second,
                    key,
                    discriminator,
                    rows,
                    context,
                    outer,
                    inner,
                    name,
                    extra,
                    list,
                    text
                )
                || keyInput.Name != key.Name || tagInput.Name != discriminator.Name || selected.Name != discriminator.Name
                || same.Name != discriminator.Name || !ReadAtomGuardKeys(guard, same.Name, tags) || tags.Count < 2
                || tags.Distinct().Count() != tags.Count || !IsWildcard(any) || from.Name != second.Name
                || !MatchesVariables(a.Arguments, first) || !MatchesVariables(b.Arguments, key)
                || start.Name != outer.Name || end.Name != inner.Name || !MatchesVariables(merge.Arguments, context, name)
                || !MatchesVariables(
                    collect.Arguments,
                    rows,
                    inner,
                    extra,
                    context,
                    outer
                )
                || !MatchesVariables(format.Arguments, list) || body.Name != inner.Name || rendered.Name != text.Name
                || kept.Name != key.Name || other.Name != key.Name || returned.Name != discriminator.Name
                || output.Name != list.Name || fallback.Name != discriminator.Name
                || !AttributeLiteral.TryNormalizeConstant(values, out var argument)
                || !AttributeLiteral.TryNormalizeConstant(options, out var settings)
                || !AttributeLiteral.TryNormalizeConstant(defaultValue, out var initial)
                || new[] { notify, lookup, a, b, merge, collect, format, emit }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int act = Label();
            int bypass = Label();
            int failure = Label();
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTupleCheck(3, 3, failure);
            EmitFrameAllocation(4, 6, 6);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(1, 5);
            SaveRequestField(0, 0, 3);
            SaveRequestField(3, 0, 2);
            SaveRequestField(3, 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label.Value);
            owner.Operand(YRegisterTag, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            var at = EmitBranchCall(notify, location);
            owner.Op(SelectValue, YRegisterTag, 2);
            owner.EmitMembershipSelectTable(bypass, tags.OrderBy(tag => tag, Comparer<Atom>.Create(CompareAtoms))
                .Select(tag => ((Term)tag, act)).ToArray());
            Mark(act);
            ReloadOutgoingY(4, 1);
            owner.EmitSlotKills([4]);
            owner.EmitConstant(option.Value, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(Swap, YRegisterTag, 5);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(a, at);
            SaveOutgoingX(0, 4);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(b, at);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(extension.Value, 1);
            owner.EmitArithmeticLine(suffix.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(separator), 0, 1);
            ReloadOutgoingY(4, 0);
            owner.EmitArithmeticLine(full.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(merge, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(4, 4);
            ReloadOutgoingY(5, 3);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1, 4, 5]);
            at = EmitBranchCall(collect, at);
            SaveOutgoingX(0, 5);
            at = EmitBranchCall(format, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(separatorText.Value, 0);
            owner.EmitArithmeticLine(trailing.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 4);
            owner.EmitArithmeticLine(middle.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(header.Value, 0);
            owner.EmitArithmeticLine(leading.SourceLine, ref at);
            EmitAppend();
            owner.EmitConstant(settings, 2);
            owner.EmitConstant(argument, 1);
            EmitBranchCall(emit, at);
            Finish(4, 0, null);
            Mark(bypass);
            Finish(6, 2, initial);
            Mark(failure);
            EmitClosureFailureCall(1);

            return true;

            void Finish(int slots, int offset, Term? constant)
            {
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, offset);
                if (constant is null)
                {
                    owner.Operand(YRegisterTag, 3);
                }
                else
                {
                    owner.LiteralOperand(constant);
                }
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, offset + 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
