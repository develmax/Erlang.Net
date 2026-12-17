using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRotatingStateRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count < 4)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            var atoms = new SortedDictionary<Atom, Action>(AtomDispatchOrder);
            var returns = new Dictionary<Atom, Atom>();
            var tuples = new SortedDictionary<int, (Atom Tag, Action Emit)>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var selector, Erlang.Pattern.Variable sender, var state] })
                {
                    return false;
                }

                if (selector is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    continue;
                }

                if (state is Erlang.Pattern.Variable saved && DistinctBindings(saved, sender)
                    && row.Body is Expr.Tuple result && result.Items.All(item => item is Expr.Literal
                        || item is Expr.Variable variable && variable.Name == saved.Name))
                {
                    if (!atoms.TryAdd(
                        key,
                        () =>
                    {
                        EmitOwnedRecordHeap(result.Items.Count + 1, 3);
                        owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
                        foreach (var value in result.Items)
                        {
                            if (value is Expr.Literal literal)
                            {
                                owner.LiteralOperand(literal.Value);
                            }
                            else
                            {
                                owner.Operand(XRegisterTag, 2);
                            }
                        }

                        owner.instructions.WriteByte(Return);
                    }
                    ))
                    {
                        return false;
                    }
                }
                else if (ReadRotatingPair(row, failure) is { } plan && atoms.TryAdd(key, plan.Emit))
                {
                    returns.Add(key, plan.ReturnTag);
                }
                else
                {
                    return false;
                }
            }

            if (atoms.Count < 2 || returns.Count == 0)
            {
                return false;
            }

            foreach (var row in function.Clauses)
            {
                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom })
                {
                    continue;
                }

                if (row.Patterns is not [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] } tuple,
                        Erlang.Pattern.Variable sender, Erlang.Pattern.Variable state
                    ] || !IndependentVariables(tuple.Items.Skip(1), sender, state) || tuple.Items.Count >= FirstReservedXRegister)
                {
                    return false;
                }

                var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings([sender, state, .. fields]))
                {
                    return false;
                }

                var emit = row.Body switch
                {
                    Expr.Sequence sequence => ReadPreservedRequest(
                        function,
                        row,
                        fields,
                        sequence,
                        returns
                    ),
                    Expr.Case choice when fields.Length == 1 => ReadGuardedStateAppend(choice, fields[0], state),
                    _ => null
                };
                if (emit is null || !tuples.TryAdd(tuple.Items.Count, (tag, emit)))
                {
                    return false;
                }
            }

            if (tuples.Count < 2)
            {
                return false;
            }

            int alternative = Label();
            var columns = tuples.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            owner.EmitTupleArityDispatch(failure, columns.Reverse().Select(row => (row.Key, row.Label)).ToArray(), typeFailure: alternative);
            foreach (var (_, action, block) in columns)
            {
                Mark(block);
                owner.EmitTuplePart(0, 0, 3);
                owner.EmitAtomTest(3, action.Tag.Name, failure);
                action.Emit();
            }

            Mark(alternative);
            var branches = atoms.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            EmitAtomMatrixSelection(0, failure, branches.Reverse().Select(row => (row.Key, row.Label)));
            foreach (var (_, action, block) in branches)
            {
                Mark(block);
                action();
            }

            return true;
        }

        private (Atom ReturnTag, Action Emit)? ReadRotatingPair(Clause row, int failure)
        {
            if (row is not
                {
                    Patterns: [_, Erlang.Pattern.Variable unused, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable count, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Literal { Value: Atom reply }, Expr.Variable returned,
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable tail,
                            Right: Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [
                                Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                        Left: Expr.Variable original, Right: Expr.Literal { Value: Integer step }
                                    } update,
                                Expr.Variable preserved
                            ]
                                }], Tail: null
                            }
                        } append
                    ]
                    }
                } || !DistinctBindings(
                    unused,
                    count,
                    value,
                    rest
                ) || original.Name != count.Name
                || returned.Name != value.Name || preserved.Name != value.Name || tail.Name != rest.Name)
            {
                return null;
            }

            return (reply, () =>
            {
                owner.EmitNonemptyList(2, failure);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    4
                );
                EmitTupleArityGuard(3, 2, failure);
                owner.EmitTuplePart(3, 0, 0);
                var at = location;
                owner.EmitArithmeticLine(update.SourceLine, ref at);
                EmitCheckedArithmetic(update.Operator, 5);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(step);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(5, 1, 3 + ConsHeapWords);
                EmitRangeProjection(3, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                owner.MoveToX0(XRegisterTag, 4);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                EmitStateReply(
                    reply,
                    1,
                    4,
                    updated: true
                );
            }
            );
        }

        private Action? ReadPreservedRequest(
            FunctionDefinition function,
            Clause row,
            Erlang.Pattern.Variable[] fields,
            Expr.Sequence sequence,
            IReadOnlyDictionary<Atom, Atom> returns
        )
        {
            if (row.Patterns is not [_, Erlang.Pattern.Variable sender, Erlang.Pattern.Variable state]
                || sequence.Items is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable result, Erlang.Pattern.Variable updated
                        ]
                    },
                    Value: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Literal { Value: Atom selector }, Expr.Variable original, Expr.Variable prior]
                    } direct
                },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable binding,
                    Value: Expr.Call
                    {
                        Arguments: [
                            Expr.Variable source, Expr.Literal target, Expr.Literal method, Expr.List { Tail: null } list
                        ]
                    } invoke
                },
                    Expr.Tuple { Items: [Expr.Literal status, Expr.Variable payload, Expr.Variable current] }
                ] || fields.Length < 2 || !DistinctBindings([sender, state, result, updated, binding, .. fields])
                || direct.Function != function.Name || !returns.TryGetValue(selector, out var proven) || !proven.Equals(expected)
                || original.Name != sender.Name || prior.Name != state.Name || source.Name != result.Name
                || !MatchesVariables(list.Items, fields) || payload.Name != binding.Name || current.Name != updated.Name
                || !TryResolveOrdinaryCallTarget(invoke, out var module))
            {
                return null;
            }

            return () =>
            {
                // The unique selector returns the checked triple on every normal exit.
                // Delay projection of the retained state until after the second call.
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(0, 0);
                owner.EmitConstant(selector, 0);
                var at = EmitBranchCall(direct, location);
                EmitOwnedRecordHeap(fields.Length * ConsHeapWords, 1);
                for (int i = 1; i <= fields.Length; i++)
                {
                    EmitSavedRecordField(0, i, i);
                }

                int? tail = null;
                for (int i = fields.Length; i > 0; i--)
                {
                    int destination = i == 1 ? 3 : i;
                    EmitBranchCons(() => owner.Operand(XRegisterTag, i), tail, destination);
                    tail = destination;
                }

                owner.EmitTuplePart(0, 1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitOrderedTailMoves([(0, 1)], [(1, target.Value), (2, method.Value)]);
                EmitBranchCall(invoke with { Module = module }, at);
                EmitOwnedRecordHeap(4, 1);
                EmitSavedRecordField(0, 2, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(status.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(1);
            };
        }

        private EntryCall? ReadSavedLeadingEffect(Expr expression, Erlang.Pattern.Variable item)
        {
            if (expression is not Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable input, ..] } call
                || input.Name != item.Name)
            {
                return null;
            }

            if (!TryResolveOrdinaryCallTarget(call, out var target))
            {
                if (call.Function != AutoImportNames.MonitorNode || call.Arguments.Count != 2 || !owner.ResolvesErlangBif(call))
                {
                    return null;
                }

                target = ErlangModuleNames.Module;
            }

            var constants = new List<(int Destination, Term Value)>();
            foreach (var argument in call.Arguments.Skip(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(argument, out var constant))
                {
                    return null;
                }

                constants.Add((constants.Count + 1, constant));
            }

            return new EntryCall(
                call,
                target,
                [],
                constants,
                [(0, 0)]
            );
        }

        private Action? ReadGuardedStateAppend(Expr.Case choice, Erlang.Pattern.Variable item, Erlang.Pattern.Variable state)
        {
            if (choice.Value is not Expr.Call
                {
                    Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.KeyMember,
                    Arguments: [Expr.Variable key, Expr.Literal position, Expr.Variable source]
                } probe || key.Name != item.Name || source.Name != state.Name || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Tuple { Items: [Expr.Literal label, Expr.Literal present, Expr.Variable prior] }
                || prior.Name != state.Name || no is not Expr.Sequence
                {
                    Items: [
                    _, .., Expr.Tuple
                    {
                        Items: [
                        Expr.Literal status, Expr.Literal missing,
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable original,
                            Right: Expr.List { Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal initial, Expr.Variable added] }] }
                        } append
                    ]
                    }
                ]
                } sequence || original.Name != state.Name || added.Name != item.Name)
            {
                return null;
            }

            var effects = new List<EntryCall>();
            foreach (var expression in sequence.Items.SkipLast(1))
            {
                if (ReadSavedLeadingEffect(expression, item) is not { } effect)
                {
                    return null;
                }

                effects.Add(effect);
            }

            return () =>
            {
                int add = Label();
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 1);
                EmitRangeProjection(0, 1, 0);
                owner.EmitConstant(position.Value, 1);
                ReloadOutgoingY(0, 0);
                var at = EmitBranchCall(probe, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, add);
                Reply(
                    label.Value,
                    present.Value,
                    YRegisterTag,
                    1,
                    2
                );
                Mark(add);
                foreach (var effect in effects)
                {
                    owner.EmitOrderedTailMoves(effect.Moves, effect.Constants, effect.SavedInputs);
                    at = EmitBranchCall(effect.Call with { Module = effect.Module }, at);
                }

                EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(initial.Value);
                owner.Operand(YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(2, 0);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                Reply(
                    status.Value,
                    missing.Value,
                    XRegisterTag,
                    0,
                    0
                );
            };

            void Reply(
                Term tag,
                Term result,
                int sourceTag,
                int register,
                int frame
            )
            {
                EmitOwnedRecordHeap(4, sourceTag == YRegisterTag ? 0 : 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(result);
                owner.Operand(sourceTag, register);
                owner.EmitFrameReturn(frame);
            }
        }
    }
}
