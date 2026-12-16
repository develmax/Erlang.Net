using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Require a closed recursive SCC with a concrete seed. The caller
        // must construct the state or pass a directly bound local result.
        private bool HasCounterRecordSeed(
            FunctionDefinition function,
            EventRecord record,
            Expr.Call advance,
            Expr.Call resume,
            int total,
            int count,
            int callback
        )
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                1,
                (caller, use) =>
            {
                if (ReferenceEquals(use, advance) || ReferenceEquals(use, resume))
                    return true;

                Expr? argument = use.Arguments[0];
                if (argument is Expr.Variable variable)
                {
                    var row = caller.Clauses.FirstOrDefault(row => row.Body is Expr.Sequence { Items: [.., Expr.Call tail] }
                        && ReferenceEquals(use, tail));
                    if (row?.Body is not Expr.Sequence block)
                        return false;

                    argument = block.Items.SkipLast(1).OfType<Expr.Match>().FirstOrDefault(match =>
                        match.Pattern is Erlang.Pattern.Variable binding && binding.Name == variable.Name)?.Value;
                }

                if (argument is not Expr.Call { Module: null, DynamicRemote: false } build
                    || !localFunctions.TryGetValue((build.Function, build.Arguments.Count), out var factory)
                    || owner.IsDeclaredNative((factory.Name, factory.Arity)) || !factory.Clauses.All(ValidInput))
                    return false;

                seeded = true;

                return true;
            }
            ) && seeded;

            bool ValidInput(Clause clause)
            {
                if (clause.Body is not Expr.Sequence { Items: [.., var returned] } sequence
                    || (returned is Expr.RecordConstruction construction ? RecordExpressions.Create(construction) : returned) is not Expr.Tuple tuple
                    || tuple.Items.Count != record.Count || tuple.Items[0] is not Expr.Literal tag || !tag.Value.Equals(record.Tag))
                    return false;

                var bound = new Dictionary<string, Expr>(StringComparer.Ordinal);
                foreach (var expression in sequence.Items.SkipLast(1))
                {
                    if (expression is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var value } && !IsWildcard(name))
                        bound[name.Name] = value;
                }

                Expr Resolve(int field) => tuple.Items[field] is Expr.Variable v && bound.TryGetValue(v.Name, out var resolved)
                    ? resolved : tuple.Items[field];

                if (Resolve(count) is not Expr.Call { Function: AutoImportNames.Length, Arguments.Count: 1 } length || !owner.ResolvesErlangBif(length)
                    || Resolve(total) is not Expr.Literal { Value: Integer })
                    return false;

                return Resolve(callback) is Expr.Fun { Clauses: [{ Patterns.Count: 1 }, ..] }
                    || Resolve(callback) is Expr.Call { Module: null, DynamicRemote: false } local
                        && localFunctions.TryGetValue((local.Function, local.Arguments.Count), out var producer)
                        && !owner.IsDeclaredNative((producer.Name, producer.Arity))
                        && producer.Clauses.All(row => row.Body is Expr.Fun { Clauses: [{ Patterns.Count: 1 }, ..] });
            }
        }

        private bool TryEmitMailboxRecordCounters(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [var pattern], Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom request },
                            Erlang.Pattern.Variable estimate, Erlang.Pattern.Variable sender]
                                }], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple
                                        {
                                            Items: [
                                    Expr.Literal { Value: Atom reply }, Expr.Variable total]
                                        }
                                    } send,
                                Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable baseRecord,
                                            Fields: [
                                            {
                                                Value: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Plus, Left: Expr.Variable prior,
                                                    Right: Expr.Variable delta
                                                } add
                                            } change]
                                        } increment]
                                    } advance]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom eventKey },
                            Erlang.Pattern.Variable job, Erlang.Pattern.Variable payload]
                                }], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                        {
                                            Arguments: [
                                    Expr.Variable mode, Expr.Variable input, Expr.Variable id, Expr.Variable data, Expr.Variable old]
                                        } merge
                                    },
                                Expr.Case
                                    {
                                        Value: Expr.Variable active, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer last }], Body: Expr.Sequence
                                            {
                                                Items: [Expr.Call { Arguments: [Expr.Variable peer] } stop, Expr.Case terminal]
                                            }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Variable remaining], Body: Expr.Sequence
                                            {
                                                Items: [
                                        Expr.If cleanup, Expr.Match { Pattern: Erlang.Pattern.Variable replacement, Value: Expr.Case take },
                                        Expr.Match
                                                {
                                                    Pattern: Erlang.Pattern.Variable fresh, Value: Expr.RecordUpdate
                                                    {
                                                        Value: Expr.Variable state, Fields.Count: 3
                                                    } finish
                                                }, Expr.Call { Module: null, DynamicRemote: false } resume]
                                            }
                                        }]
                                    }]
                                }
                            }]
                        }
                    }]
                || ReadEventRecord(pattern) is not { Alias: { } alias } record || baseRecord.Name != alias.Name || state.Name != alias.Name
                || request.Equals(eventKey) || sender.Name != target.Name || estimate.Name != delta.Name || prior.Name != total.Name
                || increment.Name != record.Tag.Name || increment.Arity != record.Count || finish.Name != record.Tag.Name || finish.Arity != record.Count
                || id.Name != job.Name || data.Name != payload.Name || advance.Function != function.Name || resume.Function != function.Name
                || !MatchesVariables(resume.Arguments, fresh))
                return false;

            if (terminal is not
                {
                    Value: Expr.Variable group, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] } },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable unused], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.If
                            {
                                Clauses: [{ Guard: { } test, Body: Expr.Literal },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.Call { Arguments: [Expr.Variable table] } dispose
                                }]
                            }, Expr.Variable returned]
                        }
                    }]
                }
                || mode.Name != group.Name || a.Name != result.Name || b.Name != total.Name || returned.Name != result.Name
                || cleanup.Clauses is not [{ Guard: { } guard, Body: Expr.Literal },
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable store, Expr.Call
                            {
                                Arguments: [Expr.Variable selected, Expr.Variable original]
                            } lookup]
                        } delete
                    } assertion
                }]
                || selected.Name != mode.Name || original.Name != job.Name || store.Name != table.Name
                || take is not
                {
                    Value: Expr.Variable pending, Clauses: [
                    { Guard: null, Patterns: [var nil], Body: var empty },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                        Body: Expr.Sequence { Items: [Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable item] } invoke, Expr.Variable rest] }
                    }]
                }
                || item.Name != head.Name || rest.Name != tail.Name || !IsNilExpression(empty) || !IsEmptyListPattern(nil))
                return false;

            var names = record.Fields.Keys.Append(alias.Name).ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(new(names), estimate, sender) || !BindOnce(
                names,
                job,
                payload,
                result
            )
                || !IsWildcard(unused) && names.Contains(unused.Name) || !BindOnce(
                    names,
                    remaining,
                    replacement,
                    fresh,
                    head,
                    tail
                )
                || !new[] { merge, advance, stop, dispose, lookup, delete, resume }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            var skipDispose = new List<Atom>();
            var skipDelete = new List<Atom>();
            if (!ReadAtomGuardKeys(test, table.Name, skipDispose) || skipDispose.Count != 1
                || !ReadAtomGuardKeys(guard, table.Name, skipDelete) || skipDelete.Count != 1
                || !record.Fields.TryGetValue(total.Name, out int accumulator) || !record.Fields.TryGetValue(mode.Name, out int operation)
                || !record.Fields.TryGetValue(input.Name, out int argument) || !record.Fields.TryGetValue(old.Name, out int priorResult)
                || !record.Fields.TryGetValue(active.Name, out int counter) || !record.Fields.TryGetValue(peer.Name, out int actor)
                || !record.Fields.TryGetValue(table.Name, out int resource) || !record.Fields.TryGetValue(pending.Name, out int outstanding)
                || !record.Fields.TryGetValue(callback.Name, out int worker) || change.Index != accumulator
                || new[] { accumulator, operation, argument, priorResult, counter, actor, resource, outstanding, worker }.Distinct().Count() != 9
                || finish.Fields.OrderBy(field => field.Index).ToArray() is not [
                { Value: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer step } } subtract } first,
                { Value: Expr.Variable combined } second, { Value: Expr.Variable queue } third]
                || first.Index != counter || second.Index != priorResult || third.Index != outstanding || current.Name != remaining.Name
                || combined.Name != result.Name || queue.Name != replacement.Name
                || !HasCounterRecordSeed(
                    function,
                    record,
                    advance,
                    resume,
                    accumulator,
                    counter,
                    worker
                ))
                return false;

            int scan = Label();
            int requestPath = Label();
            int completionPath = Label();
            int disposePath = Label();
            int done = Label();
            int continuePath = Label();
            int launch = Label();
            int vacant = Label();
            int join = Label();
            int skip = Label();
            int wait = Label();
            int invalid = Label();
            int mismatch = Label();
            EmitFrameAllocation(1, 7);
            EmitFrameInitialization(0, 5);
            SaveOutgoingX(0, 6);
            SaveRequestField(0, accumulator, 5);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 3, skip);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            EmitTagPair(
                1,
                request,
                requestPath,
                eventKey,
                completionPath,
                skip
            );
            Mark(requestPath);
            EmitOwnedRecordHeap(3, 3);
            SaveOutgoingX(2, 4);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(reply.Name)), (YRegisterTag, 5));
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 0);
            owner.EmitTypedRegister(5, NumberTypeBits, registerTag: YRegisterTag);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(record.Count + 1, 1);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                6,
                0,
                [(accumulator, XRegisterTag, 0, null)],
                operandType: NumberTypeBits
            );
            EmitProtectedProjectionTail(advance, 7, at);
            Mark(completionPath);
            SaveOutgoingX(2, 4);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            owner.instructions.WriteByte(RemoveMessage);
            SaveField(operation, 3);
            owner.EmitTuplePart(
                6,
                priorResult,
                4,
                YRegisterTag
            );
            owner.EmitTuplePart(
                6,
                argument,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(merge, location);
            SaveField(counter, 2);
            SaveField(resource, 1);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, continuePath);
            owner.EmitTypedRegister(2, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(last);
            owner.EmitTuplePart(
                6,
                actor,
                0,
                YRegisterTag
            );
            ClearDetailSlots(2, 4, 6);
            var previous = EmitBranchCall(stop, at);
            owner.Op(ExactEqualTest, LabelTag, disposePath);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(key.Value);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (YRegisterTag, 5));
            owner.EmitFrameReturn(7);
            Mark(disposePath);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(skipDispose[0]);
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1, 3, 5);
            EmitBranchCall(dispose, previous);
            Mark(done);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(7);
            Mark(continuePath);
            owner.Op(ExactNotEqualTest, LabelTag, launch);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(skipDelete[0]);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(3, 0);
            ClearDetailSlots(3, 4, 5);
            at = EmitBranchCall(lookup, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            at = EmitBranchCall(delete, at);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            Mark(launch);
            owner.EmitTuplePart(
                6,
                outstanding,
                0,
                YRegisterTag
            );
            owner.EmitNonemptyList(0, vacant);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                5
            );
            owner.EmitTuplePart(
                6,
                worker,
                1,
                YRegisterTag
            );
            owner.EmitArithmeticLine(invoke.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(1, FunTypeBits);
            ReloadOutgoingY(5, 0);
            owner.Op(Jump, LabelTag, join);
            Mark(vacant);
            EmitProjectionTest(IsNil, 0, invalid);
            Mark(join);
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 1);
            owner.EmitTypedRegister(2, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(record.Count + 1, 2);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, record.Count);
            owner.EmitTypedRegister(6, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, finish.Fields.Count * 2);
            owner.Operand(BeamWire.UnsignedTag, counter + 1);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.Operand(BeamWire.UnsignedTag, priorResult + 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, outstanding + 1);
            owner.Operand(XRegisterTag, 0);
            EmitProtectedProjectionTail(resume, 7, at);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(take));
            EmitBinaryDetailBadMatch(mismatch, assertion, delete);

            return true;

            void SaveField(int field, int slot)
            {
                owner.Op(GetTupleElement, YRegisterTag, 6);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, slot);
            }
        }
    }
}
