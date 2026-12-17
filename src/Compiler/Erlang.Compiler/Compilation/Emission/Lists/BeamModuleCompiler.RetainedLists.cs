using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedConsPlan(
            (Term? Literal, int Tag, int Register)[] Heads,
            Term Tail,
            int LastRead
        );

        // Collapse a literal suffix. X0 may be live while the prefix is
        // built. Only use it as scratch after the last read in reverse order.
        private static RetainedConsPlan? ReadRetainedCons(
            Expr expression,
            params (Erlang.Pattern.Variable Variable, int Tag, int Register)[] bindings
        )
        {
            if (expression is not Expr.List { Tail: null } list || list.Items.Count == 0)
            {
                return null;
            }

            var heads = new List<(Term? Literal, int Tag, int Register)>();
            int length = 0;
            int lastRead = int.MaxValue;
            for (int i = 0; i < list.Items.Count; i++)
            {
                if (list.Items[i] is Expr.Variable field)
                {
                    int index = Array.FindIndex(bindings, entry => entry.Variable.Name == field.Name);
                    if (index < 0)
                    {
                        return null;
                    }

                    var binding = bindings[index];
                    if (binding.Tag == XRegisterTag)
                    {
                        if (binding.Register != 0)
                        {
                            return null;
                        }

                        lastRead = Math.Min(lastRead, i);
                    }

                    heads.Add((null, binding.Tag, binding.Register));
                    length = i + 1;
                }
                else if (AttributeLiteral.TryNormalizeConstant(list.Items[i], out Term literal))
                {
                    heads.Add((literal, 0, 0));
                }
                else
                {
                    return null;
                }
            }

            if (length == 0 || !AttributeLiteral.TryNormalizeConstant(
                list with { Items = list.Items.Skip(length).ToArray() }, out Term tail))
            {
                return null;
            }

            return new RetainedConsPlan(heads.Take(length).ToArray(), tail, lastRead);
        }

        private void EmitRetainedCons(RetainedConsPlan plan, int tag = XRegisterTag, int register = 0)
        {
            int tail = -1;
            for (int i = plan.Heads.Length - 1; i >= 0; i--)
            {
                var head = plan.Heads[i];
                owner.instructions.WriteByte(PutList);
                if (head.Literal is { } value)
                {
                    owner.LiteralOperand(value);
                }
                else
                {
                    owner.Operand(head.Tag, head.Register);
                }

                if (tail < 0)
                {
                    owner.LiteralOperand(plan.Tail);
                }
                else
                {
                    owner.Operand(XRegisterTag, tail);
                }

                tail = i == 0 ? register : i <= plan.LastRead && plan.LastRead != int.MaxValue ? 0 : 1;
                owner.Operand(i == 0 ? tag : XRegisterTag, tail);
            }
        }

        private bool TryEmitRetainedListPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable context, Erlang.Pattern.Variable label,
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Unzip, DynamicRemote: false,
                                Arguments: [Expr.Variable source]
                            } split
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable all,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Variable x, Right: Expr.Variable y
                            } append
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable keys, Value: var normalize },
                            Expr.Match { Pattern: Erlang.Pattern.Variable start, Value: var left },
                            Expr.Match { Pattern: Erlang.Pattern.Variable rows, Value: Expr.Call mapFirst },
                            Expr.Match { Pattern: Erlang.Pattern.Variable end, Value: var right },
                            Expr.Match { Pattern: Erlang.Pattern.Variable pairs, Value: Expr.Call mapSecond },
                            Expr.Match { Pattern: Erlang.Pattern.Variable assembled, Value: var output },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                            Value: Expr.Call { Arguments: [Expr.Variable arg, var encode] } finish
                        } match]
                    }
                }]
                || !DistinctBindings(
                    input,
                    context,
                    label,
                    first,
                    second,
                    a,
                    b,
                    all,
                    keys,
                    start,
                    rows,
                    end,
                    pairs,
                    assembled
                )
                || source.Name != input.Name || x.Name != a.Name || y.Name != b.Name || arg.Name != context.Name
                || ReadProjectionChain(normalize, all.Name) is not { } reorder
                || !MatchesVariables(
                    mapFirst.Arguments,
                    keys,
                    first,
                    second
                )
                || !MatchesVariables(
                    mapSecond.Arguments,
                    input,
                    first,
                    second
                )
                || !TryResolveOrdinaryCallTarget(mapFirst, out var firstModule)
                || !TryResolveOrdinaryCallTarget(mapSecond, out var secondModule)
                || !TryResolveOrdinaryCallTarget(finish, out var module)
                || ReadProjectionChain(encode, assembled.Name) is not { } pack
                || ReadRetainedCons(left, (label, YRegisterTag, 3)) is not { } prefix
                || ReadRetainedCons(right, (label, YRegisterTag, 3)) is not { } suffix
                || ReadRetainedCons(
                    output,
                    (start, YRegisterTag, 0),
                    (rows, YRegisterTag, 3),
                    (pairs, XRegisterTag, 0),
                    (end, YRegisterTag, 1)
                ) is not { } result)
            {
                return false;
            }

            int bad = Label();
            EmitBranchFrame(function.Arity, 1);
            var at = EmitBranchCall(split, location);
            // lists:unzip/1 always returns a pair on the success path.
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            at = EmitProjectionChain(reorder, at);
            EmitOwnedRecordHeap(ConsHeapWords * prefix.Heads.Length, 1);
            EmitRetainedCons(prefix, YRegisterTag, 0);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(mapFirst with { Module = firstModule }, at);
            EmitOwnedRecordHeap(ConsHeapWords * suffix.Heads.Length, 1);
            EmitRetainedCons(suffix, YRegisterTag, 3);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(5, 3);
            SaveOutgoingX(0, 5);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 4);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(mapSecond with { Module = secondModule }, at);
            EmitOwnedRecordHeap(ConsHeapWords * result.Heads.Length, 1);
            EmitRetainedCons(result);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            at = EmitProjectionChain(pack, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(finish with { Module = module }, at);
            owner.EmitAtomTest(0, expected.Name, bad);
            owner.EmitFrameReturn(0);
            Mark(bad);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
