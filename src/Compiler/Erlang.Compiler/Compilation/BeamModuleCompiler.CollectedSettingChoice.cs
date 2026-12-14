using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCollectedSettingChoice(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [var first, var second]
                || ReadTaggedSettingRow(first) is not
                {
                    Alias: null, Guard: { } guard, Context: var context,
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable data] },
                    Result: Expr.Sequence
                    {
                        Items: var steps and [.., Expr.Call start,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable basis, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Literal rootKey, Expr.Variable ownerInput]
                            } read
                        },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Literal probeKey, Expr.Variable subject, Expr.Literal initial] } probe,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var missing },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable resolved, Value: Expr.Case
                                        {
                                            Value: Expr.Call classify, Clauses: [
                                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom special }], Body: Expr.Call convert },
                                            { Guard: null, Patterns: [var any], Body: Expr.Variable identity }]
                                        }
                                    },
                                    Expr.Case
                                    {
                                        Value: Expr.Call create, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom success },
                                            Erlang.Pattern.Variable item]
                                            }], Body: var selected
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom error },
                                            Erlang.Pattern.Variable reason]
                                            }], Body: var rejected
                                        }]
                                    } decision]
                                }
                            }]
                        }]
                    }
                } row
                || ReadTaggedSettingRow(second) is not
                {
                    Guard: null, Alias: null, Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable otherKey, Erlang.Pattern.Variable otherData]
                    }, Result: var invalid
                } alternate
                || row.Key.Equals(alternate.Key) || success.Equals(error) || !DistinctBindings(otherKey, otherData)
                || FoldConjuncts(guard).ToArray() is not [var checkKey, var checkData]
                || !IsUnaryEntryTest(checkKey, AutoImportNames.IsList, key) || !IsUnaryEntryTest(checkData, AutoImportNames.IsList, data)
                || ReadNamedGather(steps.SkipLast(3), 1, expr => expr is Expr.Variable v && v.Name == context.Name) is not { } plan
                || plan.Length + 1 >= FirstReservedXRegister || !MatchesVariables(start.Arguments, plan.Select(step => step.Output).ToArray())
                || !MatchesVariables(create.Arguments, [.. plan.Select(step => step.Output), resolved]) || !IsWildcard(any)
                || !MatchesVariables(classify.Arguments, original) || !MatchesVariables(convert.Arguments, basis, original)
                || identity.Name != original.Name || ownerInput.Name != context.Name || subject.Name != data.Name
                || !new[] { start, read, probe, classify, convert, create }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || ReadReboxedFailure(
                    missing,
                    key,
                    data,
                    row.Key
                ) is not { } missingInfo
                || ReadReboxedFailure(
                    invalid,
                    otherKey,
                    otherData,
                    row.Key
                ) is not { } wrongInfo
                || rejected is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom failed }, Expr.Tuple
                    {
                        Items: [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom issue }, Expr.Variable reported] }, Expr.Variable detail]
                    }]
                }
                || reported.Name != resolved.Name || detail.Name != reason.Name
                || selected is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable modified, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Literal column, Expr.Literal index, Expr.Variable list,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Variable payload] }]
                        } edit
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable completed, Value: Expr.Case
                        {
                            Value: Expr.Variable branch,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal flag], Body: Expr.List positive },
                            { Guard: null, Patterns: [var fallback], Body: Expr.List negative }]
                        }
                    },
                    Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom done }, Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag },
                        Expr.Tuple { Items: [Expr.Variable returned, Expr.Variable final] }]
                        }]
                    }]
                }
                || list.Name != data.Name || payload.Name != item.Name || !TryResolveOrdinaryCallTarget(edit, out _) || !IsWildcard(fallback)
                || returned.Name != key.Name || final.Name != completed.Name)
                return false;

            Erlang.Pattern.Variable[] bound = [context, key, data, basis, original, resolved, .. plan.Select(p => p.Output)];
            if (!DistinctBindings([.. bound, item, modified, completed]) || !DistinctBindings([.. bound, reason]))
                return false;

            int count = plan.Length;
            var bindings = plan.Select((p, i) => (p.Output.Name, Slot: count - i)).ToDictionary(p => p.Name, p => p.Slot, StringComparer.Ordinal);
            if (!bindings.TryGetValue(branch.Name, out int testSlot) || testSlot <= 1
                || ReadPrefix(positive) is not { } yes || ReadPrefix(negative) is not { } no)
                return false;

            int main = Label();
            int haveInput = Label();
            int identityArm = Label();
            int join = Label();
            int complete = Label();
            int extend = Label();
            int wrap = Label();
            int fail = Label();
            int wrong = Label();
            int bad = Label();
            int keySlot = count + 1;
            int dataSlot = keySlot + 1;
            int receiver = dataSlot + 1;
            int saved = receiver + 1;
            int frame = saved + 1;
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitTagPair(
                2,
                row.Key,
                main,
                alternate.Key,
                wrong,
                failure
            );
            Mark(main);
            EmitTupleArityGuard(3, 2, failure);
            owner.EmitTuplePart(3, 0, 2);
            EmitProjectionTest(IsList, 2, failure);
            owner.EmitTuplePart(3, 1, 3);
            EmitProjectionTest(IsList, 3, failure);
            EmitFrameAllocation(4, frame);
            EmitFrameInitialization(0, keySlot);
            SaveOutgoingX(2, keySlot);
            SaveOutgoingX(3, dataSlot);
            SaveOutgoingX(1, receiver);
            SaveOutgoingX(0, saved);
            var at = location;
            for (int i = 0; i < count; i++)
            {
                if (i != 0)
                {
                    SaveOutgoingX(0, count + 1 - i);
                    ReloadOutgoingY(receiver, 1);
                }

                if (plan[i].Default is { } defaultValue)
                    owner.EmitConstant(defaultValue, 2);

                owner.EmitConstant(plan[i].Key, 0);
                at = EmitBranchCall(plan[i].Call, at);
            }

            SaveGatherAndRotate(Enumerable.Range(1, count).Reverse().ToArray());
            at = EmitBranchCall(start, at);
            ReloadOutgoingY(receiver, 1);
            ClearDetailSlots(receiver);
            owner.EmitConstant(rootKey.Value, 0);
            at = EmitBranchCall(read, at);
            SaveOutgoingX(0, receiver);
            ReloadOutgoingY(dataSlot, 1);
            owner.EmitConstant(initial.Value, 2);
            owner.EmitConstant(probeKey.Value, 0);
            at = EmitBranchCall(probe, at);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(0, absent.Name, haveInput);
            EmitOwnedRecordHeap(6, 0);
            Box(missingInfo.Reason, YRegisterTag, saved);
            Box(missingInfo.Tag);
            owner.EmitFrameReturn(frame);
            Mark(haveInput);
            ClearDetailSlots(saved);
            at = EmitBranchCall(classify, at);
            owner.EmitAtomTest(0, special.Name, identityArm);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(receiver, 0);
            ClearDetailSlots(0, receiver);
            EmitBranchCall(convert, at);
            SaveOutgoingX(0, saved);
            JumpTo(join);
            Mark(identityArm);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                saved
            );
            Mark(join);
            var moves = Enumerable.Range(0, count).Select(i => (i, count - i)).Append((count, saved)).ToList();
            owner.EmitOrderedTailMoves(
                [],
                [],
                moves,
                [1]
            );
            at = EmitBranchCall(create, at);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitTagPair(
                1,
                success,
                complete,
                error,
                fail,
                bad
            );
            Mark(complete);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTagMatchTuple(3, (AtomTag, owner.Intern(label.Name)), (XRegisterTag, 2));
            owner.EmitConstant(index.Value, 1);
            ReloadOutgoingY(dataSlot, 2);
            ClearDetailSlots(dataSlot, saved);
            owner.EmitConstant(column.Value, 0);
            EmitBranchCall(edit, at);
            owner.Op(ExactEqualTest, LabelTag, extend);
            owner.Operand(YRegisterTag, testSlot);
            owner.LiteralOperand(flag.Value);
            Prepend(yes);
            JumpTo(wrap);
            Mark(extend);
            Prepend(no);
            Mark(wrap);
            EmitOwnedRecordHeap(9, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, keySlot), (XRegisterTag, 0));
            Box(tag);
            Box(done);
            owner.EmitFrameReturn(frame);
            Mark(fail);
            EmitOwnedRecordHeap(9, 3);
            Box(issue, YRegisterTag, saved);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 2));
            Box(failed);
            owner.EmitFrameReturn(frame);
            Mark(wrong);
            EmitTupleArityGuard(3, 2, failure);
            EmitOwnedRecordHeap(9, 4);
            Box(row.Key, XRegisterTag, 3);
            Box(wrongInfo.Reason);
            Box(wrongInfo.Tag);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            static (Atom Tag, Atom Reason)? ReadReboxedFailure(
                Expr body,
                Erlang.Pattern.Variable a,
                Erlang.Pattern.Variable b,
                Atom expected
            ) =>
                body is Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom status }, Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom cause },
                    Expr.Tuple { Items: [Expr.Literal wrapper, Expr.Tuple values] }]
                    }]
                }
                    && wrapper.Value.Equals(expected) && MatchesVariables(values.Items, a, b) ? (status, cause) : null;

            (Atom Tag, int Slot)[]? ReadPrefix(Expr.List values)
            {
                if (values.Tail is not Expr.Variable rest || rest.Name != modified.Name || values.Items.Count == 0)
                    return null;

                var prefix = new List<(Atom, int)>();
                foreach (var cell in values.Items)
                {
                    if (cell is not Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, Expr.Variable variable] }
                        || !bindings.TryGetValue(variable.Name, out int slot) || slot <= 1)
                        return null;

                    prefix.Add((name, slot));
                }

                return prefix.ToArray();
            }

            void Box(Atom atom, int sourceTag = XRegisterTag, int register = 0) =>
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(atom.Name)), (sourceTag, register));

            void Prepend((Atom Tag, int Slot)[] prefix)
            {
                EmitOwnedRecordHeap(prefix.Length * (3 + ConsHeapWords), 1);
                foreach (var binding in prefix.Reverse())
                {
                    owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(binding.Tag.Name)), (YRegisterTag, binding.Slot));
                    EmitDigitCons(XRegisterTag, 1);
                }
            }
        }
    }
}
