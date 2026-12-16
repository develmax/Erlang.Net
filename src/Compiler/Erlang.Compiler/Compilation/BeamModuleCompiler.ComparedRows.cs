using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ComparedRow(
            Atom? Tag,
            Expr.Call? Predicate,
            bool AlwaysTrue,
            (Expr.Apply Left, Expr.Apply Right)[] Comparisons,
            Expr.Call Output,
            Term Key
        );

        private bool TryEmitComparedRows(FunctionDefinition function)
        {
            int width = function.Arity;
            if (!CanEmitClosedTryTuple(function) || width is not (3 or 4)
                || function.Clauses is not [var tagged, var compared, var fallback, { Guard: null } done]
                || fallback is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable next }, ..],
                    Body: Expr.Call pass
                }
                || !IsEffectWildcard(ignored) || !IsEmptyListPattern(done.Patterns[0])
                || !IsNilExpression(done.Body) || !HasUnconditionalParameters(done with { Patterns = done.Patterns.Skip(1).ToArray() })
                || fallback.Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable)
                || !entries.TryGetValue((function.Name, width), out int entry))
            {
                return false;
            }

            Erlang.Pattern.Variable[] forwarded = [next, .. fallback.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()];
            if (!DistinctBindings(forwarded) || !IsNext(pass, forwarded)
                || ReadRow(tagged, true) is not { Tag: { } tag, Predicate: { } test } common
                || ReadRow(compared, false) is not { } selected)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            bool split = width == 4;
            int first = split ? Label() : 0;
            int rejectFirst = split || !common.AlwaysTrue ? Label() : 0;
            int alternate = Label();
            int rejectSecond = !split || !common.AlwaysTrue ? Label() : 0;
            int skip = Label();
            int empty = Label();
            int key = width + 1;
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                0
            );
            if (split)
            {
                // Different tuple arities are disjoint. Try the larger one
                // first, while retaining the tail in X0 for a relaxed skip.
                owner.Op(IsTuple, LabelTag, skip);
                owner.Operand(XRegisterTag, width);
                owner.instructions.WriteByte(SelectTupleArity);
                owner.EmitTypedRegister(width, TupleTypeBits);
                owner.Operand(LabelTag, skip);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(LabelTag, alternate);
                owner.Operand(BeamWire.UnsignedTag, width - 1);
                owner.Operand(LabelTag, first);
                Mark(first);
                owner.EmitTuplePart(width, 1, key);
                owner.EmitTuplePart(width, 2, key + 1);
                Comparisons(key + 1, rejectFirst);
                Mark(alternate);
                owner.EmitTuplePart(width, 0, key);
                owner.EmitAtomTest(key, tag.Name, skip);
                owner.EmitTuplePart(width, 1, width);
                EmitTupleArityGuard(width, 2, skip);
                Tagged(rejectSecond);
            }
            else
            {
                // The tagged row precedes the general row, including on a
                // false predicate. Only a pattern mismatch tries the next row.
                EmitTupleArityGuard(width, 2, skip);
                owner.EmitTuplePart(width, 0, key);
                owner.EmitTuplePart(width, 1, width);
                owner.EmitAtomTest(key, tag.Name, alternate);
                // A non-tuple cannot match either row. Only an arity miss retries.
                owner.Op(IsTuple, LabelTag, skip);
                owner.Operand(XRegisterTag, width);
                owner.Op(TestArity, LabelTag, alternate);
                owner.Operand(XRegisterTag, width);
                owner.Operand(BeamWire.UnsignedTag, 2);
                Tagged(rejectFirst);
                Mark(alternate);
                Comparisons(width, rejectSecond);
            }

            Mark(skip);
            EmitTailLocal(entry, width, null);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;

            bool IsNext(Expr value, Erlang.Pattern.Variable[] args) =>
                value is Expr.Call { DynamicRemote: false, Module: null } call
                && call.Function == function.Name && MatchesVariables(call.Arguments, args);

            ComparedRow? ReadRow(Clause clause, bool taggedForm)
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple row], Tail: Erlang.Pattern.Variable tail }, ..],
                        Body: Expr.Case choice
                    } || row.Items.Count != (taggedForm ? 2 : width - 1)
                    || row.Items[^1] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable value] }
                    || clause.Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable))
                {
                    return null;
                }

                Erlang.Pattern.Variable[] args = [tail, .. clause.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()];
                var bindings = new HashSet<string>(StringComparer.Ordinal);
                if (!BindOnce(bindings, args) || !BindOnce(bindings, name, value))
                {
                    return null;
                }

                Atom? marker = null;
                var pairs = new List<(Expr.Apply Left, Expr.Apply Right)>();
                Expr? check;
                if (taggedForm)
                {
                    if (row.Items[0] is not Erlang.Pattern.Literal { Value: Atom markerAtom })
                    {
                        return null;
                    }

                    marker = markerAtom;
                    check = choice.Value;
                }
                else
                {
                    check = choice.Value;
                    for (int i = 0; i < width - 2; i++)
                    {
                        Expr? comparison = check;
                        check = null;
                        if (comparison is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                        {
                            comparison = both.Left;
                            check = both.Right;
                        }

                        if (row.Items[i] is not Erlang.Pattern.Variable field || !BindOnce(bindings, field)
                            || comparison is not Expr.Binary { Operator: ErlangOperators.ExactEqual } same
                            || ReadUnaryInvocation(same.Left, args[1], field) is not { } firstUse
                            || ReadUnaryInvocation(same.Right, args[1], args[i + 2]) is not { } secondUse)
                        {
                            return null;
                        }

                        pairs.Add((firstUse, secondUse));
                    }

                    if ((width == 3) != (check is not null))
                    {
                        return null;
                    }
                }

                bool trueOnly = false;
                Expr.Call? guard = null;
                if (check is not null)
                {
                    if (check is not Expr.Call predicate || !HasOrdinaryClosedTryTarget(predicate)
                        || !MatchesVariables(predicate.Arguments, name)
                        || !ProjectionReturnsBoolean(new EntryCall(
                            predicate,
                            null,
                            [],
                            []
                        )))
                    {
                        return null;
                    }

                    trueOnly = OnlyReturnsTrue(localFunctions[(predicate.Function, 1)]);
                    guard = predicate;
                }

                Expr accepted;
                if (ReadBooleanBranches(choice, out var yes, out var no) && IsNext(no, args))
                {
                    accepted = yes;
                }
                else if (taggedForm && trueOnly && choice.Clauses is
                    [{ Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var sole }])
                {
                    accepted = sole;
                }
                else
                {
                    return null;
                }

                if (accepted is not Expr.List
                    {
                        Items: [Expr.Call { Arguments: [var literal, Expr.List { Tail: null } arguments] } format],
                        Tail: Expr.Call more
                    }
                    || !IsNext(more, args) || !MatchesVariables(arguments.Items, name, value)
                    || !AttributeLiteral.TryNormalizeConstant(literal, out var constant)
                    || !TryResolveOrdinaryCallTarget(format, out var targetModule))
                {
                    return null;
                }

                return new ComparedRow(
                    marker,
                    guard,
                    trueOnly,
                    pairs.ToArray(),
                    format with { Module = targetModule },
                    constant
                );
            }

            void SaveContinuation(int baseSlot)
            {
                SaveOutgoingX(0, baseSlot);
                for (int i = width - 1; i > 0; i--)
                {
                    SaveOutgoingX(i, baseSlot + width - i);
                }
            }

            void Tagged(int reject)
            {
                EmitFrameAllocation(width + 1, width + 2);
                SaveContinuation(2);
                EmitRangeProjection(width, 0, 1);
                EmitRangeProjection(width, 1, 0);
                ReloadOutgoingY(1, 0);
                var at = EmitBranchCall(test, location);
                if (!common.AlwaysTrue)
                {
                    owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
                }

                PackSaved(1, 0);
                Finish(
                    common,
                    at,
                    2,
                    reject
                );
            }

            void Comparisons(int pair, int reject)
            {
                int callbackSlot = width + 2;
                EmitTupleArityGuard(pair, 2, skip);
                EmitGeneralFrame(split ? pair + 1 : key + 1, width + 2, width + 3);
                if (split)
                {
                    SaveOutgoingX(key, 1);
                }

                SaveOutgoingX(pair, 2);
                SaveContinuation(3);
                if (split)
                {
                    owner.EmitTuplePart(width, 0, 0);
                }
                else
                {
                    EmitRangeProjection(pair, 1, 1);
                    owner.MoveToX0(XRegisterTag, key);
                }

                var at = location;
                for (int i = 0; i < selected.Comparisons.Length; i++)
                {
                    var operands = selected.Comparisons[i];
                    if (i > 0)
                    {
                        ReloadOutgoingY(callbackSlot, 1);
                        ReloadOutgoingY(i, 0);
                        EmitFrameInitialization(0, i + 1);
                    }

                    EmitUnaryInvocation(operands.Left, i > 0, ref at);
                    SaveOutgoingX(0, i);
                    ReloadOutgoingY(callbackSlot - 1 - i, 0);
                    ReloadOutgoingY(callbackSlot, 1);
                    EmitUnaryInvocation(operands.Right, true, ref at);
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.Operand(YRegisterTag, i);
                    owner.Operand(XRegisterTag, 0);
                }

                if (selected.Predicate is { } predicate)
                {
                    owner.Op(GetTupleElement, YRegisterTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, 0);
                    owner.Operand(YRegisterTag, 2);
                    EmitFrameInitialization(0, 1);
                    ReloadOutgoingY(2, 0);
                    at = EmitBranchCall(predicate, at);
                    if (!selected.AlwaysTrue)
                    {
                        owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
                    }

                    PackSaved(2, 1);
                }
                else
                {
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
                    EmitSavedRecordField(2, 0, 0);
                    EmitSavedRecordField(2, 1, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
                }

                Finish(
                    selected,
                    at,
                    3,
                    reject
                );
            }

            void PackSaved(int firstSlot, int secondSlot)
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, secondSlot), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, firstSlot), 0, 1);
            }

            void Finish(
                ComparedRow row,
                BeamSourceLocation at,
                int retire,
                int reject
            )
            {
                EmitRangeTrim(retire, width);
                owner.EmitConstant(row.Key, 0);
                EmitBranchCall(row.Output, at);
                ReloadOutgoingY(0, width);
                for (int i = width - 2; i >= 1; i--)
                {
                    ReloadOutgoingY(width - i, i);
                }

                SaveOutgoingX(0, width - 1);
                ReloadOutgoingY(1, width - 1);
                EmitRangeTrim(width - 1, 1);
                owner.MoveToX0(XRegisterTag, width);
                owner.EmitRecursiveCons(entry, width);
                if (reject == 0)
                {
                    return;
                }

                Mark(reject);
                for (int i = width - 1; i > 0; i--)
                {
                    ReloadOutgoingY(retire + width - i, i);
                }

                ReloadOutgoingY(retire, 0);
                EmitTailLocal(entry, width, retire + width);
            }
        }
    }
}
