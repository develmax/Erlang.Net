using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedStatus(
            Atom Success,
            Expr.RecordAccess First,
            Expr.RecordAccess Second,
            Erlang.Pattern.Variable Field,
            Expr Continuation
        );

        private static ProjectedStatus? ReadProjectedStatus(Clause branch, params Erlang.Pattern.Variable[] parameters)
        {
            if (branch is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable field,
                            Value: Expr.RecordAccess { Value: Expr.RecordAccess { Value: Expr.Variable input } first } second
                        },
                            var continuation]
                    }
                }
                || !DistinctBindings([.. parameters, payload, field]) || payload.Name != input.Name
                || first.SourceLine != second.SourceLine || first.PreprocessorFile != second.PreprocessorFile)
            {
                return null;
            }

            return new(
                tag,
                first,
                second,
                field,
                continuation
            );
        }

        private static bool ReturnsProjectedStatus(ProjectedStatus projection) =>
            projection.Continuation is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable projected] }
            && tag.Value.Equals(projection.Success) && projected.Name == projection.Field.Name;

        private void EmitProjectedValue(
            ProjectedStatus plan,
            int bad,
            bool returned,
            bool proven = false
        )
        {
            owner.EmitTuplePart(0, 1, 0);
            if (!proven)
            {
                EmitDetailRecordTest(
                    0,
                    plan.First.Arity,
                    Term.A(plan.First.Name),
                    bad
                );
            }

            owner.EmitTuplePart(0, plan.First.Index, 0);
            EmitDetailRecordTest(
                0,
                plan.Second.Arity,
                Term.A(plan.Second.Name),
                bad
            );
            if (returned)
            {
                EmitOwnedRecordHeap(3, 1);
            }

            owner.EmitTuplePart(0, plan.Second.Index, 0);
            if (returned)
            {
                EmitWrappingPair(plan.Success, 0);
            }
        }

        private void EmitProjectionFailure(ProjectedStatus plan, int bad)
        {
            Mark(bad);
            owner.EmitLine(new(plan.Second.PreprocessorFile ?? location.File, plan.Second.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);
        }

        private bool TryEmitProjectedCallbacks(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity == 4 && (TryEmitProjectedListChoice(function, failure)
                || TryEmitProjectedListPermutation(function, failure))
                || function.Arity == 3 && TryEmitProjectedSearch(function, failure);
        }

        private void EmitProjectionTest(byte opcode, int register, int failure)
        {
            owner.Op(opcode, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
        }

        private void EmitProjectList(
            int source,
            int head,
            int tail,
            int failure
        )
        {
            EmitProjectionTest(IsNonemptyList, source, failure);
            owner.Op(GetList, XRegisterTag, source);
            owner.Operand(XRegisterTag, head);
            owner.Operand(XRegisterTag, tail);
        }

        private bool TryEmitProjectedSearch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable errors],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom errorTag }, Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom detail }, Expr.Call reverse]
                        }]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable module], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable acc],
                    Guard: var guard,
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method }, Expr.List
                                {
                                    Tail: null, Items: [Expr.Literal prefix, Expr.Variable argument]
                                }]
                            } invoke
                        },
                        Clauses: [var found,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable rejected],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Variable saved,
                                        Expr.List { Items: [Expr.Variable next], Tail: Expr.Variable suffix }]
                            } recur
                        }]
                    }
                }]
                || ReadClosedListPattern(nil) is not Nil || !DistinctBindings(unused, errors)
                || !MatchesVariables(reverse.Arguments, errors) || !TryResolveOrdinaryCallTarget(reverse, out _)
                || !DistinctBindings(
                    module,
                    tail,
                    input,
                    acc,
                    rejected
                ) || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, module)
                || !IsExpandedApply(invoke) || target.Name != module.Name || argument.Name != input.Name
                || ReadProjectedStatus(
                    found,
                    module,
                    tail,
                    input,
                    acc
                ) is not { } plan || !ReturnsProjectedStatus(plan)
                || recur.Function != function.Name || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || rest.Name != tail.Name || saved.Name != input.Name || next.Name != rejected.Name || suffix.Name != acc.Name)
            {
                return false;
            }

            int end = Label();
            int bad = Label();
            int again = Label();
            int empty = Label();
            EmitProjectList(
                0,
                3,
                4,
                empty
            );
            EmitProjectionTest(IsAtom, 3, failure);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.Op(CatchEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, end);
            owner.EmitOrderedTailMoves([(2, 3)], [(3, method), (0, prefix.Value)]);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            Mark(end);
            owner.Op(CatchEnd, YRegisterTag, 3);
            EmitDetailRecordTest(
                0,
                2,
                plan.Success,
                again
            );
            EmitProjectedValue(plan, bad, true);
            owner.EmitFrameReturn(4);
            EmitProjectionFailure(plan, bad);

            Mark(again);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.instructions.WriteByte(PutList);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), function.Arity, 4);

            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(reverse, location);
            EmitNestedTagResult((errorTag, detail), 0, 0);

            return true;
        }

        private bool TryEmitProjectedListPermutation(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom mode },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable module], Tail: Erlang.Pattern.Variable remaining }],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var binary, Right: var atom },
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom method },
                                    Expr.List { Tail: null, Items: [Expr.Variable argument] }]
                            } invoke
                        },
                        Clauses: [var good, { Guard: null, Patterns: [Erlang.Pattern.Variable rejected], Body: Expr.Variable returned }]
                    }
                },
                ..]
                || function.Clauses.Count < 3 || !DistinctBindings(
                    ignored,
                    input,
                    module,
                    remaining,
                    rejected
                )
                || !IsUnaryEntryTest(binary, AutoImportNames.IsBinary, input) || !IsUnaryEntryTest(atom, AutoImportNames.IsAtom, module)
                || !IsExpandedApply(invoke) || receiver.Name != module.Name || input.Name != argument.Name
                || ReadProjectedStatus(
                    good,
                    ignored,
                    input,
                    module,
                    remaining
                ) is not { } plan
                || !ReturnsProjectedStatus(plan) || rejected.Name != returned.Name)
            {
                return false;
            }

            var cases = new List<(Integer Key, Expr.Call Call, int[] Order)>();
            foreach (var row in function.Clauses.Skip(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable source, Erlang.Pattern.Literal { Value: Integer key }, var pattern],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [var value, Expr.Variable data, var nil]
                        } target
                    } || !IsNilExpression(nil) || data.Name != source.Name || !entries.ContainsKey((target.Function, 3))
                    || cases.Any(item => item.Key.Equals(key)))
                {
                    return false;
                }

                if (pattern is Erlang.Pattern.Variable original && value is Expr.Variable passed && passed.Name == original.Name
                    && DistinctBindings(unused, source, original)
                    && row.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var check, Right: var list }
                    && IsUnaryEntryTest(check, AutoImportNames.IsBinary, source)
                    && IsUnaryEntryTest(list, AutoImportNames.IsList, original))
                {
                    cases.Add((key, target, []));
                }
                else if (pattern is Erlang.Pattern.List { Tail: null, Items.Count: >= 2 } fixedList
                    && value is Expr.List { Tail: null } ordered && ordered.Items.Count == fixedList.Items.Count
                    && fixedList.Items.Count + 5 < FirstReservedXRegister
                    && IsUnaryEntryTest(row.Guard, AutoImportNames.IsBinary, source))
                {
                    var members = fixedList.Items.OfType<Erlang.Pattern.Variable>().ToArray();
                    var order = ordered.Items.OfType<Expr.Variable>().Select(v => Array.FindIndex(members, m => m.Name == v.Name)).ToArray();
                    if (members.Length != fixedList.Items.Count || !DistinctBindings([unused, source, .. members])
                        || order.Distinct().Count() != members.Length || order.Any(index => index < 0))
                    {
                        return false;
                    }

                    cases.Add((key, target, order));
                }
                else
                {
                    return false;
                }
            }

            int end = Label();
            int bad = Label();
            int other = Label();
            int numeric = Label();
            EmitProjectionTest(IsAtom, 2, numeric);
            owner.EmitAtomTest(
                2,
                mode.Name,
                failure,
                AtomTypeBits
            );
            EmitProjectionTest(IsNonemptyList, 3, failure);
            owner.Op(GetHead, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            EmitProjectionTest(IsBinary, 1, failure);
            EmitProjectionTest(IsAtom, 4, failure);
            EmitFrameAllocation(5, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, end);
            owner.EmitConstant(method, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            Mark(end);
            owner.Op(CatchEnd, YRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                plan.Success,
                other
            );
            EmitProjectedValue(plan, bad, true);
            owner.EmitFrameReturn(1);
            EmitProjectionFailure(plan, bad);
            Mark(other);
            owner.EmitFrameReturn(1);

            Mark(numeric);
            var schedule = cases.OrderByDescending(item => item.Key.Value).Select(item => (item.Key, item.Call, item.Order, Label: Label())).ToArray();
            EmitLiteralBranches(2, failure, schedule.Select(item => ((Term)item.Key, item.Label)).ToArray());
            foreach (var item in schedule)
            {
                Mark(item.Label);
                int[] order = item.Order;
                if (order.Length == 0)
                {
                    EmitProjectionTest(IsBinary, 1, failure);
                    EmitProjectionTest(IsList, 3, failure);
                    owner.EmitConstant(Nil.Value, 2);
                    owner.MoveToX0(XRegisterTag, 3);
                }
                else
                {
                    // A final unmodified cons is still required to be a singleton.
                    bool retain = order[^1] == order.Length - 1;
                    int count = order.Length - (retain ? 1 : 0);
                    for (int index = 0; index < count; index++)
                    {
                        EmitProjectList(
                            index == 0 ? 3 : 5,
                            index == 0 ? 4 : 5 + index,
                            5,
                            failure
                        );
                    }

                    int endRegister = 5;
                    if (retain)
                    {
                        EmitProjectionTest(IsNonemptyList, 5, failure);
                        owner.Op(GetTail, XRegisterTag, 5);
                        endRegister = order.Length + 4;
                        owner.Operand(XRegisterTag, endRegister);
                    }

                    EmitProjectionTest(IsNil, endRegister, failure);
                    EmitProjectionTest(IsBinary, 1, failure);
                    EmitOwnedRecordHeap(ConsHeapWords * count, count + 5);
                    int? suffix = retain ? 5 : null;
                    for (int index = count - 1; index >= 0; index--)
                    {
                        int register = order[index] == 0 ? 4 : order[index] + 5;
                        EmitBranchCons(() => owner.Operand(XRegisterTag, register), suffix, 0);
                        suffix = 0;
                    }

                    owner.EmitConstant(Nil.Value, 2);
                }

                EmitPreparedTail(item.Call, location);
            }

            return true;
        }

        private bool TryEmitProjectedListChoice(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable data,
                        Erlang.Pattern.List { Tail: null, Items.Count: >= 2 } modules, Erlang.Pattern.Variable options],
                    Guard: var condition,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method },
                                Expr.List { Tail: null, Items: [Expr.Variable source] }]
                        } invoke,
                        Clauses: [var found, { Guard: null } missed]
                    } decision
                }, ..]
                || !IsExpandedApply(invoke) || source.Name != data.Name || modules.Items.Count + 5 >= FirstReservedXRegister)
            {
                return false;
            }

            int count = modules.Items.Count;
            bool paired = modules.Items[0] is Erlang.Pattern.Tuple;
            (Atom Outer, Atom Inner)? invalid = null;
            Term? fallback = null;
            Atom? rejected = null;
            var inputs = new List<Erlang.Pattern.Variable> { context, data, options };
            var members = new List<Erlang.Pattern.Variable[]>();
            foreach (var pattern in modules.Items)
            {
                if (paired && pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] })
                {
                    members.Add([first, second]);
                }
                else if (!paired && pattern is Erlang.Pattern.Variable item)
                {
                    members.Add([item]);
                }
                else
                {
                    return false;
                }

                inputs.AddRange(members[^1]);
            }

            if (members[0][0].Name != target.Name || ReadProjectedStatus(found, inputs.ToArray()) is not { } plan
                || plan.Continuation is not Expr.Case { Value: Expr.Variable projected } choice
                || projected.Name != plan.Field.Name || choice.Clauses.Count != count)
            {
                return false;
            }

            if (paired)
            {
                if (function.Clauses is not [_, { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable binary, ..] } bad,
                    { Guard: null } last]
                    || condition is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var listGuard, Right: var binaryGuard }
                    || !IsUnaryEntryTest(listGuard, AutoImportNames.IsList, context)
                    || !IsUnaryEntryTest(binaryGuard, AutoImportNames.IsBinary, data)
                    || !ReadRebuiltPair(missed, out var tag, out var reason) || tag.Equals(plan.Success)
                    || !DistinctBindings([.. inputs, reason])
                    || !HasUnconditionalParameters(bad) || !IsUnaryEntryTest(bad.Guard, AutoImportNames.IsBinary, binary)
                    || ReadNestedTagResult(bad.Body, input) is not { } error || !HasUnconditionalParameters(last)
                    || !TryFoldSourceConstant(last.Body, out fallback))
                {
                    return false;
                }

                rejected = tag;
                invalid = error;
            }
            else if (function.Clauses.Count != 1 || condition is not null
                || missed is not { Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable returned }
                || error.Name != returned.Name || !DistinctBindings([.. inputs, error]))
            {
                return false;
            }

            var choices = new List<(Integer Key, int Index, Expr.Call Call)>();
            foreach (var branch in choice.Clauses)
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }],
                        Body: Expr.Call { Module: null, DynamicRemote: false } call
                    }
                    || choices.Any(item => item.Key.Equals(key)) || !entries.ContainsKey((call.Function, call.Arguments.Count)))
                {
                    return false;
                }

                int index = members.FindIndex(pair => MatchesVariables(call.Arguments, [context, data, .. pair, options]));
                if (index < 0 || choices.Any(item => item.Index == index))
                {
                    return false;
                }

                choices.Add((key, index, call));
            }

            int success = paired ? Label() : 0;
            var schedule = choices.OrderByDescending(entry => entry.Key.Value)
                .Select(entry => (entry.Key, entry.Index, entry.Call, Label: Label())).ToArray();
            int badRecord = Label();
            int other = Label();
            int badList = paired ? Label() : failure;
            int badData = paired ? Label() : failure;
            int badChoice = Label();
            int badStatus = paired ? Label() : 0;
            int tail = paired ? 2 : 5;
            for (int index = 0; index < count; index++)
            {
                int member = index == 0 ? 4 : index + 5;
                EmitProjectList(
                    index == 0 ? 2 : tail,
                    member,
                    tail,
                    badList
                );
                if (paired)
                {
                    owner.EmitTupleCheck(member, 2, badList);
                    if (index == 0)
                    {
                        // The projected value is live on entry to the success frame.
                        owner.frameEntryTupleReads.Add((failure + 1, member, 1, 5));
                        owner.EmitTuplePart(member, 1, 5);
                    }
                }
            }

            EmitProjectionTest(IsNil, tail, badList);
            if (paired)
            {
                EmitProjectionTest(IsList, 0, badList);
                EmitProjectionTest(IsBinary, 1, badData);
            }

            int firstSlot = count + (paired ? 1 : 0);
            int slots = firstSlot + 3;
            EmitFrameAllocation(count + 5, slots);
            for (int index = count - 1; index >= 0; index--)
            {
                int member = index == 0 ? (paired ? 5 : 4) : index + 5;
                SaveOutgoingX(member, firstSlot - 1 - index);
            }

            SaveOutgoingX(3, firstSlot);
            SaveOutgoingX(1, firstSlot + 1);
            SaveOutgoingX(0, firstSlot + 2);
            if (paired)
            {
                SaveRequestField(4, 0, 0);
            }

            owner.EmitConstant(method, 2);
            owner.MoveToX0(XRegisterTag, 1);
            if (paired)
            {
                ReloadOutgoingY(0, 1);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
            }

            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            if (paired)
            {
                owner.EmitTupleCheck(0, 2, badStatus);
                owner.EmitTuplePart(0, 0, 1);
                EmitLiteralBranches(
                    1,
                    badStatus,
                    (plan.Success, success),
                    (rejected!, other)
                );
                Mark(success);
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    2,
                    plan.Success,
                    other
                );
            }

            EmitProjectedValue(plan, badRecord, false);
            EmitLiteralBranches(0, badChoice, schedule.Select(item => ((Term)item.Key, item.Label)).ToArray());
            foreach (var item in schedule)
            {
                Mark(item.Label);
                int position = firstSlot - 1 - item.Index;
                if (paired && item.Index > 0)
                {
                    owner.EmitTuplePart(
                        position,
                        0,
                        2,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        position,
                        1,
                        3,
                        YRegisterTag
                    );
                }
                else if (paired)
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(position, 3);
                }
                else
                {
                    ReloadOutgoingY(position, 2);
                }

                ReloadOutgoingY(firstSlot, item.Call.Arguments.Count - 1);
                ReloadOutgoingY(firstSlot + 1, 1);
                ReloadOutgoingY(firstSlot + 2, 0);
                int arity = item.Call.Arguments.Count;
                EmitTailLocal(owner.LocalCallTarget(item.Call.Function, arity, entries[(item.Call.Function, arity)]), arity, slots);
            }

            EmitProjectionFailure(plan, badRecord);
            Mark(other);
            owner.EmitFrameReturn(slots);
            if (paired)
            {
                Mark(badList);
                EmitProjectionTest(IsBinary, 1, badData);
                EmitNestedTagResult(invalid!.Value, 0);
                Mark(badData);
                owner.EmitLiteralReturn(fallback!);
            }

            EmitBooleanCaseFailure(badChoice, CaseSourceLocation(choice));
            if (paired)
            {
                EmitBooleanCaseFailure(badStatus, CaseSourceLocation(decision));
            }

            return true;
        }
    }
}
