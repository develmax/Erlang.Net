using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private enum DirectiveOperation
        {
            Direct,
            Forward,
            Dispatch,
            Raw,
            Pair,
            Transform,
            Inspect
        }

        private sealed record DirectiveInspection(
            Expr.Case Decision,
            Expr.Match Match,
            Expr.Call Parse,
            Expr.Call Single,
            Expr.Call Nested,
            Atom Wrapper,
            Atom Reason,
            Term Detail
        );

        private sealed record DirectiveArm(
            int Width,
            Atom Key,
            bool Single,
            bool Head,
            DirectiveOperation Operation,
            Expr.Call Read,
            Expr.Call? Result = null,
            Expr.Call? Retry = null,
            DirectiveInspection? Inspection = null
        )
        {
            internal int Frame => 1 + (Single ? 0 : 2) +
                (Width == 3 || Operation is DirectiveOperation.Transform || Single && Operation == DirectiveOperation.Raw ? 1 : 0);
        }

        private DirectiveArm? ReadDirectiveArm(Clause row, DirectiveFamily family)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var pattern] } input, Erlang.Pattern.Variable data]
                } || !DistinctBindings(data) || input.Tail is not (null or Erlang.Pattern.Variable))
            {
                return null;
            }

            bool single = input.Tail is null;
            var tail = input.Tail as Erlang.Pattern.Variable;
            Erlang.Pattern[] columns = pattern is Erlang.Pattern.Tuple tuple ? tuple.Items.ToArray() : [pattern];
            int width = columns.Length;
            if (width is < 1 or > 3 || width == 1 && pattern is Erlang.Pattern.Tuple
                || columns[0] is not Erlang.Pattern.Literal { Value: Atom key })
            {
                return null;
            }

            var bound = new List<Erlang.Pattern.Variable> { data };
            if (tail is not null)
            {
                bound.Add(tail);
            }
            bool nested = width >= 2 && columns[1] is Erlang.Pattern.List;
            Erlang.Pattern.Variable? child = null;
            Erlang.Pattern.Variable? tag = null;
            if (nested)
            {
                if (columns[1] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable id], Tail: Erlang.Pattern.Variable more })
                {
                    return null;
                }
                tag = id;
                child = more;
                bound.Add(id);
                bound.Add(more);
            }
            else if (width >= 2)
            {
                if (columns[1] is not Erlang.Pattern.Variable id)
                {
                    return null;
                }
                tag = id;
                bound.Add(id);
            }
            var option = width == 3 ? columns[2] as Erlang.Pattern.Variable : null;
            if (option is not null)
            {
                bound.Add(option);
            }
            if (width == 3 && option is null || !IndependentVariables(bound))
            {
                return null;
            }

            if (row.Body is Expr.Call direct && width == 2 && !nested && !single
                && HasOrdinaryClosedTryTarget(direct) && MatchesVariables(direct.Arguments, data))
            {
                return new(
                    width,
                    key,
                    single,
                    false,
                    DirectiveOperation.Direct,
                    direct
                );
            }

            if (row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable code, Erlang.Pattern.Variable name,
                                Erlang.Pattern.Variable raw, Erlang.Pattern.Variable after]
                        }, Value: Expr.Call parse
                    },
                    Expr.Call forward
                ]
                } && (width == 1 && !single || width == 2 && single && !nested)
                && (single ? tag : tail) is { } argument && !IsWildcard(argument)
                && DistinctBindings([.. bound, code, name, raw, after])
                && Header(parse) && Dispatch(forward)
                && MatchesVariables(
                    forward.Arguments,
                    code,
                    name,
                    raw,
                    argument,
                    after
                ))
            {
                return new(
                    width,
                    key,
                    single,
                    false,
                    DirectiveOperation.Forward,
                    parse,
                    forward
                );
            }

            if (tag is null || IsWildcard(tag) || row.Body is not Expr.Case
                {
                    Value: Expr.Call read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable form, Erlang.Pattern.Variable tested,
                                Erlang.Pattern.Variable value, Erlang.Pattern.Variable rest]
                        }], Body: var accepted
                    },
                    { Guard: null, Patterns: [var fallback], Body: var rejected }
                ]
                } || !Header(read) || tested.Name != tag.Name
                || !IndependentVariables([.. bound, form, value, rest]))
            {
                return null;
            }

            if (width == 2 && !single && child is not null && !IsWildcard(child)
                && fallback is Erlang.Pattern.Variable error && !IsWildcard(error)
                && IndependentVariables([.. bound, error])
                && rejected is Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom wrapper },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, var message, Expr.Variable expected, Expr.Variable actual] }]
                } && TryFoldSourceConstant(message, out var detail) && expected.Name == tag.Name && actual.Name == error.Name
                && !IsWildcard(value) && !IsWildcard(rest)
                && accepted is Expr.Case
                {
                    Value: Expr.Variable descendants,
                    Clauses: [
                    { Guard: null, Patterns: [var empty], Body: var shallow },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable inner], Tail: null }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [var ignored, Erlang.Pattern.Variable required, Erlang.Pattern.Variable payload,
                                                BitPattern { Segments.Count: 0 } or Erlang.Pattern.Literal { Value: BitString { BitLength: 0 } }]
                                }, Value: Expr.Call inside
                            } check,
                                    Expr.Tuple
                            {
                                Items: [Expr.Tuple { Items: [Expr.Variable outer, Expr.Tuple { Items: [Expr.Variable nestedId, Expr.Call map] }] },
                                            Expr.Variable end]
                            }
                                ]
                        }
                    }
                    ]
                } branch && descendants.Name == child.Name && IsEmptyListPattern(empty)
                && Result(shallow) is Expr.Call convert && MatchesVariables(convert.Arguments, value)
                && HasOrdinaryClosedTryTarget(convert) && IsWildcard(ignored)
                && !IsWildcard(inner) && !IsWildcard(payload) && IndependentVariables([.. bound, form, value, rest, inner, payload])
                && inner.Name == required.Name && HasOrdinaryClosedTryTarget(inside)
                && inside.Function == family.Header.Name && MatchesVariables(inside.Arguments, value)
                && outer.Name == tag.Name && nestedId.Name == inner.Name && end.Name == rest.Name
                && HasOrdinaryClosedTryTarget(map) && MatchesVariables(map.Arguments, payload))
            {
                return new(
                    width,
                    key,
                    false,
                    true,
                    DirectiveOperation.Inspect,
                    read,
                    Inspection: new(
                        branch,
                        check,
                        inside,
                        convert,
                        map,
                        wrapper,
                        reason,
                        detail
                    )
                );
            }

            if (!IsWildcard(fallback) || child is not null && !IsWildcard(child))
            {
                return null;
            }
            Expr.Call? retry = null;
            if (single)
            {
                if (rejected is not Expr.Literal { Value: Atom missing } || !missing.Equals(family.Missing))
                {
                    return null;
                }
            }
            else
            {
                if (tail is null || IsWildcard(tail) || rejected is not Expr.Call again || !HasOrdinaryClosedTryTarget(again)
                    || again.Function != family.Primitive.Name || !MatchesVariables(again.Arguments, tail, data))
                {
                    return null;
                }
                retry = again;
            }

            if (width == 2 && accepted is Expr.Call binary && HasOrdinaryClosedTryTarget(binary)
                && MatchesVariables(binary.Arguments, data))
            {
                return new(
                    width,
                    key,
                    single,
                    nested,
                    DirectiveOperation.Raw,
                    read,
                    binary,
                    retry
                );
            }
            if (nested || IsWildcard(value) || IsWildcard(rest))
            {
                return null;
            }
            if (accepted is Expr.Call
                {
                    Arguments: [Expr.Variable kind, Expr.Variable index, Expr.Variable bytes, var supplied, Expr.Variable suffix]
                } dispatch && Dispatch(dispatch) && !IsWildcard(form)
                && kind.Name == form.Name && index.Name == tag.Name && bytes.Name == value.Name && suffix.Name == rest.Name
                && (option is null ? IsNilExpression(supplied)
                    : !IsWildcard(option) && supplied is Expr.Variable extra && extra.Name == option.Name))
            {
                return new(
                    width,
                    key,
                    single,
                    false,
                    DirectiveOperation.Dispatch,
                    read,
                    dispatch,
                    retry
                );
            }
            if (width != 2)
            {
                return null;
            }

            return Result(accepted) switch
            {
                Expr.Variable x when x.Name == value.Name =>
                    new(
                        width,
                        key,
                        single,
                        false,
                        DirectiveOperation.Pair,
                        read,
                        Retry: retry
                    ),
                Expr.Call project when !single && HasOrdinaryClosedTryTarget(project) && MatchesVariables(project.Arguments, value) =>
                    new(
                        width,
                        key,
                        false,
                        false,
                        DirectiveOperation.Transform,
                        read,
                        project,
                        retry
                    ),
                _ => null
            };

            bool Header(Expr.Call call) => HasOrdinaryClosedTryTarget(call) && call.Function == family.Header.Name
                && MatchesVariables(call.Arguments, data);

            bool Dispatch(Expr.Call call) => HasOrdinaryClosedTryTarget(call) && call.Function == family.Dispatch.Name
                && call.Arguments.Count == family.Dispatch.Arity;

            Expr? Result(Expr expression) => expression is Expr.Tuple
            {
                Items: [Expr.Tuple { Items: [Expr.Variable matchedKey, var result] }, Expr.Variable returned]
            } && matchedKey.Name == tag.Name && returned.Name == rest.Name ? result : null;
        }

        private bool TryEmitOpenDirectiveRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[0].Patterns[0] is not Erlang.Pattern.List
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable buffer], Body: Expr.Call fallback
                }
                || !DistinctBindings(buffer) || !IsEmptyListPattern(empty)
                || !HasOrdinaryClosedTryTarget(fallback) || !MatchesVariables(fallback.Arguments, buffer))
            {
                return false;
            }

            _ = ReadFiniteFamily(function);
            if (finiteDirectiveFamily is not { Open: true } family || family.Primitive.Name != function.Name
                || !function.Clauses.SequenceEqual(family.Primitive.Clauses)
                || family.Plain.Name != fallback.Function)
            {
                return false;
            }

            var plans = new List<DirectiveArm>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadDirectiveArm(row, family) is not { } arm)
                {
                    return false;
                }
                plans.Add(arm);
            }
            var matrices = plans.Where(p => p.Width > 1).GroupBy(p => p.Width)
                .OrderByDescending(group => group.Key)
                .Select(group => (Width: group.Key, Columns: group.GroupBy(p => p.Key)
                    .OrderByDescending(column => column.Key, MapKeyOrder).ToArray())).ToArray();
            if (plans.Where(p => p.Width == 1).ToArray() is not [var scalar] || matrices.Length < 2
                || matrices.Any(matrix => matrix.Columns.Length < 2 || matrix.Columns.Any(column =>
                    column.Count() > 1 && column.ToArray() is not [{ Single: true, Head: false }, { Single: false, Head: false }])))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int atom = Label();
            int nil = Label();
            var badMatches = new List<(int Target, Expr.Match Check)>();
            var badChoices = new List<(int Target, Expr.Case Decision)>();
            var failureTails = new Dictionary<(int Size, bool Retry), int>();
            var resultTails = new Dictionary<(int Size, DirectiveOperation Operation, int Width, string? Target), int>();
            var order = matrices.SelectMany(m => m.Columns).SelectMany(c => c).ToArray();
            var checkedArms = order.Where(p => p.Retry is not null || p.Single && p.Operation != DirectiveOperation.Forward).ToArray();
            foreach (var arm in checkedArms)
            {
                var fail = (arm.Frame, arm.Retry is not null);
                if (!failureTails.ContainsKey(fail))
                {
                    failureTails.Add(fail, Label());
                }
                var join = JoinKey(arm);
                if (arm.Operation != DirectiveOperation.Transform && checkedArms.Count(other => JoinKey(other) == join) > 1 && !resultTails.ContainsKey(join))
                {
                    resultTails.Add(join, Label());
                }
            }

            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            var arities = matrices.Select(m => (m.Width, Target: Label())).ToArray();
            owner.EmitTupleArityDispatch(
                failure,
                arities.Reverse().ToArray(),
                register: 2,
                typeFailure: atom
            );
            foreach (var matrix in matrices)
            {
                Mark(arities.Single(p => p.Width == matrix.Width).Target);
                for (int i = 0; i < matrix.Width; i++)
                {
                    owner.EmitTuplePart(2, i, i == matrix.Width - 1 ? 2 : 4 + i);
                }
                var columns = matrix.Columns.Select(c => (Group: c, Target: Label())).ToArray();
                owner.EmitMembershipSelect(4, failure, columns.Reverse().Select(c => ((Term)c.Group.Key, c.Target)));
                foreach (var (column, target) in columns)
                {
                    Mark(target);
                    var rows = column.ToArray();
                    for (int i = 0; i < rows.Length; i++)
                    {
                        int other = i == rows.Length - 1 ? failure : Label();
                        EmitArm(rows[i], other);
                        if (other != failure)
                        {
                            Mark(other);
                        }
                    }
                }
            }

            Mark(atom);
            owner.EmitAtomTest(2, scalar.Key.Name, failure);
            EmitArm(scalar, failure);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(fallback, location);
            foreach (var (target, check) in badMatches)
            {
                EmitColumnMatchFailure(
                    target,
                    check,
                    XRegisterTag,
                    0
                );
            }
            foreach (var (target, decision) in badChoices)
            {
                Mark(target);
                if (CaseSourceLocation(decision) is { } at)
                {
                    owner.EmitLine(at);
                }
                owner.Op(CaseEnd, YRegisterTag, 2);
            }

            return true;

            static (int, DirectiveOperation, int, string?) JoinKey(DirectiveArm arm) =>
                (arm.Frame, arm.Operation, arm.Width, arm.Result?.Function);

            void EmitArm(DirectiveArm arm, int other)
            {
                if (arm.Operation == DirectiveOperation.Direct)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitPreparedTail(arm.Read, location);

                    return;
                }
                if (arm.Head)
                {
                    owner.EmitNonemptyList(2, other);
                    if (arm.Inspection is { } inspection)
                    {
                        EmitDirectiveInspection(
                            arm.Read,
                            inspection,
                            badMatches,
                            badChoices
                        );

                        return;
                    }
                    owner.Op(GetHead, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 2);
                }
                if (arm.Single)
                {
                    owner.EmitNilTest(XRegisterTag, 3, other);
                }
                if (arm.Operation == DirectiveOperation.Forward)
                {
                    int argument = arm.Width == 1 ? 3 : 2;
                    EmitFrameAllocation(argument + 1, 1);
                    SaveOutgoingX(argument, 0);
                    owner.MoveToX0(XRegisterTag, 1);
                    var afterRead = EmitBranchCall(arm.Read, location);
                    for (int i = 0; i < 4; i++)
                    {
                        owner.EmitTuplePart(0, i, i + 1);
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            i + 1,
                            XRegisterTag,
                            i
                        );
                    }
                    ReloadOutgoingY(0, 3);
                    EmitProtectedProjectionTail(arm.Result!, 1, afterRead);

                    return;
                }

                int key = arm.Width == 3 ? 5 : 2;
                int slot = arm.Operation == DirectiveOperation.Transform ? 1 : 0;
                int compared = arm.Operation == DirectiveOperation.Raw ? 0 : 1;
                int frame = arm.Frame;
                EmitFrameAllocation(Math.Max(key + 1, arm.Single ? 0 : 4), frame);
                EmitFrameInitialization(0, slot);
                SaveOutgoingX(key, slot);
                if (arm.Width == 3)
                {
                    SaveOutgoingX(2, 1);
                }
                if (!arm.Single)
                {
                    SaveOutgoingX(3, frame - 2);
                }
                if (!arm.Single || arm.Operation == DirectiveOperation.Raw)
                {
                    SaveOutgoingX(1, frame - 1);
                }

                owner.MoveToX0(XRegisterTag, 1);
                var previous = EmitBranchCall(arm.Read, location);
                owner.EmitTuplePart(0, 1, compared);
                if (slot != 0)
                {
                    EmitRangeProjection(0, 3, 0);
                }
                var miss = (frame, arm.Retry is not null);
                owner.Op(ExactEqualTest, LabelTag, failureTails[miss]);
                owner.EmitTypedRegister(compared, IntegerTypeBits);
                owner.Operand(YRegisterTag, slot);

                var join = JoinKey(arm);
                if (resultTails.TryGetValue(join, out int shared))
                {
                    if (ReferenceEquals(arm, checkedArms.Last(otherArm => JoinKey(otherArm) == join)))
                    {
                        Mark(shared);
                        EmitAccepted(arm, previous);
                    }
                    else
                    {
                        JumpTo(shared);
                    }
                }
                else
                {
                    EmitAccepted(arm, previous);
                }
                if (ReferenceEquals(arm, checkedArms.Last(candidate =>
                    candidate.Frame == frame && (candidate.Retry is not null) == miss.Item2)))
                {
                    Mark(failureTails[miss]);
                    if (arm.Retry is { } retry)
                    {
                        ReloadOutgoingY(frame - 1, 1);
                        ReloadOutgoingY(frame - 2, 0);
                        EmitProtectedProjectionTail(retry, frame, previous);
                    }
                    else
                    {
                        owner.EmitConstant(family.Missing, 0);
                        owner.EmitFrameReturn(frame);
                    }
                }
            }

            void EmitAccepted(DirectiveArm arm, BeamSourceLocation previous)
            {
                switch (arm.Operation)
                {
                    case DirectiveOperation.Raw:
                        ReloadOutgoingY(arm.Frame - 1, 0);
                        EmitProtectedProjectionTail(arm.Result!, arm.Frame, previous);
                        break;
                    case DirectiveOperation.Dispatch:
                        owner.EmitTuplePart(0, 0, 1);
                        owner.EmitTuplePart(0, 2, 2);
                        owner.EmitTuplePart(0, 3, 4);
                        if (arm.Width == 3)
                        {
                            ReloadOutgoingY(1, 3);
                        }
                        else
                        {
                            owner.EmitConstant(Nil.Value, 3);
                        }
                        owner.MoveToX0(XRegisterTag, 1);
                        ReloadOutgoingY(0, 1);
                        EmitProtectedProjectionTail(arm.Result!, arm.Frame, previous);
                        break;
                    case DirectiveOperation.Pair:
                        EmitOwnedRecordHeap(6, 1);
                        owner.EmitTuplePart(0, 2, 1);
                        owner.EmitTuplePart(0, 3, 0);
                        owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (XRegisterTag, 1));
                        owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
                        owner.EmitFrameReturn(arm.Frame);
                        break;
                    case DirectiveOperation.Transform:
                        owner.EmitTuplePart(0, 2, 0);
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            3
                        );
                        owner.MoveRegister(
                            YRegisterTag,
                            1,
                            YRegisterTag,
                            2
                        );
                        EmitRangeTrim(2, 2);
                        EmitBranchCall(arm.Result!, previous);
                        EmitOwnedRecordHeap(6, 1);
                        owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                        owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 1));
                        owner.EmitFrameReturn(2);
                        break;
                }
            }
        }

        private void EmitDirectiveInspection(
            Expr.Call read,
            DirectiveInspection inspection,
            List<(int Target, Expr.Match Check)> matches,
            List<(int Target, Expr.Case Decision)> choices
        )
        {
            int shallow = Label();
            int error = Label();
            int mismatch = Label();
            int invalid = Label();
            matches.Add((mismatch, inspection.Match));
            choices.Add((invalid, inspection.Decision));

            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 2);
            owner.Op(GetList, XRegisterTag, 2);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(YRegisterTag, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var previous = EmitBranchCall(read, location);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, error);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.Operand(YRegisterTag, 3);
            owner.EmitTuplePart(0, 2, 1);
            EmitRangeProjection(0, 3, 1);
            owner.Op(IsNonemptyList, LabelTag, shallow);
            owner.Operand(YRegisterTag, 2);
            owner.Op(GetList, YRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            owner.MoveToX0(XRegisterTag, 1);
            var parsed = EmitBranchCall(inspection.Parse, previous);
            owner.EmitTuplePart(0, 3, 1);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            // The fourth projection comes from the verified header parser, not a live match context.
            owner.EmitTypedRegister(1, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            owner.LiteralOperand(new BitString([]));
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTuplePart(0, 2, 0);
            EmitBranchCall(inspection.Nested, parsed);
            EmitOwnedRecordHeap(9, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitTagMatchTuple(0, (YRegisterTag, 2), (XRegisterTag, 0));
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(3);
            Mark(shallow);
            owner.EmitNilTest(YRegisterTag, 2, invalid);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(inspection.Single, previous);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(2);
            Mark(error);
            EmitOwnedRecordHeap(8, 1);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(inspection.Reason);
            owner.LiteralOperand(inspection.Detail);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(inspection.Wrapper);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(4);
        }
    }
}
