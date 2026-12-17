using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTupleListRecursions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitRebuiltPairs(function, failure),
                2 => TryEmitSearchProjection(function, entry) || TryEmitEnumeratedPairs(function, failure)
                    || TryEmitFoldedProjection(function),
                3 => TryEmitUnzippedPairs(function, failure, entry),
                _ => false
            };
        }

        private void EmitListTerminator(int input, int failure)
        {
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, input);
            if (input != 0)
            {
                owner.EmitConstant(Nil.Value, 0);
            }

            owner.instructions.WriteByte(BeamEmissionFormat.Return);
        }

        private bool TryEmitRebuiltPairs(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [..,
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable rest }],
                    Guard: null, Body: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable x, var y] }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recurse
                    }
                },
                { Patterns: [var empty], Guard: null, Body: var nil }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !IndependentVariables(tuple.Items, rest)
                || tuple.Items is not [Erlang.Pattern.Variable k, Erlang.Pattern.Variable v, ..] || !DistinctBindings(k, v, rest) || x.Name != k.Name
                || recurse.Function != function.Name || !MatchesVariables(recurse.Arguments, rest))
            {
                return false;
            }

            var project = y as Expr.Call;
            Expr.Call? skip = null;
            if (function.Clauses.Count == 3)
            {
                if (y is not Expr.Variable kept || kept.Name != v.Name
                    || function.Clauses[0] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple hd,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable same, ..] } snd], Tail: Erlang.Pattern.Variable tail
                        }],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.List { Items: [Expr.Tuple rebuilt], Tail: Expr.Variable remaining }]
                        } again
                    }
                    || again.Function != function.Name || tail.Name != remaining.Name || hd.Items.Count != tuple.Items.Count
                    || snd.Items.Count != hd.Items.Count || hd.Items[0] is not Erlang.Pattern.Variable lead || lead.Name != same.Name
                    || !IndependentVariables(hd.Items.Concat(snd.Items.Skip(1)), tail) || IsWildcard(tail)
                    || hd.Items.Any(IsWildcard) || !MatchesVariables(rebuilt.Items, hd.Items.Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                skip = again;
            }
            else if (function.Clauses.Count != 2 || project is null || !MatchesVariables(project.Arguments, v)
                || !TryResolveOrdinaryCallTarget(project, out _))
            {
                return false;
            }

            int save = skip is null ? 0 : Label();
            int stop = Label();
            owner.EmitNonemptyList(0, stop);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, tuple.Items.Count, failure);
            var previous = location;
            if (project is not null)
            {
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 1);
                SaveRequestField(1, 0, 0);
                owner.EmitTuplePart(1, 1, 0);
                previous = EmitBranchCall(project, previous);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTuplePart(1, 0, 0);
                owner.EmitTuplePart(1, 1, 3);
                owner.EmitNonemptyList(2, save);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    5
                );
                EmitTupleArityGuard(4, tuple.Items.Count, save);
                owner.EmitTuplePart(4, 0, 4);
                owner.Op(ExactEqualTest, LabelTag, save);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(ConsHeapWords, 6);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 5, 0);
                EmitPreparedTail(skip!, location);
                Mark(save);
                EmitFrameAllocation(4, 2);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(3, 1);
                owner.MoveToX0(XRegisterTag, 2);
            }

            EmitBranchCall(recurse, previous);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(stop);
            EmitListTerminator(0, failure);

            return true;
        }

        private bool TryEmitSearchProjection(FunctionDefinition function, int entry)
        {
            if (function.Clauses is not [
                { Patterns: [Erlang.Pattern.Literal sentinel, var ignore], Guard: null, Body: Expr.Literal same },
                {
                    Patterns: [Erlang.Pattern.Variable k, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, ..] } tuple],
                        Tail: Erlang.Pattern.Variable suffix
                    }], Guard: null, Body: Expr.Variable found
                },
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable next }],
                    Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false } repeat
                },
                {
                    Patterns: [Erlang.Pattern.Variable last, Erlang.Pattern.Variable any], Guard: null,
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable arg] }
                }]
                || !IsWildcard(ignore) || !same.Value.Equals(sentinel.Value) || IsWildcard(k) || k.Name != key.Name
                || ReadIndependentFields(tuple, IsWildcard(suffix) ? [] : [suffix.Name]) is not { } fields
                || !fields.TryGetValue(found.Name, out int index) || !DistinctBindings(first, next) || !IndependentVariables([head], first, next)
                || repeat.Function != function.Name || !MatchesVariables(repeat.Arguments, first, next)
                || IsWildcard(last) || last.Name == any.Name || last.Name != arg.Name)
            {
                return false;
            }

            int search = Label();
            int more = Label();
            int missing = Label();
            owner.Op(ExactEqualTest, LabelTag, search);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel.Value);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(search);
            owner.EmitNonemptyList(1, missing);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitTupleArityGuard(2, tuple.Items.Count, more);
            owner.EmitTuplePart(2, 0, 3);
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(2, index, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(more);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, null);
            Mark(missing);
            EmitTaggedRegisterResult(tag);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitUnzippedPairs(FunctionDefinition function, int failure, int entry)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                        Tail: Erlang.Pattern.Variable rest
                    }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Guard: null, Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable tail,
                        Expr.List { Items: [Expr.Variable f], Tail: Expr.Variable left },
                        Expr.List { Items: [Expr.Variable s], Tail: Expr.Variable right }]
                    } recurse
                },
                { Patterns: [var empty, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y], Guard: null, Body: Expr.Tuple answer }]
                || !DistinctBindings(
                    first,
                    second,
                    rest,
                    a,
                    b
                ) || !DistinctBindings(x, y)
                || !IsEmptyListPattern(empty) || !MatchesVariables(answer.Items, x, y) || recurse.Function != function.Name
                || tail.Name != rest.Name || f.Name != first.Name || s.Name != second.Name || left.Name != a.Name || right.Name != b.Name)
            {
                return false;
            }

            int stop = Label();
            owner.EmitNonemptyList(0, stop);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 2, failure);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 5);
            owner.EmitTuplePart(3, 0, 0);
            owner.EmitTuplePart(3, 1, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            owner.MoveToX0(XRegisterTag, 4);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, null);
            Mark(stop);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitInputPairReturn(3, 1, 2);

            return true;
        }

        private bool TryEmitEnumeratedPairs(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable n, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable col], Tail: Erlang.Pattern.Variable row }, Erlang.Pattern.Variable value]
                        }],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Guard: null, Body: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Tuple key, Expr.Variable item, Expr.Variable index] }],
                        Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable count,
                                Right: Expr.Literal { Value: Integer step }
                            } inc, Expr.Variable tail]
                        } recurse
                    }
                },
                { Patterns: [Erlang.Pattern.Variable _, var empty], Guard: null, Body: var nil }]
                || !DistinctBindings(
                    n,
                    col,
                    row,
                    value,
                    rest
                ) || !MatchesVariables(key.Items, row, col)
                || item.Name != value.Name || index.Name != n.Name || count.Name != n.Name || step.Value <= 0 || tail.Name != rest.Name
                || recurse.Function != function.Name || !IsEmptyListPattern(empty) || !IsNilExpression(nil)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) => caller == function ? ReferenceEquals(call, recurse)
                    : call.Arguments[0] is Expr.Literal { Value: Integer start } && start.Value >= 1
                ))
            {
                return false;
            }

            int stop = Label();
            owner.EmitNonemptyList(1, stop);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitTupleArityGuard(2, 2, failure);
            owner.EmitTuplePart(2, 0, 4);
            owner.frameEntryTupleReads.Add((failure + 1, 2, 1, 2));
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitNonemptyList(4, failure);
            owner.EmitListParts(
                4,
                XRegisterTag,
                1,
                XRegisterTag,
                4
            );
            var previous = location;
            owner.EmitArithmeticLine(inc.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 5);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, inc.Operator, 2));
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: 1);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 4);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 5);
            EmitBranchCall(recurse, previous);
            EmitOwnedRecordHeap(3 + 4 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(4);
            Mark(stop);
            EmitListTerminator(1, failure);

            return true;
        }

        private bool TryEmitFoldedProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.Variable z] },
                            Value: Expr.Call { Module: null, DynamicRemote: false } compute
                        },
                    Expr.Tuple { Items: [Expr.Call merge, Expr.Variable retained] }]
                    }
                }]
                || !DistinctBindings(
                    a,
                    b,
                    x,
                    y,
                    z
                ) || !MatchesVariables(compute.Arguments, a, b)
                || !MatchesVariables(merge.Arguments, y, x) || !TryResolveOrdinaryCallTarget(merge, out _)
                || retained.Name != z.Name || !localFunctions.TryGetValue((compute.Function, 2), out var target)
                || !ProvesStructuralValue(target, -1, new RequiredTuple(3)))
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            EmitFrameInitialization(0, 1);
            var previous = EmitBranchCall(compute, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            SaveRequestField(0, 2, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(merge, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
