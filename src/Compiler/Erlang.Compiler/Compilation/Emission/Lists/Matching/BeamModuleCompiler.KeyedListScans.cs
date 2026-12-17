using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsTupleKeySize(Expr? guard, string input)
        {
            var size = guard switch
            {
                Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Call call, Right: Expr.Literal { Value: Integer value } } when value.Value.IsOne => call,
                Expr.Binary { Operator: ErlangOperators.LessOrEqual, Right: Expr.Call call, Left: Expr.Literal { Value: Integer value } } when value.Value.IsOne => call,
                _ => null
            };

            return size is not null && IsTypeCheck(size, AutoImportNames.TupleSize, input);
        }

        private bool IsFirstTupleKey(Expr expression, string input) =>
            expression is Expr.Call
            {
                Function: AutoImportNames.Element, DynamicRemote: false,
                Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable tuple]
            } call && position.Value.IsOne && tuple.Name == input && owner.ResolvesErlangBif(call);

        private bool IsKeyComparison(
            Expr? guard,
            string input,
            string key,
            bool tuple
        )
        {
            if (guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: var check,
                    Right: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: var value, Right: Expr.Variable compared }
                } || compared.Name != key)
            {
                return false;
            }

            return tuple
                ? IsTupleKeySize(check, input) && IsFirstTupleKey(value, input)
                : check is Expr.Call atom && IsTypeCheck(atom, AutoImportNames.IsAtom, input)
                    && value is Expr.Variable same && same.Name == input;
        }

        // Keep both failure edges. A successful size BIF proves a tuple,
        // while the lower bound also proves the first projection is valid.
        private void EmitTupleKeySize(int input, int scratch, int failure)
        {
            owner.Op(BifOne, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.TupleSize, 1));
            owner.Operand(XRegisterTag, input);
            owner.Operand(XRegisterTag, scratch);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(
                scratch,
                IntegerTypeBits,
                0,
                SourceBifReturnParameters.MaximumTupleArity
            );
            owner.Operand(BeamWire.IntegerTag, 1);
        }

        private void EmitFirstTupleKey(int input, int destination, int failure)
        {
            owner.Op(BifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
            owner.Operand(BeamWire.IntegerTag, 1);
            owner.EmitTypedRegister(input, TupleTypeBits);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitKeyedListScan(FunctionDefinition function, int failure)
        {
            if (function.Arity is not (2 or 3) || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }, ..] parameters,
                    Body: Expr.If
                    {
                        Clauses: [
                        { Guard: var atomGuard, Body: var onAtom },
                        { Guard: var tupleGuard, Body: var onTuple },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var fallback }
                        ]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable unused, var nil, ..] terminal, Body: var end }
                ] || !IsEmptyListPattern(nil) || !DistinctBindings(key, item, tail)
                || !IndependentVariables(
                    parameters.Skip(2),
                    key,
                    item,
                    tail
                )
                || !IndependentVariables(terminal.Skip(2), unused)
                || !IsKeyComparison(
                    atomGuard,
                    item.Name,
                    key.Name,
                    false
                )
                || !IsKeyComparison(
                    tupleGuard,
                    item.Name,
                    key.Name,
                    true
                )
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int head = function.Arity;
            var suffix = parameters.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            bool hasDefault = suffix.Length != 0;
            Term last = Nil.Value;
            if (hasDefault
                ? IsWildcard(suffix[0]) || terminal[2] is not Erlang.Pattern.Variable saved || IsWildcard(saved)
                    || end is not Expr.Variable returned || returned.Name != saved.Name
                : !TryFoldSourceConstant(end, out last))
            {
                return false;
            }

            // Classify continuations before reserving labels or emitting
            // anything. Only equal terminal paths may share an exit.
            int retry = 0;
            int final = 0;
            bool needsFinal = false;
            bool share = IsBackEdge(onAtom) && IsBackEdge(onTuple)
                || onAtom is Expr.Literal a && onTuple is Expr.Literal b && a.Value.Equals(b.Value);
            Action? miss = ReadAction(fallback);
            Action? atom = ReadAction(onAtom);
            Action? tuple = ReadAction(onTuple);
            if (miss is null || atom is null || tuple is null)
            {
                return false;
            }

            int check = Label();
            int common = share ? Label() : 0;
            retry = Label();
            int empty = Label();
            final = needsFinal ? Label() : 0;
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                head,
                XRegisterTag,
                1
            );
            EmitProjectionTest(IsAtom, head, check);
            owner.Op(share ? ExactNotEqualTest : ExactEqualTest, LabelTag, share ? common : check);
            owner.EmitTypedRegister(head, AtomTypeBits);
            owner.Operand(XRegisterTag, 0);
            if (!share)
            {
                atom();
            }

            Mark(check);
            int projected = onTuple is Expr.Literal && IsBackEdge(fallback) ? head : head + 1;
            EmitTupleKeySize(head, head + 1, retry);
            EmitFirstTupleKey(head, projected, retry);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, projected);
            owner.Operand(XRegisterTag, 0);
            if (share)
            {
                Mark(common);
            }

            tuple();
            Mark(retry);
            miss();
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            if (needsFinal)
            {
                Mark(final);
            }
            if (hasDefault)
            {
                owner.MoveToX0(XRegisterTag, 2);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitLiteralReturn(last);
            }

            return true;

            bool IsBackEdge(Expr expr) =>
                expr is Expr.Call { Module: null, DynamicRemote: false } next && next.Function == function.Name
                    && MatchesVariables(next.Arguments, [key, tail, .. suffix]);

            bool ReturnsDefault(Expr expr) => hasDefault
                ? expr is Expr.Variable arg && arg.Name == suffix[0].Name
                : TryFoldSourceConstant(expr, out var value) && value.Equals(last);

            bool IsFresh(Erlang.Pattern.Variable v) => !IsWildcard(v) && IndependentVariables(
                suffix,
                key,
                item,
                tail,
                v
            );

            Action? ReadAction(Expr expr)
            {
                if (IsBackEdge(expr))
                {
                    return () => EmitTailLocal(entry, head, null);
                }
                if (expr is Expr.Literal constant)
                {
                    return () => owner.EmitLiteralReturn(constant.Value);
                }
                if (expr is Expr.Variable direct && direct.Name == item.Name)
                {
                    return () =>
                    {
                        owner.MoveToX0(XRegisterTag, head);
                        owner.instructions.WriteByte(Return);
                    };
                }
                if (expr is Expr.Tuple { Items: [Expr.Variable first, Expr.Literal second] } && first.Name == key.Name)
                {
                    return () =>
                    {
                        EmitOwnedRecordHeap(3, 1);
                        Pair(second.Value, false);
                        owner.instructions.WriteByte(Return);
                    };
                }
                if (expr is Expr.List { Items: [var value], Tail: Expr.Call call } && IsBackEdge(call))
                {
                    return value switch
                    {
                        Expr.Literal literal => () => Prepend(call, literal.Value, null),
                        Expr.Variable v when v.Name == item.Name => () => Prepend(call, null, head),
                        Expr.Tuple { Items: [Expr.Variable k, Expr.Literal tag] } when k.Name == key.Name => () => Prepend(call, tag.Value, 0),
                        _ => null
                    };
                }
                if (!ReferenceEquals(expr, onTuple) || expr is not Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [.., { Guard: null, Patterns: [var other], Body: var bad }]
                    } decision || source.Name != item.Name || !IsEffectWildcard(other)
                    || decision.Clauses.Count is not (2 or 3)
                    || decision.Clauses[^2] is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var skip, var field] }], Body: var result }
                    || !IsEffectWildcard(skip))
                {
                    return null;
                }

                if (decision.Clauses.Count == 2 && ReturnsDefault(bad))
                {
                    Term? compare = null;
                    if (!hasDefault && field is Erlang.Pattern.Literal expected && last is Atom { Name: ErlangBooleanAtoms.False }
                        && result is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } })
                    {
                        compare = expected.Value;
                    }
                    else if (field is not Erlang.Pattern.Variable part || !IsFresh(part) || result is not Expr.Variable actual || actual.Name != part.Name)
                    {
                        return null;
                    }

                    needsFinal = true;

                    return () =>
                    {
                        TestPair(final);
                        owner.EmitTuplePart(head, 1, 0);
                        if (compare is not null)
                        {
                            owner.Op(BifTwo, LabelTag, 0);
                            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                            owner.Operand(XRegisterTag, 0);
                            owner.LiteralOperand(compare);
                            owner.Operand(XRegisterTag, 0);
                        }

                        owner.instructions.WriteByte(Return);
                    };
                }

                if (!IsBackEdge(bad) || !IsBackEdge(fallback) || field is not Erlang.Pattern.Variable payload || !IsFresh(payload)
                    || result is not Expr.List { Items: [Expr.Variable selected], Tail: Expr.Call next }
                    || selected.Name != payload.Name || !IsBackEdge(next))
                {
                    return null;
                }
                if (decision.Clauses.Count == 2)
                {
                    return () =>
                    {
                        TestPair(retry);
                        Prepend(
                            next,
                            null,
                            head,
                            true
                        );
                    };
                }
                if (decision.Clauses[0] is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable values] }], Guard: Expr.Call list,
                        Body: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable left, Right: Expr.Call continued }
                    } || !IsEffectWildcard(ignored) || !IsFresh(values) || !IsTypeCheck(list, AutoImportNames.IsList, values.Name)
                    || left.Name != values.Name || !IsBackEdge(continued))
                {
                    return null;
                }

                return () =>
                {
                    int single = Label();
                    TestPair(retry);
                    owner.EmitTuplePart(head, 1, head);
                    EmitProjectionTest(IsList, head, single);
                    EmitFrameAllocation(head + 1, 1);
                    SaveOutgoingX(head, 0);
                    EmitBranchCall(continued, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    Mark(single);
                    Prepend(next, null, head);
                };
            }

            void TestPair(int fail)
            {
                owner.Op(TestArity, LabelTag, fail);
                owner.Operand(XRegisterTag, head);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            void Pair(Term value, bool saved)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, saved ? 1 : 0);
                owner.Operand(saved ? YRegisterTag : XRegisterTag, 0);
                owner.LiteralOperand(value);
            }

            void Prepend(
                Expr.Call call,
                Term? literal,
                int? preserve,
                bool project = false
            )
            {
                int slots = preserve.HasValue ? 1 : 0;
                EmitFrameAllocation(preserve == head ? head + 1 : head, slots);
                if (preserve is int register)
                {
                    SaveOutgoingX(register, 0);
                }

                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(preserve == 0 ? ConsHeapWords + 3 : ConsHeapWords, 1);
                if (preserve == 0)
                {
                    Pair(literal!, true);
                }
                if (project)
                {
                    owner.EmitTuplePart(
                        0,
                        1,
                        1,
                        YRegisterTag
                    );
                }

                EmitBranchCons(
                    () =>
                {
                    if (project || preserve == 0)
                    {
                        owner.Operand(XRegisterTag, 1);
                    }
                    else if (preserve.HasValue)
                    {
                        owner.Operand(YRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(literal!);
                    }
                },
                    0,
                    0
                );
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
