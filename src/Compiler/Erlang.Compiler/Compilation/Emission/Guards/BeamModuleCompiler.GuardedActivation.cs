using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIdentityGuardExit(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [var head, var tail] } branch,
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context] } other]
                || IsWildcard(input) || !IndependentVariables([context], input))
                return false;

            if (head is Erlang.Pattern.Literal key && tail is Erlang.Pattern.Variable saved && !IsWildcard(saved)
                && branch.Body is Expr.Tuple { Items: [Expr.Call make, Expr.Variable carried] }
                && IsImmediateBif(make) && carried.Name == saved.Name && other.Body is Expr.Variable old && old.Name == input.Name)
            {
                int fallback = Label();
                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(key.Value);
                EmitOwnedRecordHeap(3, 2);
                EmitNullaryValue(make, 0);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                owner.instructions.WriteByte(Return);
                Mark(fallback);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (head is not Erlang.Pattern.Variable ignored || tail is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, ..]
                } tuple
                || !TryFoldSourceConstant(branch.Body, out var result) || other.Body is not Expr.Call forward
                || !DistinctBindings(input, context) || !MatchesVariables(forward.Arguments, input, context)
                || !TryResolveOrdinaryCallTarget(forward, out _))
                return false;

            var fields = new List<(int Index, Term Expected)>();
            var names = new HashSet<string>(StringComparer.Ordinal) { ignored.Name };
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Erlang.Pattern.Literal test)
                    fields.Add((i, test.Value));
                else if (tuple.Items[i] is not Erlang.Pattern.Variable variable || !IsWildcard(variable) && !names.Add(variable.Name))
                    return false;
            }

            if (fields.Count == 0)
                return false;

            // A failed field test must still see the original arguments.
            int miss = Label();
            EmitDetailRecordTest(
                1,
                tuple.Items.Count,
                tag,
                miss
            );
            foreach (var (index, expected) in fields)
            {
                owner.EmitTuplePart(1, index, 2);
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(expected);
            }

            owner.EmitLiteralReturn(result);
            Mark(miss);
            EmitPreparedTail(forward, location);

            return true;
        }

        private sealed record NoticeJoin(
            Expr.RecordAccess Test,
            Term[] Keys,
            Atom Tag,
            int Width,
            Expr.Call Effect,
            Term Cause,
            int Position,
            Term Value,
            Term Marker,
            Term Default
        );

        private NoticeJoin? ReadNoticeJoin(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom },
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                    }, Erlang.Pattern.Variable state],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.RecordAccess
                        {
                            Value: Expr.Variable checkedState
                        } test, Right: Expr.Variable expected
                    },
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            _, _, ..,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, ..]
                                } known], Body: Expr.Literal
                            },
                            {
                                Guard: null, Patterns: [var skip], Body: Expr.Call
                                {
                                    Arguments: [
                                Expr.Literal reason, Expr.Variable item, Expr.Variable argument]
                                } call
                            }]
                        } choice,
                            Expr.Tuple
                        {
                            Items: [Expr.Literal marker, Expr.Variable result, Expr.RecordUpdate
                            {
                                Value: Expr.Variable old, Fields: [{ Value: var change } write]
                            } update]
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable prior],
                    Body: Expr.Tuple { Items: [Expr.Literal fallback, Expr.Variable same] }
                }]
                || !DistinctBindings(key, value, state) || !IndependentVariables([ignored], prior) || IsWildcard(prior)
                || checkedState.Name != state.Name || key.Name != expected.Name || value.Name != selected.Name
                || !IndependentVariables(
                    known.Items.Skip(1),
                    key,
                    value,
                    state
                ) || !IsEffectWildcard(skip)
                || value.Name != item.Name || state.Name != argument.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || value.Name != result.Name || state.Name != old.Name || test.Name != update.Name || test.Arity != update.Arity
                || test.Index <= 0 || test.Index >= test.Arity || write.Index < 1 || write.Index >= test.Arity
                || !TryFoldSourceConstant(change, out var constant) || prior.Name != same.Name)
                return null;

            var keys = new HashSet<Atom>();
            foreach (var arm in choice.Clauses.SkipLast(2))
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }], Body: Expr.Literal } || !keys.Add(atom))
                    return null;
            }

            return new(
                test,
                keys.Order(MapKeyOrder).Cast<Term>().ToArray(),
                tag,
                known.Items.Count,
                call,
                reason.Value,
                write.Index,
                constant,
                marker.Value,
                fallback.Value
            );
        }

        private bool TryEmitNoticeJoin(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || ReadNoticeJoin(function) is not { } plan || function.Clauses[0].Patterns[0] is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom kind }, ..]
                })
                return false;

            int miss = Label();
            int atoms = Label();
            int effect = Label();
            int join = Label();
            EmitDetailRecordTest(
                0,
                3,
                kind,
                miss
            );
            EmitDetailRecordTest(
                1,
                plan.Test.Arity,
                Term.A(plan.Test.Name),
                miss
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(1, plan.Test.Index, 3);
            owner.EmitRegisterEquality(3, 2, miss);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            SaveRequestField(0, 2, 0);
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, effect);
            owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, plan.Width);
            owner.LiteralOperand(plan.Tag);
            owner.Op(Jump, LabelTag, join);
            Mark(atoms);
            owner.Op(SelectValue, YRegisterTag, 0);
            owner.EmitMembershipSelectTable(effect, plan.Keys.Select(term => (term, join)).ToArray());
            Mark(effect);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(plan.Cause, 0);
            EmitBranchCall(plan.Effect, location);
            Mark(join);
            EmitOwnedRecordHeap(plan.Test.Arity + 1 + 4, 0);
            EmitSingleRecordWrite(
                plan.Test.Arity,
                plan.Position,
                YRegisterTag,
                1,
                XRegisterTag,
                0,
                plan.Test.Arity < RecordUpdateArityLimit ? ReuseRecordUpdateHint : RecordCopyHint,
                () => owner.LiteralOperand(plan.Value)
            );
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Marker);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(miss);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Default);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitGuardedListActivation(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Tail: null, Items: [
                    Erlang.Pattern.Variable module, Erlang.Pattern.Variable input, Erlang.Pattern.Variable option]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Call { Arguments: [var first, var second] } configure,
                        Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call prepare },
                        Expr.Case
                            {
                                Value: Expr.Call call, Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom success },
                                Erlang.Pattern.Variable handle, Erlang.Pattern.Variable data]
                                    }], Guard: var test,
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Call bind, Expr.Call notify,
                                    Expr.Tuple { Items: [Expr.Literal result, var constructed] }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: Expr.Literal keep },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason]
                                    }],
                                    Body: Expr.Tuple { Items: [Expr.Literal rejected, Expr.Variable old] }
                                }]
                            } choice]
                        }
                    }]
                || !DistinctBindings(
                    module,
                    input,
                    option,
                    context,
                    handle,
                    data
                ) || !DistinctBindings(
                    module,
                    input,
                    option,
                    context,
                    reason
                )
                || !TryFoldSourceConstant(first, out var a) || !TryFoldSourceConstant(second, out var b)
                || !TryResolveOrdinaryCallTarget(configure, out _) && !(configure.Function == AutoImportNames.ProcessFlag && owner.ResolvesErlangBif(configure))
                || !MatchesVariables(prepare.Arguments, option, module) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || ReadFixedApply(call) is not { Module: Expr.Variable receiver, Function: Expr.Literal { Value: Atom method } } invoked
                || receiver.Name != module.Name || !MatchesVariables(invoked.Arguments, input) || !IsUnaryEntryTest(test, AutoImportNames.IsPid, handle)
                || !MatchesVariables(bind.Arguments, handle) || !TryResolveOrdinaryCallTarget(bind, out _)
                    && !(bind.Function == AutoImportNames.Link && owner.ResolvesErlangBif(bind))
                || !MatchesVariables(
                    notify.Arguments,
                    handle,
                    module,
                    input,
                    context
                ) || !TryResolveOrdinaryCallTarget(notify, out _)
                || !sentinel.Equals(keep.Value) || old.Name != reason.Name
                || (constructed is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : constructed)
                    is not Expr.Tuple payload)
                return false;

            var fields = new List<Action>();
            var live = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [module.Name] = 3,
                [handle.Name] = 2,
                [data.Name] = 0,
                [context.Name] = 1
            };
            foreach (var element in payload.Items)
            {
                if (element is Expr.Variable name && live.TryGetValue(name.Name, out int slot))
                    fields.Add(() => owner.Operand(YRegisterTag, slot));
                else if (TryFoldSourceConstant(element, out var term))
                    fields.Add(() => owner.LiteralOperand(term));
                else
                    return false;
            }

            int invalid = Label();
            int tuple = Label();
            int pair = Label();
            int other = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            for (int field = 3; field <= 4; field++)
            {
                owner.EmitNonemptyList(2, failure);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    field,
                    XRegisterTag,
                    2
                );
            }

            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(1, 4);
            owner.EmitConstant(b, 1);
            owner.EmitConstant(a, 0);
            var at = EmitBranchCall(configure, location);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(2, 0);
            ClearDetailSlots(2);
            at = EmitBranchCall(prepare, at);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(method, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(4, 1);
            at = EmitPreparedApply(
                call,
                1,
                null,
                at
            );
            owner.EmitTupleArityDispatch(invalid, [(2, pair), (3, tuple)], typeFailure: other);
            Mark(tuple);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 2, 1);
            owner.EmitAtomTest(1, success.Name, invalid);
            SaveRequestField(0, 1, 0);
            owner.Op(IsPid, LabelTag, invalid);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(bind, at);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(1, 4);
            ReloadOutgoingY(2, 0);
            EmitBranchCall(notify, at);
            EmitOwnedRecordHeap(fields.Count + 1 + 3, 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var emit in fields)
                emit();

            EmitMatchPair(result.Value);
            owner.EmitFrameReturn(4);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, error.Name, invalid);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitMatchPair(rejected.Value);
            owner.EmitFrameReturn(5);
            Mark(other);
            owner.EmitAtomTest(0, sentinel.Name, invalid);
            owner.EmitFrameReturn(5);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
