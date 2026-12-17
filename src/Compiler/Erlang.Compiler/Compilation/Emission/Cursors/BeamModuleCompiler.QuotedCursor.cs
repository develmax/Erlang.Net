using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A stack argument may be forwarded, extended with tuples or advanced
        // by a list pattern. Close all incoming call edges, rejecting exported
        // entry points, closures, unknown tails, native functions and fun refs.
        private bool HasTupleStackSeeds(FunctionDefinition function, int parameter)
        {
            var visited = new HashSet<(string, int, int)>();
            bool seeded = false;

            return Visit(function, parameter) && seeded;

            bool Visit(FunctionDefinition target, int index)
            {
                if (!CanEmitClosedTryTuple(target))
                {
                    return false;
                }
                if (!visited.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    var row = caller.Clauses.FirstOrDefault(c => HasUnshadowedInvocation(c, call));
                    if (row is null)
                    {
                        return false;
                    }

                    var current = call.Arguments[index];
                    while (current is Expr.List cells)
                    {
                        if (cells.Items.Any(element => element is not (Expr.Tuple or Expr.Literal { Value: TupleTerm })))
                        {
                            return false;
                        }
                        if (cells.Tail is not { } tail)
                        {
                            seeded = true;

                            return true;
                        }
                        current = tail;
                    }
                    if (IsNilExpression(current))
                    {
                        seeded = true;

                        return true;
                    }
                    if (current is not Expr.Variable variable)
                    {
                        return false;
                    }

                    int saved = Argument(variable.Name);
                    if (saved >= 0)
                    {
                        return Visit(caller, saved);
                    }
                    foreach (var choice in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Case>())
                    {
                        int input = choice.Value is Expr.Variable list ? Argument(list.Name) : -1;
                        if (input < 0)
                        {
                            continue;
                        }
                        if (choice.Clauses.Any(arm => arm.Patterns is [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable remainder }]
                            && remainder.Name == variable.Name && HasUnshadowedInvocation(arm, call)))
                        {
                            return Visit(caller, input);
                        }
                    }

                    return false;

                    int Argument(string name) => Array.FindIndex(row.Patterns.ToArray(), p =>
                        p is Erlang.Pattern.Variable value && !IsWildcard(value) && value.Name == name);
                }
                );
            }
        }

        private sealed record CursorMerge(Expr.Binary Append, Expr.Call Next, CursorToken Plain);

        private CursorMerge? ReadCursorMerge(
            Expr expression,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable suffix,
            Erlang.Pattern.Variable stack,
            Erlang.Pattern.Variable start,
            Erlang.Pattern.Variable next,
            HashSet<string> bound
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Variable input,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable old, Erlang.Pattern.Variable previous
                                ]
                            }],
                            Tail: Erlang.Pattern.Variable rest
                        }],
                        Body: Expr.Call
                        {
                            Arguments: [
                                Expr.Variable remaining,
                                Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [
                                        Expr.Literal { Value: Atom tag }, Expr.Variable initial,
                                        Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable a, Right: Expr.Variable b } append
                                    ]
                                }],
                                Tail: Expr.Variable tail
                            },
                                Expr.Variable index
                            ]
                        } combine
                    },
                    { Guard: null, Patterns: [var ignore], Body: var plain }
                    ]
                }
                || input.Name != stack.Name || !AcceptsFreshDiscards(bound, ignore) || !BindOnce(
                    bound,
                    old,
                    previous,
                    rest
                )
                || !HasOrdinaryClosedTryTarget(combine) || remaining.Name != suffix.Name || initial.Name != old.Name
                || a.Name != previous.Name || b.Name != item.Name || tail.Name != rest.Name || index.Name != next.Name
                || !tag.Equals(marker) || ReadCursorToken(
                    plain,
                    suffix,
                    stack,
                    start,
                    next,
                    item
                ) is not { } add || !add.Tag.Equals(tag))
            {
                return null;
            }

            return new(append, combine, add);
        }

        private sealed record CursorAlternative(
            Atom Key,
            CursorFault? Static,
            Atom? Construct,
            Term? Parameter,
            Expr.Call Call
        );
        private sealed record CursorChoice(
            Expr.Case Choice,
            Expr.Call Read,
            Term? Marker,
            Atom? Pass,
            Atom Failure,
            CursorAlternative[] Alternatives,
            CaughtCursor? Caught,
            CursorToken? Token,
            CursorMerge? Merge
        );

        private CursorChoice? ReadCursorChoice(
            Expr.Case choice,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable stack,
            Erlang.Pattern.Variable start
        )
        {
            if (choice.Value is not Expr.Call read || !HasOrdinaryClosedTryTarget(read) || !HasTupleResult([read], null)
                || choice.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Tuple shape], Body: var result }, _, _, ..]
                || !DistinctBindings(rest, stack, start))
            {
                return null;
            }

            var bound = new HashSet<string>([rest.Name, stack.Name, start.Name], StringComparer.Ordinal);
            Atom? pass = null;
            Term? marker = null;
            CaughtCursor? convert = null;
            CursorToken? token = null;
            CursorMerge? merge = null;
            if (shape.Items is [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable passed])
            {
                if (!MatchesVariables(
                    read.Arguments,
                    rest,
                    stack,
                    start
                ) || !BindOnce(bound, passed)
                    || result is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Variable same] }
                    || !key.Equals(tag) || same.Name != passed.Name)
                {
                    return null;
                }
                pass = tag;
            }
            else if (shape.Items is [Erlang.Pattern.Variable item, Erlang.Pattern.Variable suffix, Erlang.Pattern.Variable end])
            {
                if (!BindOnce(
                    bound,
                    item,
                    suffix,
                    end
                )
                    || read.Arguments is not [Expr.Variable input, var parameter, Expr.Variable position]
                    || input.Name != rest.Name || position.Name != start.Name || !TryFoldSourceConstant(parameter, out var literal))
                {
                    return null;
                }
                marker = literal;
                if (ReadCaughtCursor(
                    result,
                    item,
                    start,
                    new HashSet<string>(bound, StringComparer.Ordinal)
                ) is { } caught
                    && ReadCursorToken(
                        caught.Body,
                        suffix,
                        stack,
                        start,
                        end,
                        caught.Result
                    ) is { } typed)
                {
                    convert = caught;
                    token = typed;
                }
                else if (ReadCursorMerge(
                    result,
                    item,
                    suffix,
                    stack,
                    start,
                    end,
                    bound
                ) is { } append)
                {
                    merge = append;
                }
                else
                {
                    return null;
                }
            }
            else
            {
                return null;
            }

            Atom? failure = null;
            var arms = new SortedDictionary<Atom, CursorAlternative>(AtomDispatchOrder);
            foreach (var row in choice.Clauses.Skip(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Literal { Value: Atom reason }
                        ]
                        }], Body: Expr.Call call
                    }
                    || !HasOrdinaryClosedTryTarget(call) || error.Equals(pass) || failure is not null && !error.Equals(failure)
                    || arms.ContainsKey(reason))
                {
                    return null;
                }
                failure = error;
                if (ReadCursorFault(call, start) is { } fault)
                {
                    arms.Add(reason, new(
                        reason,
                        fault,
                        null,
                        null,
                        call
                    ));
                }
                else if (pass is null && call.Arguments is [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, var middle, Expr.Variable original] }, Expr.Variable from
                ] && original.Name == rest.Name && from.Name == start.Name && TryFoldSourceConstant(middle, out var field))
                {
                    arms.Add(reason, new(
                        reason,
                        null,
                        name,
                        field,
                        call
                    ));
                }
                else
                {
                    return null;
                }
            }

            return new(
                choice,
                read,
                marker,
                pass,
                failure!,
                arms.Values.Reverse().ToArray(),
                convert,
                token,
                merge
            );
        }

        private void EmitCursorMerge(CursorMerge merge, BeamSourceLocation at)
        {
            int fresh = Label();
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 3);
            EmitRangeProjection(0, 2, 2);
            owner.Op(IsNonemptyList, LabelTag, fresh);
            owner.Operand(YRegisterTag, 5);
            owner.Op(GetList, YRegisterTag, 5);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, fresh);
            owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.LiteralOperand(merge.Plain.Tag);
            EmitSavedRecordField(1, 2, 0);
            EmitFrameInitialization(4, 6);
            owner.EmitArithmeticLine(merge.Append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            EmitSavedRecordField(1, 1, 1);
            Build(
                merge.Next,
                0,
                XRegisterTag,
                1,
                0
            );
            Mark(fresh);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 2);
            Build(
                merge.Plain.Next,
                5,
                YRegisterTag,
                4,
                1
            );

            void Build(
                Expr.Call next,
                int previous,
                int indexTag,
                int index,
                int value
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(merge.Plain.Tag);
                owner.Operand(indexTag, index);
                owner.Operand(XRegisterTag, value);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    previous,
                    1
                );
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(3, 0);
                EmitPreparedFrameTail(new EntryCall(
                    next,
                    null,
                    [],
                    []
                ), at, 6);
            }
        }

        private void EmitCursorChoice(CursorChoice choice, List<Action> failures)
        {
            int invalid = Label();
            int bad = Label();
            int success = Label();
            int handler = Label();
            bool saved = choice.Caught is not null;
            int slots = choice.Pass is not null ? 1 : saved ? 4 : 6;
            int start = slots == 1 ? 0 : saved ? 1 : 4;
            if (slots == 1)
            {
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
            }
            else
            {
                if (saved)
                {
                    EmitBranchFrame(3, 1);
                }
                else
                {
                    EmitGeneralFrame(3, 3, 6);
                    SaveOutgoingX(0, 3);
                    SaveOutgoingX(2, 4);
                    SaveOutgoingX(1, 5);
                }
                owner.EmitConstant(choice.Marker!, 1);
            }

            var at = EmitBranchCall(choice.Read, location);
            if (choice.Pass is { } pass)
            {
                owner.Op(TestArity, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 0, 1);
                EmitAtomMatrixSelection(1, invalid, new[] { (pass, success), (choice.Failure, bad) }.OrderBy(p => p.Item1, AtomDispatchOrder));
                Mark(success);
                owner.EmitFrameReturn(slots);
            }
            else
            {
                if (saved)
                {
                    SaveOutgoingX(0, 0);
                }
                owner.instructions.WriteByte(SelectTupleArity);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(LabelTag, invalid);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(LabelTag, bad);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.Operand(LabelTag, success);
                Mark(success);
                if (choice.Caught is { } conversion)
                {
                    owner.EmitTuplePart(0, 0, 0);
                    EmitCaughtCursor(
                        conversion,
                        3,
                        handler,
                        at
                    );
                    EmitCursorToken(choice.Token!, slots, true);
                }
                else
                {
                    EmitCursorMerge(choice.Merge!, at);
                }
            }

            Mark(bad);
            int field = saved ? 0 : 1;
            if (choice.Pass is null)
            {
                owner.EmitTuplePart(0, 0, field);
                owner.EmitAtomTest(field, choice.Failure.Name, invalid);
            }
            if (saved)
            {
                EmitSavedRecordField(0, 1, field);
            }
            else
            {
                owner.EmitTuplePart(0, 1, field);
            }

            var common = choice.Caught is not { } conversionPlan ? null : choice.Alternatives.FirstOrDefault(arm =>
                arm.Static is { } fault && conversionPlan.Failure.Call.Function == fault.Call.Function
                    && conversionPlan.Failure.Reason.Equals(fault.Reason));
            var arms = choice.Alternatives.Select(arm => (arm, Target: ReferenceEquals(common, arm) ? handler : Label())).ToArray();
            EmitAtomMatrixSelection(field, invalid, arms.Reverse().Select(p => (p.arm.Key, p.Target)));
            bool pending = saved;
            foreach (var (arm, target) in arms)
            {
                Mark(target);
                if (arm.Static is { } fault)
                {
                    if (target == handler)
                    {
                        pending = false;
                    }
                    EmitCursorFault(fault, start, slots);
                }
                else
                {
                    EmitOwnedRecordHeap(4, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(arm.Construct!);
                    owner.LiteralOperand(arm.Parameter!);
                    owner.Operand(YRegisterTag, 3);
                    ReloadOutgoingY(start, 1);
                    EmitPreparedFrameTail(new EntryCall(
                        arm.Call,
                        null,
                        [],
                        []
                    ), at, slots);
                }
            }
            if (pending)
            {
                Mark(handler);
                EmitCursorFault(choice.Caught!.Failure, start, slots);
            }
            failures.Add(() =>
            {
                Mark(invalid);
                if (CaseSourceLocation(choice.Choice) is { } source)
                {
                    owner.EmitLine(source);
                }
                owner.Op(CaseEnd, saved ? YRegisterTag : XRegisterTag, 0);
            });
        }
    }
}
