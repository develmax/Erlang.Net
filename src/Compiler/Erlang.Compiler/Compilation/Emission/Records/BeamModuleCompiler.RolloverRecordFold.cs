using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (string Name, int Width)? ReadRecordIdentity(Expr expression) => expression switch
        {
            Expr.RecordUpdate update => (update.Name, update.Arity),
            Expr.RecordConstruction record => (record.Definition.Name, record.Definition.Fields.Count + 1),
            _ => null
        };

        private Action<int, int>? ReadInjectedRecord(Expr.RecordConstruction record, string variable)
        {
            if (record.Wildcard is not null)
            {
                return null;
            }

            var items = RecordExpressions.Create(record).Items;
            var columns = new List<Action<int>>();
            foreach (var item in items)
            {
                if (item is Expr.Variable input && input.Name == variable)
                {
                    columns.Add(register => owner.Operand(XRegisterTag, register));
                }
                else if (TryFoldSourceConstant(item, out var literal))
                {
                    columns.Add(_ => owner.LiteralOperand(literal));
                }
                else
                {
                    return null;
                }
            }

            return (destination, register) =>
            {
                owner.EmitTupleHeader(XRegisterTag, columns.Count, destination);
                foreach (var emit in columns)
                {
                    emit(register);
                }
            };
        }

        private bool TryEmitRolloverRecordFold(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.IsInlineFailure || !CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable state, Erlang.Pattern.Variable list],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Items: [Expr.Call { Arguments: [Expr.Variable checkedRecord] } validate],
                            Tail: Expr.Variable earlier
                        }]
                    } finish
                },
                { Body: Expr.Sequence { Items: [Expr.Match { Value: var first }, _] } }, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, Erlang.Pattern.Variable old, Erlang.Pattern.Variable queue],
                    Body: Expr.Call
                    {
                        Arguments: [var context, Expr.Tuple
                        {
                            Items: [var reason, Expr.Variable rejected,
                        Expr.Variable active, Expr.Variable buffered]
                        }]
                    } fail
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(state, list) || checkedRecord.Name != state.Name || earlier.Name != list.Name
                || !BindActionCall(ref finish) || !BindActionCall(ref validate) || !BindActionCall(ref fail)
                || !DistinctBindings(bad, old, queue) || bad.Name != rejected.Name || old.Name != active.Name || queue.Name != buffered.Name
                || !TryFoldSourceConstant(context, out var argument) || !TryFoldSourceConstant(reason, out var error)
                || ReadRecordIdentity(first) is not { } shape)
            {
                return false;
            }

            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var groups = new SortedDictionary<Atom, List<(bool Guarded, Action<int> Emit)>>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.Skip(1).SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value] }],
                            Tail: Erlang.Pattern.Variable tail
                        }, var receiver, Erlang.Pattern.Variable stack],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: var change },
                            Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.Variable replacement, var retained]
                            } recurse]
                        }
                    }
                    || recurse.Function != function.Name || tail.Name != rest.Name || replacement.Name != next.Name
                    || ReadRecordIdentity(change) != shape || !edges.Add(recurse))
                {
                    return false;
                }

                var selected = ReadSelectedRecordAlias(receiver, shape.Name, shape.Width);
                var input = selected?.State ?? receiver as Erlang.Pattern.Variable;
                if (input is null || !DistinctBindings(
                    value,
                    tail,
                    stack,
                    input,
                    next
                )
                    || selected is { Item: not Erlang.Pattern.Literal { Value: Atom } })
                {
                    return false;
                }

                Action apply;
                if (change is Expr.RecordConstruction create
                    && retained is Expr.List { Items: [Expr.Variable complete], Tail: Expr.Variable previous }
                    && complete.Name == input.Name && previous.Name == stack.Name
                    && ReadInjectedRecord(create, value.Name) is { } build)
                {
                    // Retire the old accumulator before moving the fresh tuple
                    // into its register. Only the old tuple escapes in the list.
                    apply = () =>
                    {
                        EmitOwnedRecordHeap(shape.Width + 3, 5);
                        build(0, 3);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 2);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                    };
                }
                else if (change is Expr.RecordUpdate { Value: Expr.Variable source } patch && source.Name == input.Name
                    && retained is Expr.Variable same && same.Name == stack.Name && patch.Fields.Count > 0)
                {
                    var writes = new SortedDictionary<int, Term?>();
                    foreach (var field in patch.Fields)
                    {
                        Term? literal = null;
                        if (!(field.Value is Expr.Variable item && item.Name == value.Name)
                            && !TryFoldSourceConstant(field.Value, out literal))
                        {
                            return false;
                        }
                        if (!writes.TryAdd(field.Index, literal))
                        {
                            return false;
                        }
                    }

                    apply = () =>
                    {
                        EmitOwnedRecordHeap(shape.Width + 1, 5);
                        EmitOwnedRecordUpdate(
                            shape.Width,
                            XRegisterTag,
                            1,
                            1,
                            writes.Select(pair => (pair.Key, (int)XRegisterTag, 3, pair.Value)).ToArray(),
                            unique: true
                        );
                    };
                }
                else
                {
                    return false;
                }

                if (!groups.TryGetValue(key, out var group))
                {
                    groups[key] = group = [];
                }
                if (group.Count > 0 && !group[^1].Guarded)
                {
                    return false;
                }

                group.Add((selected.HasValue, miss =>
                {
                    if (selected is { Item: Erlang.Pattern.Literal { Value: Atom required } } test)
                    {
                        owner.EmitTuplePart(1, test.Field, 0);
                        owner.EmitAtomTest(0, required.Name, miss);
                    }

                    apply();
                    owner.MoveToX0(XRegisterTag, 4);
                    EmitPreparedTail(recurse, location);
                }
                ));
            }

            // A group that falls through after overwriting x0 would lose
            // the original list required by the final error branch.
            if (groups.Count < 2 || groups.Values.Any(group => group[^1].Guarded)
                || !HasFreshFoldEntries(
                    function,
                    1,
                    shape.Name,
                    shape.Width,
                    edges,
                    acceptsEntry: (_, call) => call.Arguments[1] is Expr.RecordConstruction
                ))
            {
                return false;
            }

            int empty = Label();
            int invalid = Label();
            var labels = groups.Keys.Reverse().ToDictionary(k => k, _ => Label());
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 2, invalid);
            owner.EmitTuplePart(3, 0, 5);
            owner.EmitTuplePart(3, 1, 3);
            owner.EmitMembershipSelect(5, invalid, groups.Keys.Select(k => ((Term)k, labels[k])));
            foreach (var (key, group) in groups.Reverse())
            {
                Mark(labels[key]);
                foreach (var (guarded, emit) in group)
                {
                    int miss = guarded ? Label() : invalid;
                    emit(miss);
                    if (guarded)
                    {
                        Mark(miss);
                    }
                }
            }

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(validate, location);
            EmitOwnedRecordHeap(2, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitProtectedProjectionTail(finish, 1, at);

            Mark(invalid);
            EmitOwnedRecordHeap(5, 3);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(argument, 0);
            EmitPreparedTail(fail, location);

            return true;
        }
    }
}
