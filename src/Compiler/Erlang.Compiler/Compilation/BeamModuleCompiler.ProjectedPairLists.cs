using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OutputPairCell(
            Term? Literal,
            Term? Key,
            int Tag,
            int Register
        );

        // Build the list from the tail. A tuple or cons may reuse a register
        // exactly when that instruction is its last read, including duplicate
        // uses of a projected field in different list cells.
        private Action? PlanProjectedPairList(
            Expr expression,
            Erlang.Pattern.Variable tail,
            int tailTag,
            Dictionary<string, (int Tag, int Register)> fields,
            Action? project,
            int slots
        )
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom wrapper }, Expr.List
                    {
                        Items: { Count: > 0 } items, Tail: Expr.Variable rest
                    }]
                }
                || rest.Name != tail.Name)
            {
                return null;
            }

            var cells = new List<OutputPairCell>();
            int heap = 3 + 2 * items.Count;
            foreach (var item in items)
            {
                if (TryFoldSourceConstant(item, out var constant))
                {
                    cells.Add(new(
                        constant,
                        null,
                        0,
                        0
                    ));
                }
                else if (item is Expr.Tuple { Items: [var key, Expr.Variable source] }
                    && TryFoldSourceConstant(key, out var value) && fields.TryGetValue(source.Name, out var field))
                {
                    cells.Add(new(
                        null,
                        value,
                        field.Tag,
                        field.Register
                    ));
                    heap += 3;
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                EmitOwnedRecordHeap(heap, project is not null || tailTag == XRegisterTag ? 1 : 0);
                project?.Invoke();
                int listTag = tailTag;
                int listRegister = 0;
                var uses = cells.Where(cell => cell.Literal is null && cell.Tag == XRegisterTag)
                    .GroupBy(cell => cell.Register).ToDictionary(group => group.Key, group => group.Count());

                for (int index = cells.Count - 1; index >= 0; index--)
                {
                    var cell = cells[index];
                    if (cell.Literal is { } literal)
                    {
                        owner.instructions.WriteByte(PutList);
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        if (cell.Tag == XRegisterTag)
                        {
                            uses[cell.Register]--;
                        }

                        int head = FirstFree(true);
                        owner.EmitTupleHeader(XRegisterTag, 2, head);
                        owner.LiteralOperand(cell.Key!);
                        owner.Operand(cell.Tag, cell.Register);
                        owner.Op(PutList, XRegisterTag, head);
                    }

                    owner.Operand(listTag, listRegister);
                    listRegister = FirstFree(false);
                    listTag = XRegisterTag;
                    owner.Operand(listTag, listRegister);
                }
                EmitWrappingPair(wrapper, listRegister);
                owner.EmitFrameReturn(slots);

                int FirstFree(bool keepList)
                {
                    int register = 0;
                    while (uses.GetValueOrDefault(register) > 0
                        || keepList && listTag == XRegisterTag && listRegister == register)
                    {
                        register++;
                    }

                    return register;
                }
            };
        }

        private Action<int>? PlanCheckedListPrefix(Clause row, int width, Term selector)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Tuple pattern], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable name] },
                            Value: Expr.Call { Arguments: [] } probe
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable tail,
                            Value: Expr.Call { Arguments: [var tested, .., var option] } build
                        },
                        var result]
                    }
                }
                || !IndependentVariables(pattern.Items.Skip(2)) || pattern.Items.Skip(2).Any(IsWildcard)
                || !TryFoldSourceConstant(tested, out var testedValue) || !selector.Equals(testedValue)
                || !TryFoldSourceConstant(option, out var extra)
                || !TryResolveOrdinaryCallTarget(probe, out _) || !TryResolveOrdinaryCallTarget(build, out _))
            {
                return null;
            }

            var args = pattern.Items.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. args, name, tail]) || !MatchesVariables(build.Arguments.Skip(1).SkipLast(1).ToArray(), args))
            {
                return null;
            }

            var fields = new Dictionary<string, (int, int)>(StringComparer.Ordinal) { [name.Name] = (XRegisterTag, 1) };
            for (int i = 0; i < args.Length - 1; i++)
            {
                fields.Add(args[i].Name, (YRegisterTag, i));
            }
            if (PlanProjectedPairList(
                result,
                tail,
                XRegisterTag,
                fields,
                () => EmitSavedRecordField(width - 2, 1, 1),
                width - 1
            ) is not { } emit)
            {
                return null;
            }

            return invalid =>
            {
                EmitFrameAllocation(width, width);
                EmitFrameInitialization(0, 1);
                for (int i = 1; i < width; i++)
                {
                    SaveOutgoingX((i + 1) % width, i);
                }
                var at = EmitBranchCall(probe, location);
                SaveOutgoingX(0, 0);
                owner.EmitCatchTagTest(0, tag.Name, invalid);
                for (int i = 1; i < width; i++)
                {
                    Load(i, i);
                }
                owner.EmitConstant(extra, width);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    width - 1
                );
                EmitRangeTrim(1, width - 1);
                owner.EmitConstant(selector, 0);
                EmitBranchCall(build, at);
                emit();
            };
        }

        private Action? PlanOptionalListPrefix(Clause row, int width)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Tuple pattern], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable tail,
                            Value: Expr.Call { Arguments: [.., var option] } build
                        },
                        Expr.Case
                        {
                            Value: Expr.Call probe, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple nested]
                                }], Body: var selected
                            },
                            { Guard: null, Patterns: [var unused], Body: var fallback }]
                        }]
                    }
                }
                || !IsWildcard(unused) || !IndependentVariables(pattern.Items.Skip(1)) || pattern.Items.Skip(1).Any(IsWildcard)
                || !IndependentVariables(nested.Items) || !TryFoldSourceConstant(option, out var extra)
                || !TryResolveOrdinaryCallTarget(probe, out _) || !TryResolveOrdinaryCallTarget(build, out _))
            {
                return null;
            }

            var args = pattern.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var columns = nested.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            if (columns.Where(field => !IsWildcard(field)).ToArray() is not [var name]
                || !DistinctBindings([.. args, tail, name]) || !MatchesVariables(build.Arguments.SkipLast(1).ToArray(), args)
                || !MatchesVariables(probe.Arguments, args[0]))
            {
                return null;
            }

            int index = Array.IndexOf(columns, name);
            var fields = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length - 1; i++)
            {
                fields.Add(args[i].Name, (YRegisterTag, i + 1));
            }

            if (PlanProjectedPairList(
                fallback,
                tail,
                YRegisterTag,
                fields,
                null,
                width
            ) is not { } missing)
            {
                return null;
            }
            fields.Add(name.Name, (XRegisterTag, 0));
            if (PlanProjectedPairList(
                selected,
                tail,
                YRegisterTag,
                fields,
                () => owner.EmitTuplePart(0, index, 0),
                width
            ) is not { } present)
            {
                return null;
            }

            return () =>
            {
                int skip = Label();
                EmitFrameAllocation(width, width);
                EmitFrameInitialization(0, 1);
                for (int i = 1; i < width; i++)
                {
                    SaveOutgoingX(i, i);
                }
                owner.EmitConstant(extra, width);
                for (int i = 2; i < width; i++)
                {
                    owner.Op(Swap, XRegisterTag, i);
                    owner.Operand(XRegisterTag, i - 1);
                }
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, width - 1);
                var at = EmitBranchCall(build, location);
                SaveOutgoingX(0, 0);
                Load(1);
                EmitBranchCall(probe, at);
                owner.EmitCatchTagTest(0, tag.Name, skip);
                owner.EmitTuplePart(0, 1, 0);
                EmitTupleArityGuard(0, columns.Length, skip);
                present();
                Mark(skip);
                missing();
            };
        }

        private bool TryEmitProjectedPairLists(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: var absent },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal key, ..] fields
                    }],
                    Body: Expr.Sequence { Items: [Expr.Match match, ..] }
                } first,
                { Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal other, ..] rest }] } second]
                || fields.Count < 3 || fields.Count >= FirstReservedXRegister || fields.Count != rest.Count
                || !tag.Equals(other.Value) || !TryFoldSourceConstant(absent, out var value)
                || PlanCheckedListPrefix(first, fields.Count - 1, key.Value) is not { } emitFirst
                || PlanOptionalListPrefix(second, fields.Count - 1) is not { } emitSecond)
            {
                return false;
            }

            int width = fields.Count - 1;
            int nonTuple = Label();
            int invalid = Label();
            int ordinary = Label();
            EmitProjectionTest(IsTuple, 0, nonTuple);
            EmitDetailRecordTest(
                0,
                fields.Count,
                tag,
                failure,
                TupleTypeBits
            );
            for (int i = 1; i <= width; i++)
            {
                owner.EmitTuplePart(0, i, i % width);
            }
            EmitColumnComparison(1, key.Value, ordinary);
            emitFirst(invalid);
            Mark(ordinary);
            emitSecond();
            Mark(nonTuple);
            EmitColumnComparison(0, empty, failure);
            owner.EmitLiteralReturn(value);
            EmitColumnMatchFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
