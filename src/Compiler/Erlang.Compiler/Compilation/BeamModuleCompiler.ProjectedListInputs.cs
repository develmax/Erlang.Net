using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedInputArm(
            Atom Name,
            Expr.Call Header,
            Expr.Call? Convert,
            Expr.Call? Recur,
            Atom? Missing
        );

        private ProjectedInputArm? ReadProjectedInputArm(FunctionDefinition function, Clause row)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns:
                    [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom name }, Erlang.Pattern.Variable expected] }],
                        Tail: var remaining
                    },
                        Erlang.Pattern.Variable input
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call header,
                        Clauses:
                        [
                        {
                            Guard: null,
                            Patterns:
                                [
                                    Erlang.Pattern.Tuple
                                {
                                    Items: [var ignored, Erlang.Pattern.Variable actual, Erlang.Pattern.Variable body, Erlang.Pattern.Variable suffix]
                                }
                                ],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Tuple { Items: [Expr.Variable tag, var value] }, Expr.Variable rest]
                            }
                        },
                        { Guard: null, Patterns: [var rejected], Body: var other }
                        ]
                    }
                } || !DistinctBindings(
                    input,
                    expected,
                    body,
                    suffix
                )
                || expected.Name != actual.Name || tag.Name != expected.Name || rest.Name != suffix.Name
                || !IsWildcard(rejected) || !HasOrdinaryClosedTryTarget(header) || !MatchesVariables(header.Arguments, input))
            {
                return null;
            }

            if (remaining is null)
            {
                return IndependentVariables(
                    [ignored],
                    input,
                    expected,
                    body,
                    suffix
                )
                    && value is Expr.Variable payload && payload.Name == body.Name
                    && other is Expr.Literal { Value: Atom missing }
                    ? new(
                        name,
                        header,
                        null,
                        null,
                        missing
                    ) : null;
            }

            return remaining is Erlang.Pattern.Variable tail && !IsWildcard(tail)
                && IndependentVariables(
                    [ignored],
                    input,
                    expected,
                    body,
                    suffix,
                    tail
                )
                && value is Expr.Call convert && HasOrdinaryClosedTryTarget(convert) && MatchesVariables(convert.Arguments, body)
                && other is Expr.Call retry && HasOrdinaryClosedTryTarget(retry)
                && retry.Function == function.Name && MatchesVariables(retry.Arguments, tail, input)
                ? new(
                    name,
                    header,
                    convert,
                    retry,
                    null
                ) : null;
        }

        private bool TryEmitProjectedListInputs(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses.Count < 4 || !CanEmitClosedTryTuple(function)
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses[0].Patterns is not [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple] }, Erlang.Pattern.Variable]
                || !function.Clauses.Any(row => row.Body is Expr.Case { Value: Expr.Call { Arguments.Count: 1 } })
                || ReadFiniteListInputs(function, 0) is not { } inputs)
            {
                return false;
            }

            // Join element types at a list boundary. A pair with a different tag can have
            // an unrelated second field, so preserve the per-tag values separately.
            var atoms = new HashSet<Atom>();
            var pairs = new Dictionary<Atom, HashSet<Term>>();
            foreach (var list in inputs)
            {
                if (list is not Cons)
                {
                    return false;
                }

                foreach (var item in Cons.Items(list))
                {
                    if (item is Atom atom)
                    {
                        atoms.Add(atom);
                    }
                    else if (item is TupleTerm { Items: [Atom tag, var payload] })
                    {
                        if (!pairs.TryGetValue(tag, out var column))
                        {
                            pairs.Add(tag, column = []);
                        }

                        column.Add(payload);
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            if (atoms.Count != 1 || pairs.Count != 2)
            {
                return false;
            }

            ProjectedInputArm? single = null;
            ProjectedInputArm? repeated = null;
            Expr.Call? direct = null;
            Atom? shortcut = null;
            Expr.Call? measure = null;
            Expr.Call? final = null;
            foreach (var row in function.Clauses)
            {
                if (row.Patterns[0] is Erlang.Pattern.List { Items.Count: 0, Tail: null } or Erlang.Pattern.Literal { Value: Nil })
                {
                    continue;
                }

                if (row.Patterns is not [Erlang.Pattern.List { Items: [var head], Tail: var tail }, Erlang.Pattern.Variable data])
                {
                    return false;
                }

                if (head is Erlang.Pattern.Literal { Value: Atom literal })
                {
                    if (!atoms.Contains(literal))
                    {
                        continue;
                    }

                    if (final is not null || row.Guard is not null || tail is not Erlang.Pattern.Variable next
                        || row.Body is not Expr.Sequence
                        {
                            Items:
                            [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable form, Erlang.Pattern.Variable id, Erlang.Pattern.Variable chunk, Erlang.Pattern.Variable rest]
                                },
                                Value: Expr.Call read
                            },
                                Expr.Call dispatch
                            ]
                        }
                        || !DistinctBindings(
                            data,
                            next,
                            form,
                            id,
                            chunk,
                            rest
                        )
                        || !HasOrdinaryClosedTryTarget(read) || !MatchesVariables(read.Arguments, data)
                        || !HasOrdinaryClosedTryTarget(dispatch) || !MatchesVariables(
                            dispatch.Arguments,
                            form,
                            id,
                            chunk,
                            next,
                            rest
                        ))
                    {
                        return false;
                    }

                    measure = read;
                    final = dispatch;
                    continue;
                }

                if (head is not Erlang.Pattern.Tuple tuple)
                {
                    return false;
                }

                if (tuple.Items.Count != 2)
                {
                    continue;
                }

                if (tuple.Items[0] is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    return false;
                }

                if (!pairs.ContainsKey(key))
                {
                    continue;
                }

                if (row.Guard is null && tuple.Items[1] is Erlang.Pattern.Variable ignored && tail is Erlang.Pattern.Variable discarded
                    && IndependentVariables([ignored, discarded], data) && !IsWildcard(data)
                    && row.Body is Expr.Call forward && HasOrdinaryClosedTryTarget(forward) && MatchesVariables(forward.Arguments, data)
                    && direct is null)
                {
                    shortcut = key;
                    direct = forward;
                }
                else if (ReadProjectedInputArm(function, row) is { } arm)
                {
                    if (arm.Recur is null && single is null && repeated is null)
                    {
                        single = arm;
                    }
                    else if (arm.Recur is not null && single is not null && repeated is null)
                    {
                        repeated = arm;
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (direct is null || shortcut is null || final is null || measure is null
                || single?.Missing is not { } absent || repeated?.Convert is not { } conversion || repeated.Recur is not { } recur
                || single.Name.Equals(shortcut) || !single.Name.Equals(repeated.Name)
                || single.Header.Function != measure.Function || repeated.Header.Function != measure.Function
                || pairs[repeated.Name].Count != 1 || pairs[repeated.Name].Single() is not Integer expected
                || !IsMeasuredPrefixDispatch(localFunctions[(measure.Function, 1)]))
            {
                return false;
            }

            int alternatives = Label();
            int missing = Label();
            int retry = Label();
            int advance = Label();
            int scalar = Label();
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(IsTuple, LabelTag, scalar);
            owner.EmitTypedRegister(2, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(2, 0, 2);
            owner.EmitAtomTest(2, shortcut.Name, alternatives);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(direct, location);

            Mark(alternatives);
            owner.Op(IsNil, LabelTag, retry);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(single.Header, location);
            owner.EmitTupleElement(1, 1);
            EmitKeyTest(missing);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleElement(2, 1);
            owner.EmitTupleElement(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(expected);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            Mark(missing);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(0);

            Mark(retry);
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(repeated.Header, location);
            owner.EmitTupleElement(1, 1);
            EmitPrimitiveStackProjection(3, 0);
            EmitKeyTest(advance);
            owner.EmitTupleElement(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(conversion, at);
            EmitOwnedRecordHeap(6, 1);
            EmitMatchPair(expected);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(advance);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(recur, 3, at);

            Mark(scalar);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(measure, location);
            for (int field = 0; field < 4; field++)
            {
                owner.EmitTupleElement(field, field + 1);
            }

            for (int register = 0; register < 3; register++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    register + 1,
                    XRegisterTag,
                    register
                );
            }

            ReloadOutgoingY(0, 3);
            EmitProtectedProjectionTail(final, 1, at);

            return true;

            void EmitKeyTest(int mismatch)
            {
                owner.Op(ExactEqualTest, LabelTag, mismatch);
                owner.EmitTypedRegister(1, IntegerTypeBits);
                owner.LiteralOperand(expected);
            }
        }
    }
}
