using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Finish the head dispatch before placing a stack frame. Neither a
        // failed structural test nor an alternate guard needs a saved slot.
        private bool TryEmitConsHeadPaths(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitRecursiveSplice(function, failure),
                3 when owner.receiveScratchRegisters is null => TryEmitKeyedAppendRows(function, failure),
                4 when owner.receiveScratchRegisters is null => TryEmitKeyedAppendCase(function),
                2 => TryEmitTaggedListFold(function, failure) || TryEmitKeyReplacement(function, failure),
                _ => false
            };
        }

        private static bool ReadKeyAppend(
            Expr body,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable list,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            out Expr.Binary append
        )
        {
            if (body is Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.KeyReplace, DynamicRemote: false,
                    Arguments: [Expr.Variable searched, Expr.Literal { Value: Integer position }, Expr.Variable source,
                        Expr.Tuple
                    {
                        Items: [Expr.Variable copied, Expr.Binary
                        { Operator: ErlangOperators.Append, Left: Expr.Variable first, Right: Expr.Variable second } operation]
                    }]
                }
                && position.Value == 1 && searched.Name == key.Name && copied.Name == key.Name
                && source.Name == list.Name && first.Name == left.Name && second.Name == right.Name)
            {
                append = operation;

                return true;
            }

            append = null!;

            return false;
        }

        private static bool IsFirstKeyLookup(Expr expression, string key, string list) =>
            expression is Expr.Call
            {
                Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                Arguments: [Expr.Variable searched, Expr.Literal { Value: Integer position }, Expr.Variable source]
            } && position.Value == 1 && searched.Name == key && source.Name == list;

        private void EmitKeyResultShape(int missing, int invalid)
        {
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
        }

        private void EmitKeyAppendExit(
            Expr.Binary append,
            int keySlot,
            int listSlot,
            BeamSourceLocation at
        )
        {
            int frame = Math.Max(keySlot, listSlot) + 1;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.Operand(YRegisterTag, keySlot);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(Term.I(1), 1);
            ReloadOutgoingY(listSlot, 2);
            ReloadOutgoingY(keySlot, 0);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ListModuleNames.Module, ListModuleNames.KeyReplace, 4));
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        private bool TryEmitKeyedAppendRows(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable old] },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable added] },
                        Erlang.Pattern.Variable list],
                    Body: var body
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } },
                        Erlang.Pattern.Variable pair, Erlang.Pattern.Variable rest],
                    Body: Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }
                }]
                || key.Name != same.Name || !DistinctBindings(
                    key,
                    old,
                    added,
                    list
                )
                || !DistinctBindings(pair, rest) || pair.Name != head.Name || rest.Name != tail.Name
                || !ReadKeyAppend(
                    body,
                    key,
                    list,
                    old,
                    added,
                    out var operation
                )
                || !HasOnlyLocalCalls(function, 3, IsKeyLookupSite))
            {
                return false;
            }

            int missing = Label();
            EmitKeyResultShape(missing, failure);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(1, 0, 4);
            // keyfind uses numeric equality. The repeated head variable still
            // requires exact equality, and failure must see all three inputs.
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitKeyAppendExit(
                operation,
                0,
                1,
                location
            );
            Mark(missing);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 0);
            owner.instructions.WriteByte(Return);

            return true;

            static bool IsKeyLookupSite(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments is not [var lookup, Expr.Variable input, Expr.Variable sequence])
                {
                    return false;
                }

                return caller.Clauses.Any(row => ReferenceEquals(row.Body, call)
                    && row.Patterns.OfType<AliasPattern>().Any(alias => TryReadPatternAlias(alias, out var variable, out var shape)
                        && input.Name == variable.Name && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable field, _] }
                        && IsFirstKeyLookup(lookup, field.Name, sequence.Name)));
            }
        }

        private bool TryEmitKeyedAppendCase(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable match, var unused,
                        Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable compared, var ignored] }]
                    },
                        Erlang.Pattern.Variable previous], Body: Expr.Variable unchanged
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value, var any, Erlang.Pattern.Variable list],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable old] }], Body: var replace
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }], Tail: Expr.Variable tail }
                        }]
                    }
                }]
                || !IsEffectWildcard(unused) || !IsEffectWildcard(ignored) || !IsEffectWildcard(any)
                || !DistinctBindings(match, previous) || match.Name != compared.Name || previous.Name != unchanged.Name
                || !DistinctBindings(
                    key,
                    value,
                    list,
                    old
                )
                || same.Name != key.Name || a.Name != key.Name || b.Name != value.Name || tail.Name != list.Name
                || !IsFirstKeyLookup(lookup, key.Name, list.Name)
                || !(ReadKeyAppend(
                    replace,
                    key,
                    list,
                    value,
                    old,
                    out var append
                ) || ReadKeyAppend(
                    replace,
                    key,
                    list,
                    old,
                    value,
                    out append
                )))
            {
                return false;
            }

            int search = Label();
            int missing = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                2,
                2,
                tag,
                search
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitTupleCheck(2, 2, search);
            owner.EmitTuplePart(2, 0, 2);
            owner.Op(ExactEqualTest, LabelTag, search);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);

            Mark(search);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitConstant(Term.I(1), 1);
            var at = EmitBranchCall(lookup, location);
            EmitKeyResultShape(missing, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            int saved = append.Left is Expr.Variable first && first.Name == value.Name ? 0 : 1;
            owner.EmitTuplePart(0, 1, 1 - saved);
            ReloadOutgoingY(1, saved);
            owner.EmitSlotKills([1]);
            EmitKeyAppendExit(
                append,
                2,
                0,
                at
            );

            Mark(missing);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            owner.EmitLine(at);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitRecursiveSplice(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable rest }],
                    Guard: Expr.Call guard, Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable prefix, Right: Expr.Call append
                    } concat
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Guard: null, Body: Expr.List { Items: [Expr.Variable head], Tail: Expr.Call cons }
                },
                { Patterns: [var empty], Guard: null, Body: var result }]
                || !DistinctBindings(first, rest) || !DistinctBindings(item, tail)
                || !IsListGuard(guard, first.Name) || prefix.Name != first.Name || head.Name != item.Name
                || !IsEmptyListPattern(empty) || !TryFoldSourceConstant(result, out var nil) || nil is not Nil
                || !Recurs(append, rest) || !Recurs(cons, tail))
            {
                return false;
            }

            int single = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsList, LabelTag, single);
            owner.Operand(XRegisterTag, 1);
            var at = Recurse(append);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(concat.SourceLine, ref at);
            EmitAppendTail(1);
            Mark(single);
            Recurse(cons);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;

            bool Recurs(Expr.Call call, Erlang.Pattern.Variable input) =>
                call.Function == function.Name && MatchesVariables(call.Arguments, input) && HasOrdinaryClosedTryTarget(call);

            BeamSourceLocation Recurse(Expr.Call call)
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);

                return EmitBranchCall(call, location);
            }
        }

        private bool TryEmitTaggedListFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable last, var end], Body: Expr.Variable result
                } || IsWildcard(last) || last.Name != result.Name || !IsEmptyListPattern(end))
            {
                return false;
            }

            // Reordering is legal only for distinct literal tags. X2 holds
            // the validated pair until the last projection replaces it.
            var arms = new Dictionary<Atom, Action>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadDirectConsHead(row, 1) is not
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable argument]
                    }
                    || row.Patterns is not [Erlang.Pattern.Variable acc, Erlang.Pattern.List { Tail: Erlang.Pattern.Variable tail }]
                    || row.Body is not Expr.Call { Arguments: [Expr.Call transform, Expr.Variable next] } recur
                    || !DistinctBindings(acc, argument, tail)
                    || !MatchesVariables(transform.Arguments, argument, acc) || !BindColumnCall(ref transform)
                    || next.Name != tail.Name || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                    || arms.ContainsKey(key))
                {
                    return false;
                }

                arms.Add(
                    key,
                    () =>
                {
                    EmitFrameAllocation(4, 1);
                    SaveOutgoingX(3, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 2);
                    var at = EmitBranchCall(transform, location);
                    ReloadOutgoingY(0, 1);
                    EmitProtectedProjectionTail(recur, 1, at);
                }
                );
            }

            int empty = Label();
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitTupleCheck(2, 2, failure);
            owner.EmitTuplePart(2, 0, 4);
            owner.EmitTuplePart(2, 1, 2);
            EmitAtomContinuations(4, failure, arms);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record ProjectedKeyTail(Expr.Call Call, Term Value);

        private ProjectedKeyTail? ReadProjectedKeyTail(Expr body, string field)
        {
            if (body is not Expr.Call { Arguments: [Expr.Variable input, var constant] } call || input.Name != field
                || !HasOrdinaryClosedTryTarget(call) || !TryFoldSourceConstant(constant, out var value))
            {
                return null;
            }

            return new(call, value);
        }

        private void EmitProjectedKeyTail(ProjectedKeyTail tail)
        {
            owner.EmitConstant(tail.Value, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(tail.Call, location);
        }

        // Merge equal local tails only if they forward the same field and
        // their other argument is the same exact literal. A case over the
        // original input can reuse the tuple proof from the successful BIF.
        private (bool Shared, Action<int> Emit)? ReadKeyReplacementArm(
            Expr body,
            string input,
            string field,
            ProjectedKeyTail scalar
        )
        {
            if (body is Expr.Call
                {
                    Arguments: [Expr.Call
                    {
                        Arguments: [var index, Expr.Variable source, Expr.Variable replacement]
                    } update]
                } finish && source.Name == input && replacement.Name == field && TryFoldSourceConstant(index, out var position)
                && BindColumnCall(ref finish))
            {
                if (update.Function == AutoImportNames.Setelement && owner.ResolvesErlangBif(update))
                {
                    update = update with
                    {
                        Module = ErlangModuleNames.Module
                    };
                }
                else if (!BindColumnCall(ref update))
                {
                    return null;
                }

                return (false, _ =>
                {
                    EmitFrameAllocation(3, 0);
                    owner.EmitConstant(position, 0);
                    var at = EmitBranchCall(update, location);
                    EmitProtectedProjectionTail(finish, 0, at);
                }
                );
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Variable value, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [var skip, Erlang.Pattern.Literal expected] }],
                        Guard: null, Body: var hit
                    }, .., { Patterns: [var other], Guard: null, Body: var fallback }]
                } decision || value.Name != input || !IsWildcard(skip) || !IsWildcard(other)
                || !SameTail(hit, scalar) || ReadProjectedKeyTail(fallback, field) is not { } alternate)
            {
                return null;
            }

            foreach (var row in decision.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Literal] }], Guard: null
                    } || !IsWildcard(ignored) || !SameTail(row.Body, alternate))
                {
                    return null;
                }
            }

            return (true, shared =>
            {
                int miss = Label();
                owner.Op(TestArity, LabelTag, miss);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(1, 1, 0);
                EmitColumnComparison(0, expected.Value, miss);
                Mark(shared);
                EmitProjectedKeyTail(scalar);
                Mark(miss);
                EmitProjectedKeyTail(alternate);
            }
            );

            bool SameTail(Expr candidate, ProjectedKeyTail tail) =>
                ReadProjectedKeyTail(candidate, field) is { } arm && arm.Call.Function == tail.Call.Function
                && TermOrder.Compare(arm.Value, tail.Value, exact: true) == 0;
        }

        private bool TryEmitKeyReplacement(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable field] }],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable input],
                    Body: Expr.If
                    {
                        Clauses: [
                        { Patterns: [], Guard: var atomCheck, Body: var atomPath },
                        { Patterns: [], Guard: var tupleCheck, Body: var tuplePath },
                        {
                            Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.Call retry
                        }]
                    }
                },
                { Patterns: [var nil, Erlang.Pattern.Variable last], Guard: null, Body: Expr.Variable result }]
                || !DistinctBindings(
                    key,
                    field,
                    tail,
                    input
                ) || !IsEmptyListPattern(nil)
                || IsWildcard(last) || result.Name != last.Name
                || !IsKeyComparison(
                    atomCheck,
                    input.Name,
                    key.Name,
                    false
                )
                || !IsKeyComparison(
                    tupleCheck,
                    input.Name,
                    key.Name,
                    true
                )
                || retry.Function != function.Name || !MatchesVariables(retry.Arguments, tail, input)
                || !HasOrdinaryClosedTryTarget(retry)
                || ReadProjectedKeyTail(atomPath, field.Name) is not { } scalar
                || ReadKeyReplacementArm(
                    tuplePath,
                    input.Name,
                    field.Name,
                    scalar
                ) is not { } tuple)
            {
                return false;
            }

            int inspect = Label();
            int shared = tuple.Shared ? Label() : 0;
            int next = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitTupleCheck(2, 2, failure);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(2, 1, 2);
            owner.Op(IsAtom, LabelTag, inspect);
            owner.Operand(XRegisterTag, 1);
            owner.Op(tuple.Shared ? ExactNotEqualTest : ExactEqualTest, LabelTag, tuple.Shared ? shared : inspect);
            owner.EmitTypedRegister(1, AtomTypeBits);
            owner.Operand(XRegisterTag, 0);
            if (!tuple.Shared)
            {
                EmitProjectedKeyTail(scalar);
            }

            Mark(inspect);
            EmitTupleKeySize(1, 4, next);
            EmitFirstTupleKey(1, 4, next);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            tuple.Emit(shared);
            Mark(next);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(retry, location);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
