using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Pairs and atoms form the only normal outputs. The payload must
        // independently be a pair or an atom on all caller and loop edges.
        private bool HasRankedPairPayload(Expr.Call entry, Atom tag, Atom absent)
        {
            if (!HasClosedSettingResults(
                entry,
                tag,
                absent,
                null
            ))
                return false;

            var pending = new Stack<(Expr Value, FunctionDefinition? Scope, Clause? Arm)>();
            var visited = new HashSet<(string, int)>();
            pending.Push((entry, null, null));
            bool seen = false;
            while (pending.TryPop(out var node))
            {
                switch (node.Value)
                {
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push((sequence.Items[^1], node.Scope, node.Arm));
                        break;
                    case Expr.If guards:
                        foreach (var arm in guards.Clauses)
                            pending.Push((arm.Body, node.Scope, node.Arm));

                        break;
                    case Expr.Case choice:
                        foreach (var arm in choice.Clauses)
                            pending.Push((arm.Body, node.Scope, node.Arm));

                        break;
                    case Expr.Call { Module: null, DynamicRemote: false } target:
                        var key = (target.Function, target.Arguments.Count);
                        if (!localFunctions.TryGetValue(key, out var local) || owner.IsDeclaredNative(key))
                            return false;

                        if (visited.Add(key))
                            foreach (var row in local.Clauses)
                                pending.Push((row.Body, local, row));

                        break;
                    case Expr.Literal { Value: Atom atom } when atom.Equals(absent):
                        break;
                    case Expr.Tuple { Items: [Expr.Literal head, Expr.Variable item] } when head.Value.Equals(tag):
                        if (node.Scope is not { } function || node.Arm is not { } clause || item.Name == VariableScopeNames.Wildcard)
                            return false;

                        int index = clause.Patterns.ToList().FindIndex(p => p is Erlang.Pattern.Variable v && v.Name == item.Name);
                        if (index < 0 || !HasOnlyLocalCalls(
                            function,
                            function.Arity,
                            (caller, call) =>
                            {
                                Expr value = call.Arguments[index];
                                while (value is Expr.Match binding)
                                    value = binding.Value;

                                if (value is Expr.Tuple { Items.Count: 2 } or Expr.Literal { Value: Atom or TupleTerm { Items.Count: 2 } })
                                    return true;

                                return caller == function && value is Expr.Variable current
                                    && caller.Clauses.Any(c => c.Patterns[index] is Erlang.Pattern.Variable arg && current.Name == arg.Name
                                        && HasUnshadowedInvocation(c, call));
                            }
                        ))
                            return false;

                        seen = true;
                        break;
                    default:
                        return false;
                }
            }

            return seen;
        }

        private sealed record SplitPairChain(
            Expr.Call First,
            Expr.Match Original,
            Expr.Call Transform,
            Expr.Call Second,
            Expr.Match Updated,
            Expr.Binary? Left = null,
            Expr.Binary? Right = null
        );

        private SplitPairChain? ReadSplitPairChain(
            Expr[] items,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable[] scope,
            Erlang.Pattern.Variable? prefix = null
        )
        {
            if (items is not [
                Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, var ignored] }, Value: Expr.Call first } original,
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable b, Erlang.Pattern.Variable c] },
                    Value: Expr.Call { Arguments: [Expr.Call transform] } second
                } updated,
                Expr.Tuple { Items: [var left, var right, Expr.Variable end] }]
                || end.Name != c.Name || !DistinctBindings([.. scope, a, b, c])
                || !IndependentVariables([ignored], [.. scope, a, b, c]) || !MatchesVariables(first.Arguments, input)
                || !MatchesVariables(transform.Arguments, context, input)
                || !new[] { first, transform, second }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            if (prefix is null)
                return left is Expr.Variable x && x.Name == a.Name && right is Expr.Variable y && y.Name == b.Name
                    ? new(
                        first,
                        original,
                        transform,
                        second,
                        updated
                    ) : null;

            return left is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable u, Right: Expr.Variable v } append
                && right is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable w, Right: Expr.Variable z } other
                && u.Name == prefix.Name && v.Name == a.Name && w.Name == prefix.Name && z.Name == b.Name
                    ? new(
                        first,
                        original,
                        transform,
                        second,
                        updated,
                        append,
                        other
                    ) : null;
        }

        private sealed record PairSearchChoice(
            Expr.Case Choice,
            Expr.Call Select,
            Expr.Call Rewrite,
            Term Options,
            SplitPairChain Split,
            Expr.Call Retry,
            Expr.Call? Element,
            Integer? Index,
            Term? Expected
        );

        private PairSearchChoice? ReadPairSearchChoice(Clause row, bool guarded)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable subject, AliasPattern alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call select, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: var rest and [
                            Expr.Match { Pattern: Erlang.Pattern.Variable rewritten, Value: Expr.Call rewrite }, ..]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }],
                            Body: Expr.Call { Arguments: [Expr.Variable c, Expr.Variable request, var nil] } retry
                        }]
                    } choice
                }
                || !TryReadPatternAlias(alias, out var list, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple { Items: [var left, var right] }], Tail: { } unused }
                || !IsWildcard(unused) || !DistinctBindings(
                    context,
                    subject,
                    list,
                    a,
                    b,
                    rewritten
                ) || !MatchesVariables(select.Arguments, list, subject)
                || !TryResolveOrdinaryCallTarget(select, out _) || !HasRankedPairPayload(select, tag, miss)
                || !TryResolveOrdinaryCallTarget(retry, out _) || c.Name != context.Name || request.Name != subject.Name || !IsNilExpression(nil)
                || ReadPairSubstitution(
                    rewrite,
                    subject,
                    a,
                    b
                ) is not { } options
                || ReadSplitPairChain(
                    rest.Skip(1).ToArray(),
                    context,
                    rewritten,
                    [context, subject, list, a, b, rewritten]
                ) is not { } split)
                return null;

            if (!guarded)
                return row.Guard is null && IsWildcard(left) && IsWildcard(right)
                    ? new(
                        choice,
                        select,
                        rewrite,
                        options,
                        split,
                        retry,
                        null,
                        null,
                        null
                    ) : null;

            return row.Guard is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual,
                Left: Expr.Call
                {
                    Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index },
                        Expr.Variable target]
                } element, Right: Expr.Literal expected
            }
                && left is Erlang.Pattern.Variable x && right is Erlang.Pattern.Variable y && x.Name == a.Name && y.Name == b.Name
                && target.Name == a.Name && index.Value > 0 && owner.ResolvesErlangBif(element)
                    ? new(
                        choice,
                        select,
                        rewrite,
                        options,
                        split,
                        retry,
                        element,
                        index,
                        expected.Value
                    ) : null;
        }

        private bool TryEmitRankedPairSearch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable subject, var nil],
                    Body: Expr.Sequence
                    {
                        Items: var steps and [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable basis] },
                            Value: Expr.Call seed
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Variable root, Right: Expr.Variable arg
                            } append
                        }, ..]
                    }
                }, var first, var second]
                || !IsEmptyListPattern(nil) || !DistinctBindings(
                    context,
                    subject,
                    prefix,
                    basis,
                    bound
                )
                || root.Name != basis.Name || arg.Name != subject.Name || !MatchesVariables(seed.Arguments, context)
                || !TryResolveOrdinaryCallTarget(seed, out _) || !HasFixedTupleCallResult(seed, 2)
                || ReadSplitPairChain(
                    steps.Skip(2).ToArray(),
                    context,
                    bound,
                    [context, subject, prefix, basis, bound],
                    prefix
                ) is not { } split
                || ReadPairSearchChoice(first, true) is not { } guarded || ReadPairSearchChoice(second, false) is not { } general)
                return false;

            int generalEntry = Label();
            int done = Label();
            var errors = new List<Action>();
            owner.EmitNonemptyList(2, done);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            EmitTupleArityGuard(3, 2, failure);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 3);
            owner.Op(BifTwo, LabelTag, generalEntry);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, guarded.Element!.Function, 2));
            owner.LiteralOperand(guarded.Index!);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 5);
            owner.Op(ExactEqualTest, LabelTag, generalEntry);
            owner.Operand(XRegisterTag, 5);
            owner.LiteralOperand(guarded.Expected!);
            EmitSearch(guarded);
            Mark(generalEntry);
            EmitSearch(general);
            Mark(done);
            EmitProjectionTest(IsNil, 2, failure);
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            var at = EmitBranchCall(seed, location);
            SaveRequestField(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(2, 1);
            ClearDetailSlots(2);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitSplits(split, at);
            foreach (var error in errors)
                error();

            return true;

            void EmitSearch(PairSearchChoice row)
            {
                bool constrained = row.Element is not null;
                int frame = constrained ? 4 : 3;
                int miss = Label();
                int invalid = Label();
                EmitFrameAllocation(constrained ? 5 : 3, frame);
                if (constrained)
                {
                    SaveOutgoingX(4, 0);
                    SaveOutgoingX(3, 1);
                }
                else
                    EmitFrameInitialization(0, 1);

                SaveOutgoingX(1, frame - 2);
                SaveOutgoingX(0, frame - 1);
                owner.MoveToX0(XRegisterTag, 2);
                var previous = EmitBranchCall(row.Select, location);
                owner.Op(IsTuple, LabelTag, miss);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.EmitTuplePart(0, 1, 1);
                owner.Op(IsTuple, LabelTag, invalid);
                owner.EmitTypedRegister(1, AtomTypeBits | TupleTypeBits);
                if (constrained)
                {
                    owner.EmitTuplePart(1, 0, 2);
                    owner.Op(ExactEqualTest, LabelTag, invalid);
                    owner.Operand(XRegisterTag, 2);
                    owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
                    owner.EmitTuplePart(1, 1, 1);
                    owner.Op(ExactEqualTest, LabelTag, invalid);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(YRegisterTag, 1);
                    ReloadOutgoingY(0, 1);
                    ReloadOutgoingY(1, 2);
                }
                else
                {
                    owner.EmitTuplePart(1, 0, 0);
                    owner.EmitTuplePart(1, 1, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                owner.EmitConstant(row.Options, 3);
                ReloadOutgoingY(frame - 2, 0);
                if (constrained)
                {
                    ClearDetailSlots(1, 2);
                    EmitRangeTrim(1, 3);
                }
                else
                    ClearDetailSlots(1);

                EmitSplits(row.Split, EmitBranchCall(row.Rewrite, previous));
                Mark(miss);
                ReloadOutgoingY(frame - 2, 1);
                owner.EmitConstant(Nil.Value, 2);
                ReloadOutgoingY(frame - 1, 0);
                EmitProtectedProjectionTail(row.Retry, frame, previous);
                errors.Add(() =>
                {
                    Mark(invalid);
                    EmitCaseEnd(CaseSourceLocation(row.Choice));
                });
            }

            void EmitSplits(SplitPairChain plan, BeamSourceLocation previous)
            {
                int firstFailed = Label();
                int lastFailed = Label();
                bool prepend = plan.Left is not null;
                int saved = prepend ? 2 : 1;
                SaveOutgoingX(0, saved);
                previous = EmitBranchCall(plan.First, previous);
                SaveOutgoingX(0, 0);
                EmitTupleArityGuard(0, 2, firstFailed);
                ReloadOutgoingY(saved, 1);
                ReloadOutgoingY(saved + 1, 0);
                if (prepend)
                    ClearDetailSlots(saved, saved + 1);
                else
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        saved + 1
                    );
                    EmitRangeTrim(saved + 1, 1);
                }

                previous = EmitBranchCall(plan.Transform, previous);
                previous = EmitBranchCall(plan.Second, previous);
                if (prepend)
                    SaveOutgoingX(0, saved + 1);

                EmitTupleArityGuard(0, 2, lastFailed);
                if (prepend)
                {
                    owner.EmitTuplePart(
                        0,
                        0,
                        1,
                        YRegisterTag
                    );
                    EmitRangeTrim(1, 3);
                    ReloadOutgoingY(0, 0);
                    owner.EmitArithmeticLine(plan.Left!.SourceLine, ref previous);
                    EmitAppend();
                    owner.EmitTuplePart(
                        2,
                        0,
                        1,
                        YRegisterTag
                    );
                    SaveOutgoingX(0, 1);
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 2);
                    owner.EmitArithmeticLine(plan.Right!.SourceLine, ref previous);
                    EmitAppend();
                    EmitOwnedRecordHeap(4, 1);
                    owner.EmitTuplePart(
                        1,
                        1,
                        1,
                        YRegisterTag
                    );
                    owner.EmitTagMatchTuple(
                        0,
                        (YRegisterTag, 0),
                        (XRegisterTag, 0),
                        (XRegisterTag, 1)
                    );
                    owner.EmitFrameReturn(2);
                }
                else
                {
                    EmitOwnedRecordHeap(4, 1);
                    owner.EmitTuplePart(
                        0,
                        0,
                        1,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(0, 0, 2);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.EmitTagMatchTuple(
                        0,
                        (XRegisterTag, 1),
                        (XRegisterTag, 2),
                        (XRegisterTag, 0)
                    );
                    owner.EmitFrameReturn(1);
                }

                errors.Add(() =>
                {
                    EmitBinaryDetailBadMatch(lastFailed, plan.Updated, plan.Second);
                    EmitBinaryDetailBadMatch(firstFailed, plan.Original, plan.First);
                });
            }
        }
    }
}
