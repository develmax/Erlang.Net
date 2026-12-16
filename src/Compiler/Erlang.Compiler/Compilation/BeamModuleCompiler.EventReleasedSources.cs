using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FixedValueStep(Expr.Call Call, List<(int, Term)> Constants);

        // A tree with a single call-valued first argument needs no
        // intermediate spill. The child is evaluated before its parent.
        private List<FixedValueStep>? ReadFixedValueSteps(Expr value)
        {
            var stages = new List<FixedValueStep>();
            if (value is not Expr.Call || !Append(value))
            {
                return null;
            }

            return stages;

            bool Append(Expr expression)
            {
                if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                var constants = new List<(int, Term)>();
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (i == 0 && call.Arguments[i] is Expr.Call child && Append(child))
                    {
                        continue;
                    }

                    if (!TryFoldSourceConstant(call.Arguments[i], out var literal))
                    {
                        return false;
                    }

                    constants.Add((i, literal));
                }

                stages.Add(new(call, constants));

                return true;
            }
        }

        private BeamSourceLocation EmitFixedValueSteps(List<FixedValueStep> stages, BeamSourceLocation at)
        {
            foreach (var stage in stages)
            {
                owner.EmitOrderedTailMoves([], stage.Constants);
                at = EmitBranchCall(stage.Call, at);
            }

            return at;
        }

        private sealed record ProjectedAcquisition(
            int First,
            int Second,
            Expr.Call Open,
            Expr.Call Attach,
            Expr.Call Visit,
            Expr.Call Release,
            Expr.Call Close,
            Erlang.Pattern.Variable Parent
        );

        private ProjectedAcquisition? ReadProjectedAcquisition(EventRecord state, HashSet<string> bound, Expr[] body)
        {
            if (body is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call { Arguments: [var first] } open },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable child, Value: Expr.Call
                    {
                        Arguments: [
                        var second, Expr.Variable supplied]
                    } attach
                },
                    Expr.Call visit, .., Expr.Call release, Expr.Call close]
                || !BindOnce(bound, parent, child) || supplied.Name != parent.Name
                || ProjectedEventInput(first, state) is not int a || ProjectedEventInput(second, state) is not int b
                || !MatchesVariables(visit.Arguments, child) || !MatchesVariables(release.Arguments, child)
                || !MatchesVariables(close.Arguments, parent)
                || new[] { open, attach, visit, release, close }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return new(
                a,
                b,
                open,
                attach,
                visit,
                release,
                close,
                parent
            );
        }

        private Action? ReadReleasedProjectionEvent(ProjectedEventVariant row, DelayedEventFailures cold)
        {
            if (row.Record is not { } state)
            {
                if (row.Fields is not [var left, var right] || row.Row.Body is not Expr.Tuple
                    {
                        Items: [
                    Expr.Literal marker, Expr.RecordUpdate
                        {
                            Value: Expr.Variable alias, Fields: [
                            { Index: var changed, Value: Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] } }]
                        } direct]
                    }
                    || alias.Name != row.State.Name || x.Name != left || y.Name != right)
                {
                    return null;
                }

                return () =>
                {
                    EmitOwnedRecordHeap(3, 5);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 4);
                    owner.Operand(XRegisterTag, 2);
                    int bad = cold.Add(() =>
                    {
                        owner.EmitLine(new(direct.FailureSourceFile ?? location.File, direct.FailureSourceLine));
                        owner.Op(BadRecord, XRegisterTag, 1);
                    });
                    EmitDetailRecordTest(
                        1,
                        direct.Arity,
                        Term.A(direct.Name),
                        bad
                    );
                    EmitOwnedRecordHeap(direct.Arity + 4, 2);
                    EmitOwnedRecordUpdate(
                        direct.Arity,
                        XRegisterTag,
                        1,
                        0,
                        [(changed, XRegisterTag, 0, null)],
                        operandType: TupleTypeBits,
                        forceCopy: true
                    );
                    EmitMatchPair(marker.Value);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                };
            }

            var bound = row.Row.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            if (row.Row.Body is Expr.Sequence
                {
                    Items: [_, _, _, _, _, Expr.Call { Arguments: [var ownerValue] } final,
                    Expr.Tuple
                    {
                        Items: [Expr.Literal response, Expr.RecordUpdate
                        {
                            Fields: [
                            { Index: var field, Value: Expr.Literal value }]
                        } reset]
                    }]
                } simple
                && IsProjectedUpdate(reset, state) && ProjectedEventInput(ownerValue, state) is int last
                && TryResolveOrdinaryCallTarget(final, out _)
                && ReadProjectedAcquisition(state, bound, simple.Items.Take(5).ToArray()) is { } scoped
                && scoped.Second == last)
            {
                return () =>
                {
                    EmitFrameAllocation(2, 4);
                    EmitFrameInitialization(0, 3);
                    SaveOutgoingX(1, 3);
                    owner.EmitTuplePart(1, scoped.First, 0);
                    var at = EmitBranchCall(scoped.Open, location);
                    owner.Op(GetTupleElement, YRegisterTag, 3);
                    owner.Operand(BeamWire.UnsignedTag, last);
                    owner.Operand(YRegisterTag, 2);
                    SaveOutgoingX(0, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(2, 0);
                    at = EmitBranchCall(scoped.Attach, at);
                    SaveOutgoingX(0, 0);
                    at = EmitBranchCall(scoped.Visit, at);
                    int size = 4;
                    foreach (var call in new[] { scoped.Release, scoped.Close, final })
                    {
                        ReloadOutgoingY(0, 0);
                        EmitRangeTrim(1, --size);
                        at = EmitBranchCall(call, at);
                    }

                    EmitOwnedRecordHeap(state.Count + 4, 0);
                    EmitOwnedRecordUpdate(
                        state.Count,
                        YRegisterTag,
                        0,
                        0,
                        [(field, 0, 0, value.Value)]
                    );
                    EmitMatchPair(response.Value);
                    owner.EmitFrameReturn(1);
                };
            }

            if (row.Fields is not [var first, var second] || row.Row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Case
                    {
                        Value: var selected, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ignored }], Body: Expr.Literal },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable a,
                            Erlang.Pattern.Variable b]
                            }], Body: Expr.Sequence steps
                        }]
                    } choice,
                    Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable returned] }]
                }
                || returned.Name != row.State.Name || ProjectedEventInput(selected, state) is not int source
                || !BindOnce(bound, a, b) || steps.Items.Count < 6
                || ReadProjectedAcquisition(state, bound, steps.Items.ToArray()) is not { } plan
                || steps.Items[^3] is not Expr.Call
                {
                    Arguments: [Expr.Variable receiver, Expr.Tuple
                    {
                        Items: [Expr.Variable x0, Expr.Variable y0, Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                            Left: Expr.Variable x1, Right: Expr.Variable oldX
                        } dx,
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                            Left: Expr.Variable y1, Right: Expr.Variable oldY
                        } dy]
                    }]
                } apply
                || receiver.Name != plan.Parent.Name || !TryResolveOrdinaryCallTarget(apply, out _)
                || x0.Name != a.Name || oldX.Name != a.Name || y0.Name != b.Name || oldY.Name != b.Name
                || x1.Name != first || y1.Name != second)
            {
                return null;
            }

            var effects = new List<(Expr.Call Call, List<FixedValueStep> Build)>();
            foreach (var expression in steps.Items.Skip(3).SkipLast(3))
            {
                if (expression is not Expr.Call { Arguments: [Expr.Variable current, var arg] } call
                    || current.Name != plan.Parent.Name || !TryResolveOrdinaryCallTarget(call, out _)
                    || ReadFixedValueSteps(arg) is not { } build)
                {
                    return null;
                }

                effects.Add((call, build));
            }

            return () =>
            {
                int other = Label();
                int join = Label();
                int bad = cold.Add(() =>
                {
                    if (CaseSourceLocation(choice) is { } sourceLine)
                    {
                        owner.EmitLine(sourceLine);
                    }

                    owner.Op(CaseEnd, YRegisterTag, 2);
                });
                EmitFrameAllocation(5, 6);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(4, 3);
                SaveOutgoingX(2, 4);
                SaveOutgoingX(1, 5);
                SaveRequestField(1, source, 2);
                owner.Op(IsTuple, LabelTag, other);
                owner.Operand(YRegisterTag, 2);
                owner.Op(TestArity, LabelTag, bad);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(1, plan.First, 0);
                var at = EmitBranchCall(plan.Open, location);
                EmitSavedRecordField(5, plan.Second, 1);
                SaveOutgoingX(0, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                at = EmitBranchCall(plan.Attach, at);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(plan.Visit, at);
                foreach (var stage in effects)
                {
                    at = EmitFixedValueSteps(stage.Build, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(1, 0);
                    at = EmitBranchCall(stage.Call, at);
                }

                // Keep both base values until the result tuple is built.
                Adjust(
                    dx,
                    0,
                    3,
                    0
                );
                Adjust(
                    dy,
                    1,
                    4,
                    2
                );
                EmitOwnedRecordHeap(5, 4);
                owner.EmitTupleHeader(XRegisterTag, 4, 1);
                foreach (int register in new[] { 0, 2, 1, 3 })
                {
                    owner.Operand(XRegisterTag, register);
                }

                ClearDetailSlots(2, 3, 4);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(apply, at);
                ReloadOutgoingY(0, 0);
                ClearDetailSlots(0);
                at = EmitBranchCall(plan.Release, at);
                ReloadOutgoingY(1, 0);
                ClearDetailSlots(1);
                EmitBranchCall(plan.Close, at);
                JumpTo(join);
                Mark(other);
                owner.Op(ExactEqualTest, LabelTag, bad);
                owner.Operand(YRegisterTag, 2);
                owner.LiteralOperand(ignored);
                Mark(join);
                EmitProjectedEventReply(reply.Value, 6);

                void Adjust(
                    Expr.Binary operation,
                    int index,
                    int slot,
                    int register
                )
                {
                    EmitSavedRecordField(2, index, register);
                    owner.EmitArithmeticLine(operation.SourceLine, ref at);
                    EmitChainArithmetic(operation.Operator, register + 1);
                    owner.Operand(YRegisterTag, slot);
                    owner.Operand(XRegisterTag, register);
                    owner.Operand(XRegisterTag, register + 1);
                }
            };
        }

        private Action? ReadComputedCallbackEvent(ProjectedEventVariant row, DelayedEventFailures cold)
        {
            if (row.Record is not { } state || row.Row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable input, Value: Expr.Call create },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable middle, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Variable original,
                        Expr.Binary
                            {
                                Operator: ErlangOperators.IntegerDivide, Left: Expr.Call width,
                                Right: Expr.Literal { Value: Integer a }
                            } left,
                        Expr.Binary
                            {
                                Operator: ErlangOperators.IntegerDivide, Left: Expr.Call height,
                                Right: Expr.Literal { Value: Integer b }
                            } right]
                        } transform
                    },
                    Expr.Match { Pattern: Erlang.Pattern.Variable resource, Value: Expr.Call wrap },
                    Expr.Call closeFirst, Expr.Call closeSecond,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable x,
                        Erlang.Pattern.Variable y]
                        }, Value: Expr.Call { Arguments: [var source] } query
                    } pair,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable collection, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Fun project, Expr.Call
                            {
                                Arguments: [Expr.Literal start,
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.IntegerDivide, Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable first,
                                        Right: Expr.Variable second
                                    } sum, Right: Expr.Literal { Value: Integer divisor }
                                } count]
                            } range]
                        } map
                    },
                    Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Fun visit },
                    Expr.Call { Arguments: [var receiver, var auxiliary, Expr.Variable callback] } use,
                    Expr.Call release, Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable returned] }]
                }
                || !BindOnce(
                    row.Row.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal),
                    input,
                    middle,
                    resource,
                    x,
                    y,
                    collection,
                    bound
                )
                || original.Name != input.Name || !MatchesVariables(width.Arguments, input)
                || !MatchesVariables(height.Arguments, input) || !MatchesVariables(wrap.Arguments, middle)
                || !MatchesVariables(closeFirst.Arguments, input) || !MatchesVariables(closeSecond.Arguments, middle)
                || ProjectedEventInput(source, state) is not int field || first.Name != x.Name || second.Name != y.Name
                || ProjectedEventInput(receiver, state) is not int dest || ProjectedEventInput(auxiliary, state) is not int extra
                || callback.Name != bound.Name || !MatchesVariables(release.Arguments, resource) || returned.Name != row.State.Name
                || !HasOrderedEventCaptures(
                    row,
                    project,
                    [input.Name, middle.Name, resource.Name, x.Name, y.Name],
                    [x.Name, y.Name]
                )
                || !HasOrderedEventCaptures(
                    row,
                    visit,
                    [input.Name, middle.Name, resource.Name, x.Name, y.Name, collection.Name],
                    [x.Name, y.Name, resource.Name, collection.Name]
                )
                || ReadFixedValueSteps(create) is not { } initialize
                || new[] { width, height, transform, wrap, closeFirst, closeSecond, query, range, map, use, release }
                    .Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(2, 5);
                EmitFrameInitialization(0, 4);
                SaveOutgoingX(1, 4);
                var at = EmitFixedValueSteps(initialize, location);
                SaveOutgoingX(0, 3);
                at = EmitBranchCall(width, at);
                ApplyDivisor(left, a, YRegisterTag);
                ReloadOutgoingY(3, 0);
                at = EmitBranchCall(height, at);
                ApplyDivisor(right, b, XRegisterTag);
                ReloadOutgoingY(2, 1);
                ClearDetailSlots(2);
                ReloadOutgoingY(3, 0);
                at = EmitBranchCall(transform, at);
                SaveOutgoingX(0, 2);
                at = EmitBranchCall(wrap, at);
                owner.Op(Swap, YRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(closeFirst, at);
                ReloadOutgoingY(2, 0);
                ClearDetailSlots(2);
                at = EmitBranchCall(closeSecond, at);
                EmitSavedRecordField(4, field, 0);
                at = EmitBranchCall(query, at);
                int bad = cold.Add(() =>
                {
                    owner.EmitLine(pair.SourceLine == 0 ? CallLocation(query, location) : new(pair.PreprocessorFile, pair.SourceLine));
                    owner.Op(BadMatch, XRegisterTag, 0);
                });
                EmitTupleArityGuard(0, 2, bad);
                owner.EmitClosureAllocation(2, 1, 1);
                SaveRequestField(0, 0, 2);
                SaveRequestField(0, 1, 1);
                EmitEventCapture(
                    project,
                    0,
                    YRegisterTag,
                    (y.Name, YRegisterTag, 1),
                    (x.Name, YRegisterTag, 2)
                );
                owner.EmitArithmeticLine(sum.SourceLine, ref at);
                EmitChainArithmetic(sum.Operator, 0);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitArithmeticLine(count.SourceLine, ref at);
                EmitChainArithmetic(count.Operator, 1);
                owner.EmitTypedRegister(0, NumberTypeBits);
                owner.LiteralOperand(divisor);
                owner.Operand(XRegisterTag, 1);
                owner.EmitConstant(start.Value, 0);
                at = EmitBranchCall(range, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 4);
                at = EmitBranchCall(map, at);
                owner.EmitClosureAllocation(4, 1, 1);
                EmitEventCapture(
                    visit,
                    2,
                    XRegisterTag,
                    (y.Name, YRegisterTag, 0),
                    (x.Name, YRegisterTag, 1),
                    (resource.Name, YRegisterTag, 2),
                    (collection.Name, XRegisterTag, 0)
                );
                EmitSavedRecordField(3, dest, 0);
                EmitSavedRecordField(3, extra, 1);
                EmitRangeTrim(2, 2);
                at = EmitBranchCall(use, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(release, at);
                EmitProjectedEventReply(reply.Value, 1);

                void ApplyDivisor(Expr.Binary operation, Integer constant, int target)
                {
                    owner.EmitArithmeticLine(operation.SourceLine, ref at);
                    EmitChainArithmetic(operation.Operator, 1);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(constant);
                    owner.Operand(target, 2);
                }
            };
        }
    }
}
