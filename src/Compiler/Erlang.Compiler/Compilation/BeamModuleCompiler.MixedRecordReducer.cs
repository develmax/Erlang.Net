using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMixedRecordReducer(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                { Guard: null, Patterns: [var emptyAlias, var nil], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [var listAlias, var nilAgain], Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable original, Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable items] } reverse } result]
                    } finish
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [_, ..,
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Call
                            {
                                Function: AutoImportNames.Exit, Arguments: [
                                Expr.Tuple { Items: [var reason, Expr.Variable unexpected] }]
                            } reject
                        }]
                    } choice
                }]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(nilAgain)
                || ReadSelectedRecordAlias(emptyAlias, finish.Name, finish.Arity) is not { } first
                || first.Item is not Erlang.Pattern.Literal { Value: Atom missing } || first.State.Name != same.Name
                || ReadSelectedRecordAlias(listAlias, finish.Name, finish.Arity) is not { } second
                || second.Item is not Erlang.Pattern.Variable values || !DistinctBindings(values, second.State)
                || first.Field != second.Field || second.Field != result.Index || second.State.Name != original.Name
                || !IsListReverse(reverse) || items.Name != values.Name || !DistinctBindings(state, head, tail)
                || !IsEffectWildcard(any) || selector.Name != head.Name || unexpected.Name != head.Name
                || !owner.ResolvesErlangBif(reject) || !TryFoldSourceConstant(reason, out var error))
            {
                return false;
            }

            int width = finish.Arity;
            int column = first.Field;
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var pairs = new SortedDictionary<Atom, Action<int>?>(AtomDispatchOrder);
            var flags = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            var written = new HashSet<int>();
            var atomFields = new HashSet<int>();
            Expr.Call? pass = null;
            for (int index = 0; index < choice.Clauses.Count - 1; index++)
            {
                var branch = choice.Clauses[index];
                Erlang.Pattern.Variable? payload = null;
                Atom token;
                if (branch.Patterns is [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable item]
                    }])
                {
                    if (!DistinctBindings(
                        item,
                        state,
                        head,
                        tail
                    ))
                    {
                        return false;
                    }

                    token = key;
                    payload = item;
                    if (branch.Guard is null && branch.Body is Expr.Call identity && Edge(identity, state))
                    {
                        if (!pairs.TryAdd(token, null))
                        {
                            return false;
                        }

                        pass = identity;
                        continue;
                    }
                }
                else if (branch.Patterns is [Erlang.Pattern.Literal { Value: Atom flag }])
                {
                    token = flag;
                }
                else
                {
                    return false;
                }

                if (ReadFoldGuard(branch.Guard) is not { } guard
                    || !IsFoldField(
                        guard.Access,
                        state.Name,
                        finish.Name,
                        width
                    ) || !written.Add(guard.Access.Index))
                {
                    return false;
                }

                int field = guard.Access.Index;
                if (field == column)
                {
                    if (payload is null || !guard.Empty.Equals(missing) || ++index >= choice.Clauses.Count - 1
                        || Collector(
                            branch,
                            choice.Clauses[index],
                            token,
                            payload
                        ) is not { } collect || !pairs.TryAdd(token, collect))
                    {
                        return false;
                    }

                    continue;
                }

                if (branch.Body is not Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable source, Fields: [var change]
                            } update
                        }, Expr.Call recur]
                    }
                    || source.Name != state.Name || update.Name != finish.Name || update.Arity != width || change.Index != field
                    || !DistinctBindings(
                        head,
                        state,
                        tail,
                        next
                    ) || !Edge(recur, next))
                {
                    return false;
                }

                if (payload is null)
                {
                    if (change.Value is not Expr.Literal { Value: Atom atom } || !flags.TryAdd(token,
                        rejectLabel => SetField(
                            field,
                            guard.Empty,
                            atom,
                            recur,
                            rejectLabel
                        )))
                    {
                        return false;
                    }

                    atomFields.Add(field);
                }
                else if (next.Name == payload.Name || change.Value is not Expr.Variable replacement
                    || replacement.Name != payload.Name
                    || !pairs.TryAdd(token, rejectLabel => SetField(
                        field,
                        guard.Empty,
                        null,
                        recur,
                        rejectLabel
                    )))
                {
                    return false;
                }
            }

            if (pairs.Count < 2 || flags.Count < 2 || !written.Contains(column)
                || !HasFreshFoldEntries(
                    function,
                    0,
                    finish.Name,
                    width,
                    edges,
                    seed =>
                {
                    var fields = RecordExpressions.Create(seed).Items;

                    return fields[column] is Expr.Literal { Value: Atom empty } && missing.Equals(empty)
                        && atomFields.All(i => fields[i] is Expr.Literal { Value: Atom });
                },
                    (_, call) => call.Arguments[0] is Expr.RecordConstruction
                ))
            {
                return false;
            }

            int present = Label();
            int more = Label();
            int scalar = Label();
            int invalid = Label();
            int retain = pass is null ? invalid : Label();
            var tagged = pairs.ToDictionary(pair => pair.Key, pair => pair.Value is null ? retain : Label());
            var simple = flags.Keys.ToDictionary(key => key, _ => Label());
            owner.EmitTuplePart(0, column, 2);
            owner.EmitAtomTest(
                2,
                missing.Name,
                present,
                AtomTypeBits | ConsTypeBits
            );
            owner.EmitNilTest(XRegisterTag, 1, more);
            owner.instructions.WriteByte(Return);
            Mark(present);
            owner.EmitNilTest(XRegisterTag, 1, more);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(width + 1, 1);
            EmitOwnedRecordUpdate(
                width,
                YRegisterTag,
                0,
                0,
                [(column, XRegisterTag, 0, null)],
                unique: true,
                operandType: ConsTypeBits
            );
            owner.EmitFrameReturn(1);

            Mark(more);
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 3);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 5);
            owner.EmitMembershipSelect(4, invalid, pairs.Keys.Select(k => ((Term)k, tagged[k])));
            foreach (var (key, emit) in pairs.Reverse())
            {
                if (emit is not null)
                {
                    Mark(tagged[key]);
                    emit(invalid);
                }
            }

            if (pass is not null)
            {
                Mark(retain);
                EmitPreparedTail(pass, location);
            }

            Mark(scalar);
            owner.EmitMembershipSelect(3, invalid, flags.Keys.Select(k => ((Term)k, simple[k])));
            foreach (var (key, emit) in flags.Reverse())
            {
                Mark(simple[key]);
                emit(invalid);
            }

            Mark(invalid);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, 3);
            EmitPreparedTail(reject with
            {
                Module = ErlangModuleNames.Module
            }, location);

            return true;

            bool Edge(Expr.Call call, Erlang.Pattern.Variable next) =>
                call is { Module: null, DynamicRemote: false } && call.Function == function.Name
                && MatchesVariables(call.Arguments, next, tail) && edges.Add(call);

            void SetField(
                int field,
                Atom empty,
                Atom? atom,
                Expr.Call recur,
                int invalidLabel
            )
            {
                owner.EmitTuplePart(0, field, 2);
                owner.EmitAtomTest(
                    2,
                    empty.Name,
                    invalidLabel,
                    atom is null ? 0 : AtomTypeBits
                );
                EmitOwnedRecordHeap(width + 1, atom is null ? 6 : 2);
                EmitFoldRecordSet(
                    width,
                    0,
                    0,
                    field,
                    () =>
                {
                    if (atom is null)
                    {
                        owner.Operand(XRegisterTag, 5);
                    }
                    else
                    {
                        owner.LiteralOperand(atom);
                    }
                }
                );
                EmitPreparedTail(recur, location);
            }

            Action<int>? Collector(
                Clause initial,
                Clause following,
                Atom token,
                Erlang.Pattern.Variable item
            )
            {
                if (initial.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable singleton,
                            Value: Expr.List { Items: [Expr.RecordConstruction construct], Tail: null }
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate patch }, Expr.Call start]
                    }
                    || !DistinctBindings(
                        state,
                        head,
                        tail,
                        item,
                        singleton,
                        next
                    )
                    || !WritesList(patch, singleton) || !Edge(start, next)
                    || ReadInjectedRecord(construct, item.Name) is not { } makeHead
                    || following is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom sameKey }, Erlang.Pattern.Variable added]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable prior, Value: Expr.RecordAccess read },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable extended,
                                Value: Expr.List { Items: [Expr.RecordConstruction append], Tail: Expr.Variable old }
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate update }, Expr.Call moreItems]
                        }
                    }
                    || !token.Equals(sameKey) || !DistinctBindings(
                        state,
                        head,
                        tail,
                        added,
                        prior,
                        extended,
                        changed
                    )
                    || !IsFoldField(
                        read,
                        state.Name,
                        finish.Name,
                        width
                    ) || read.Index != column || old.Name != prior.Name
                    || !WritesList(update, extended) || !Edge(moreItems, changed)
                    || ReadInjectedRecord(append, added.Name) is not { } makeNext)
                {
                    return null;
                }

                return _ =>
                {
                    int populated = Label();
                    owner.EmitAtomTest(
                        2,
                        missing.Name,
                        populated,
                        AtomTypeBits | ConsTypeBits
                    );
                    Push(
                        construct,
                        makeHead,
                        start,
                        false
                    );
                    Mark(populated);
                    Push(
                        append,
                        makeNext,
                        moreItems,
                        true
                    );
                };
            }

            bool WritesList(Expr.RecordUpdate update, Erlang.Pattern.Variable list) =>
                update.Name == finish.Name && update.Arity == width && update.Value is Expr.Variable receiver && receiver.Name == state.Name
                && update.Fields is [{ Value: Expr.Variable replacement } set] && set.Index == column && replacement.Name == list.Name;

            void Push(
                Expr.RecordConstruction create,
                Action<int, int> build,
                Expr.Call next,
                bool populated
            )
            {
                int destination = populated ? 3 : 2;
                EmitOwnedRecordHeap(width + 1 + create.Definition.Fields.Count + 2 + 2, 6);
                build(destination, 5);
                EmitBranchCons(() => owner.Operand(XRegisterTag, destination), populated ? 2 : null, 2);
                EmitOwnedRecordUpdate(
                    width,
                    XRegisterTag,
                    0,
                    0,
                    [(column, XRegisterTag, 2, null)],
                    unique: true,
                    operandType: ConsTypeBits
                );
                EmitPreparedTail(next, location);
            }
        }
    }
}
