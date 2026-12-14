using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BudgetStep(
            Expr.Call Read,
            Atom Key,
            string Target,
            Expr.Binary Add,
            Integer Credit,
            Expr.Binary Deduct,
            long Lower
        );

        private sealed record SharedDivision(
            Expr.Binary Compare,
            Integer Cutoff,
            Expr.Binary Subtract,
            Integer Shift,
            Expr.Binary Division,
            Expr.Binary Increase,
            Integer Base,
            string Left,
            string Right,
            Integer Default
        );

        private SharedDivision? ReadSharedDivision(Expr source, string input, HashSet<string> seen)
        {
            if (source is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Variable tested,
                            Right: Expr.Literal { Value: Integer cutoff }
                        } compare, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable width, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer basis },
                                    Right: Expr.Call
                                    {
                                        Function: AutoImportNames.Round, Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Divide, Left: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Minus,
                                                Left: Expr.Variable subject, Right: Expr.Literal { Value: Integer shift }
                                            } sub,
                                            Right: Expr.Literal { Value: Integer divisor }
                                        } division]
                                    } round
                                } add
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Variable one },
                            Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Variable two }]
                        }
                    },
                    {
                        Guard: var guard, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Literal { Value: Integer x } },
                        Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Literal { Value: Integer y } }]
                        }
                    }]
                }
                || input != tested.Name || subject.Name != input || !IsDefaultGuard(guard) || !owner.ResolvesErlangBif(round)
                || !DistinctBindings(width, first, second) || !seen.Add(width.Name) || !seen.Add(first.Name) || !seen.Add(second.Name)
                || a.Name != first.Name || b.Name != second.Name || one.Name != width.Name || two.Name != width.Name
                || !x.Equals(y) || !TryReadExactFloatDivisor(divisor, out _) || TermOrderLowerBound(cutoff) is null
                || cutoff.Value - shift.Value < long.MinValue || cutoff.Value - shift.Value > long.MaxValue)
            {
                return null;
            }

            return new(
                compare,
                cutoff,
                sub,
                shift,
                division,
                add,
                basis,
                first.Name,
                second.Name,
                x
            );
        }

        private static (Expr Start, Expr.Binary[] Terms) ReadLeftChain(Expr expression, string operation)
        {
            var terms = new List<Expr.Binary>();
            while (expression is Expr.Binary binary && binary.Operator == operation)
            {
                terms.Add(binary);
                expression = binary.Left;
            }
            terms.Reverse();

            return (expression, terms.ToArray());
        }

        private sealed record AllocationLedger(
            Expr.Case Choice,
            Expr.Call Query,
            Atom Good,
            Atom Other,
            Atom Cause,
            Integer Minimum,
            Expr.Binary[] Pending,
            BudgetStep[] Rows,
            SharedDivision Shared,
            Integer Basis,
            Expr.Binary[] Sum,
            Atom Tag
        );

        private AllocationLedger? ReadAllocationLedger(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable data], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable limit, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [] } query, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom good },
                                Erlang.Pattern.Variable result]
                                    }], Body: Expr.Call
                                    {
                                        Function: AutoImportNames.Max,
                                        Arguments: [Expr.Variable input, Expr.Literal { Value: Integer minimum }]
                                    } maximum
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom other },
                                Erlang.Pattern.Literal { Value: Atom cause }]
                                    }], Body: Expr.Literal fallback
                                }]
                            } choice
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: var calculation }, .., var partition,
                    Expr.Match { Pattern: Erlang.Pattern.Variable total, Value: var sum },
                    var constructed]
                    } series
                }]
                || !DistinctBindings(
                    data,
                    limit,
                    result,
                    initial,
                    total
                ) || !TryResolveOrdinaryCallTarget(query, out _)
                || !owner.ResolvesErlangBif(maximum) || input.Name != result.Name || !minimum.Equals(fallback.Value)
                || CompareAtoms(good, other) <= 0 || TermOrderLowerBound(minimum) is null || series.Items.Count < 9
                || series.Items.Count % 2 != 1 || owner.IsDeclaredNative((function.Name, function.Arity))
                || ReadProviderTuple(constructed) is not { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple)
            {
                return null;
            }
            var (start, pending) = ReadLeftChain(calculation, ErlangOperators.Minus);
            if (start is not Expr.Variable basis || basis.Name != limit.Name || pending.Length == 0)
            {
                return null;
            }
            var lower = minimum.Value;
            foreach (var item in pending)
            {
                if (item.Right is not Expr.Literal { Value: Integer decrement })
                {
                    return null;
                }
                lower -= decrement.Value;
                if (lower < long.MinValue || lower > long.MaxValue)
                {
                    return null;
                }
            }

            var steps = new List<BudgetStep>();
            var seen = new HashSet<string> { data.Name, limit.Name, result.Name, initial.Name, total.Name };
            string current = initial.Name;
            for (int i = 2; i < series.Items.Count - 3; i += 2)
            {
                if (series.Items[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable target,
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Literal { Value: Atom key }, Expr.Variable source, Expr.Variable value]
                        } invoke
                    }
                    || series.Items[i + 1] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable next, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable previous,
                                Right: Expr.Literal { Value: Integer credit }
                            } add, Right: Expr.Variable measured
                        } deduct
                    }
                    || !DistinctBindings(target, next) || !seen.Add(target.Name) || !seen.Add(next.Name)
                    || source.Name != data.Name || value.Name != current || previous.Name != current || measured.Name != target.Name
                    || !localFunctions.TryGetValue((invoke.Function, 3), out var callee)
                    || ReadBoundedProjection(callee) is not { } projection || TermOrderLowerBound(projection.Fallback) is not long fallbackBound
                    || !projection.Aliases.Any(alias => alias.Tag.Equals(key))
                    || i == 2 && (lower + credit.Value < long.MinValue || lower + credit.Value > long.MaxValue))
                {
                    return null;
                }
                long min = Math.Min(fallbackBound, (long)projection.Threshold.Value + 1);
                steps.Add(new(
                    invoke,
                    key,
                    target.Name,
                    add,
                    credit,
                    deduct,
                    min
                ));
                current = next.Name;
            }
            var (left, terms) = ReadLeftChain(sum, ErlangOperators.Plus);
            if (ReadSharedDivision(partition, current, seen) is not { } shared || steps.Count + 1 >= FirstReservedXRegister
                || left is not Expr.Literal { Value: Integer offset } || terms is not [{ Right: Expr.Variable first },
                { Right: Expr.Literal { Value: Integer more } }, ..]
                || first.Name != shared.Left || terms.Skip(2).Any(term => term.Right is not Expr.Literal { Value: Integer }
                    && (term.Right is not Expr.Variable v || v.Name != shared.Left && v.Name != shared.Right && !steps.Any(step => step.Target == v.Name))))
            {
                return null;
            }
            string[] names = [limit.Name, total.Name, shared.Left, .. steps.Select(step => step.Target), shared.Right];
            if (tuple.Items.Count != names.Length + 1 || !tuple.Items.Skip(1).Select((item, i) => item is Expr.Variable v && v.Name == names[i]).All(b => b))
            {
                return null;
            }

            return new(
                choice,
                query,
                good,
                other,
                cause,
                minimum,
                pending,
                steps.ToArray(),
                shared,
                offset,
                terms,
                tag
            );
        }

        private void EmitBudgetMaximum(
            int input,
            int destination,
            Integer floor,
            bool integer,
            long? lower = null
        )
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Max, 2));
            if (integer)
            {
                owner.EmitTypedRegister(input, IntegerTypeBits, lower: lower);
            }
            else
            {
                owner.Operand(XRegisterTag, input);
            }
            owner.LiteralOperand(floor);
            owner.Operand(XRegisterTag, destination);
        }

        private void EmitSharedDivision(
            SharedDivision plan,
            int otherwise,
            int join,
            BeamSourceLocation at
        )
        {
            owner.Op(IsLess, LabelTag, otherwise);
            owner.LiteralOperand(plan.Cutoff);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.EmitArithmeticLine(plan.Subtract.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Minus, 2);
            owner.EmitTypedRegister(1, NumberTypeBits, lower: (long)plan.Cutoff.Value);
            owner.LiteralOperand(plan.Shift);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(plan.Division.SourceLine, ref at);
            EmitDivisionInput(plan.Division.Left, 0,
                () => owner.EmitTypedRegister(1, NumberTypeBits, lower: (long)(plan.Cutoff.Value - plan.Shift.Value)));
            EmitDivisionInput(plan.Division.Right, 1, () => owner.LiteralOperand(((Expr.Literal)plan.Division.Right).Value));
            EmitFloatArithmeticResult(FloatDivide, 1, 1);
            EmitRoundInteger(2, 1);
            owner.EmitArithmeticLine(plan.Increase.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Plus, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(plan.Base);
            owner.Operand(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            JumpTo(join);
            Mark(otherwise);
            owner.EmitConstant(plan.Default, 2);
            owner.EmitConstant(plan.Default, 1);
            Mark(join);
        }

        private bool TryEmitAllocationLedger(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadAllocationLedger(function) is not { } plan)
            {
                return false;
            }
            int count = plan.Rows.Length;
            int budget = count - 2;
            int limit = count - 1;
            int good = Label();
            int alternate = Label();
            int start = Label();
            int otherwise = Label();
            int join = Label();
            int bad = Label();
            EmitBranchFrame(1, count);
            var at = EmitBranchCall(plan.Query, location);
            owner.EmitTupleCheck(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitMembershipSelect(1, bad, [((Term)plan.Other, alternate), ((Term)plan.Good, good)]);
            Mark(good);
            EmitBudgetMaximum(
                2,
                0,
                plan.Minimum,
                false
            );
            SaveOutgoingX(0, limit);
            JumpTo(start);
            Mark(alternate);
            owner.EmitAtomTest(2, plan.Cause.Name, bad);
            owner.EmitConstant(plan.Minimum, limit, YRegisterTag);
            Mark(start);
            var lower = plan.Minimum.Value;
            for (int i = 0; i < plan.Pending.Length; i++)
            {
                var operation = plan.Pending[i];
                var amount = (Integer)((Expr.Literal)operation.Right).Value;
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(ErlangOperators.Minus, i == 0 ? 0 : 1);
                owner.EmitTypedRegister(
                    i == 0 ? limit : 0,
                    i == 0 ? AnyTypeBits : NumberTypeBits,
                    lower: (long)lower,
                    registerTag: i == 0 ? YRegisterTag : XRegisterTag
                );
                owner.LiteralOperand(amount);
                owner.Operand(i == plan.Pending.Length - 1 ? YRegisterTag : XRegisterTag, i == plan.Pending.Length - 1 ? budget : 0);
                lower -= amount.Value;
            }
            var values = new Dictionary<string, (int Tag, int Register, long? Lower)>
            {
                [plan.Shared.Left] = (XRegisterTag, 2, null),
                [plan.Shared.Right] = (XRegisterTag, 1, null)
            };
            for (int i = 0; i < count; i++)
            {
                var row = plan.Rows[i];
                if (i == 0)
                {
                    ReloadOutgoingY(budget, 2);
                    ReloadOutgoingY(count, 1);
                }
                else
                {
                    int slot = i == count - 1 ? count : budget - i;
                    ReloadOutgoingY(count, 1);
                    SaveOutgoingX(0, slot);
                    values.Add(plan.Rows[i - 1].Target, (YRegisterTag, slot, plan.Rows[i - 1].Lower));
                    ReloadOutgoingY(budget, 2);
                }
                owner.EmitConstant(row.Key, 0);
                at = EmitBranchCall(row.Read, at);
                owner.EmitArithmeticLine(row.Add.SourceLine, ref at);
                EmitCheckedArithmetic(ErlangOperators.Plus, 1);
                owner.EmitTypedRegister(
                    budget,
                    NumberTypeBits,
                    lower: i == 0 ? (long)lower : null,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(row.Credit);
                owner.Operand(XRegisterTag, 1);
                owner.EmitArithmeticLine(row.Deduct.SourceLine, ref at);
                EmitCheckedArithmetic(ErlangOperators.Minus, 2);
                owner.EmitTypedRegister(1, NumberTypeBits, lower: i == 0 ? (long)(lower + row.Credit.Value) : null);
                owner.EmitTypedRegister(0, IntegerTypeBits, lower: row.Lower);
                owner.Operand(i == count - 1 ? XRegisterTag : YRegisterTag, i == count - 1 ? 1 : budget);
            }

            values.Add(plan.Rows[^1].Target, (XRegisterTag, 0, plan.Rows[^1].Lower));
            EmitSharedDivision(
                plan.Shared,
                otherwise,
                join,
                at
            );
            for (int i = 0; i < plan.Sum.Length; i++)
            {
                var term = plan.Sum[i];
                owner.EmitArithmeticLine(term.SourceLine, ref at);
                EmitCheckedArithmetic(ErlangOperators.Plus, i < 2 ? 3 : 4);
                owner.EmitTypedRegister(i < 2 ? 2 : 3, IntegerTypeBits);
                if (i == 0)
                {
                    owner.LiteralOperand(plan.Basis);
                }
                else if (i == 1)
                {
                    owner.LiteralOperand(new Integer(plan.Basis.Value + ((Integer)((Expr.Literal)term.Right).Value).Value));
                }
                else if (term.Right is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    var value = values[((Expr.Variable)term.Right).Name];
                    owner.EmitTypedRegister(
                        value.Register,
                        IntegerTypeBits,
                        lower: value.Lower,
                        registerTag: value.Tag
                    );
                }
                owner.Operand(XRegisterTag, 3);
            }

            EmitOwnedRecordHeap(count + 6, 4);
            owner.EmitTupleHeader(XRegisterTag, count + 5, 0);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(YRegisterTag, limit);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            foreach (var item in plan.Rows)
            {
                var value = values[item.Target];
                owner.Operand(value.Tag, value.Register);
            }
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(count + 1);
            Mark(bad);
            if (CaseSourceLocation(plan.Choice) is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
