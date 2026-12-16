using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasAccumulatedNumber(FunctionDefinition function, int input)
        {
            if (owner.HasNumericEntryFact((function.Name, function.Arity), input))
            {
                return true;
            }

            var reached = new HashSet<(string, int, int)>();
            bool seeded = false;

            return Prove(function, input) && seeded;

            bool Prove(FunctionDefinition current, int column)
            {
                if (!reached.Add((current.Name, current.Arity, column)))
                {
                    return true;
                }

                return CanEmitClosedTryTuple(current) && HasOnlyLocalCalls(
                    current,
                    current.Arity,
                    (caller, call) =>
                {
                    switch (call.Arguments[column])
                    {
                        case Expr.Literal { Value: Integer or FloatTerm }:
                        case Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply }:
                            // An arithmetic expression reaches the call only
                            // on success, at which point its value is numeric.
                            seeded = true;

                            return true;
                        case Expr.Variable value:
                            var row = caller.Clauses.FirstOrDefault(arm => HasUnshadowedInvocation(arm, call));
                            if (row is null)
                            {
                                return false;
                            }

                            int source = Array.FindIndex(row.Patterns.ToArray(), pattern =>
                                pattern is Erlang.Pattern.Variable v && v.Name == value.Name && !IsWildcard(v));

                            return source >= 0 && Prove(caller, source);
                        default:
                            return false;
                    }
                }
                );
            }
        }

        private bool TryEmitAccumulatedRecordBranches(FunctionDefinition function)
        {
            if (function.Arity != 3 || ReadDominatedRecordCase(function) is not { } state
                || state.Choice is not
                {
                    Value: Expr.Call
                    {
                        Arguments: [
                            Expr.Variable a, Expr.Variable parameter, Expr.Variable b,
                            Expr.Call { Arguments: [Expr.Variable c, Expr.Variable d] } prepare
                        ]
                    } read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom end }],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable selector,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom single }],
                                Body: Expr.Tuple { Items: [Expr.Variable initial, Expr.Literal finish] }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable skipped], Body: Expr.Call forward }
                                ]
                        }
                    },
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, var empty, Erlang.Pattern.Variable change] }]
                    } retry,
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable second, Erlang.Pattern.Variable items, Erlang.Pattern.Variable amount] }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Binary check, Right: Expr.Literal { Value: Integer key }
                        },
                        Body: Expr.Tuple { Items: [var accepted, Expr.Variable selected] }
                    },
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable third, Erlang.Pattern.Variable row, Erlang.Pattern.Variable increment] }]
                    } emit,
                    { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable returned }
                    ]
                }
                || !state.Record.Fields.TryGetValue(a.Name, out int leading) || !state.Record.Fields.TryGetValue(b.Name, out int trailing)
                || !state.Record.Fields.TryGetValue(c.Name, out int left) || !state.Record.Fields.TryGetValue(d.Name, out int right)
                || !state.Record.Fields.TryGetValue(selector.Name, out int mode) || parameter.Name != state.Inputs[1].Name
                || initial.Name != state.Inputs[0].Name || state.Bound.Contains(skipped.Name)
                || !MatchesVariables(forward.Arguments, state.Inputs)
                || !TryResolveOrdinaryCallTarget(forward, out var fm) || !TryResolveOrdinaryCallTarget(prepare, out var pm)
                || !TryResolveOrdinaryCallTarget(read, out var rm)
                || !IsEmptyListPattern(empty) || !Fresh(first, change) || !Fresh(second, items, amount) || !Fresh(third, row, increment)
                || !Fresh(fallback) || returned.Name != fallback.Name
                || SkipIgnoredLiterals(retry.Body) is not Expr.Call { Arguments: [var repeat, Expr.Variable saved, Expr.Binary sum] } next
                || !TryResolveOrdinaryCallTarget(next, out var nm) || saved.Name != state.Inputs[1].Name
                || SkipIgnoredLiterals(emit.Body) is not Expr.Tuple { Items: [var complete, Expr.Variable result, Expr.Binary total] }
                || result.Name != row.Name || selected.Name != items.Name || !IsSum(check, amount) || !IsSum(sum, change)
                || !IsSum(total, increment) || Field(repeat, first) is not int retryIndex
                || Field(accepted, second) is not int successIndex || Field(complete, third) is not int resultIndex
                || !HasAccumulatedNumber(function, 2))
            {
                return false;
            }

            int nonempty = Label();
            int detailed = Label();
            int other = Label();
            int propagate = Label();
            int keep = Label();
            EmitBranchFrame(3, 0);
            owner.EmitTuplePart(0, left, 0);
            EmitSavedRecordField(2, right, 1);
            var at = EmitBranchCall(prepare with { Module = pm }, location);
            EmitSavedRecordField(2, leading, 1);
            EmitSavedRecordField(2, trailing, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            at = EmitBranchCall(read with { Module = rm }, at);
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, keep);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitNilTest(XRegisterTag, 2, nonempty);
            Update(retryIndex, 1, 2);
            var retryAt = at;
            owner.EmitArithmeticLine(sum.SourceLine, ref retryAt);
            Add(
                sum,
                0,
                2,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            EmitPreparedFrameTail(new(
                next,
                nm,
                [],
                []
            ), retryAt, 3);

            Mark(nonempty);
            Add(
                check,
                detailed,
                3,
                3
            );
            owner.Op(ExactEqualTest, LabelTag, detailed);
            owner.EmitTypedRegister(3, NumberTypeBits);
            owner.LiteralOperand(key);
            Update(
                successIndex,
                0,
                3,
                extra: 3
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitFrameReturn(3);

            Mark(detailed);
            Update(resultIndex, 1, 3);
            var detailedAt = at;
            owner.EmitArithmeticLine(total.SourceLine, ref detailedAt);
            Add(
                total,
                0,
                3,
                0
            );
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);

            Mark(other);
            owner.EmitAtomTest(0, end.Name, keep);
            EmitSavedRecordField(2, mode, 0);
            owner.EmitAtomTest(0, single.Name, propagate);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(finish.Value);
            owner.EmitFrameReturn(3);
            Mark(propagate);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new(
                forward,
                fm,
                [],
                []
            ), at, 3);
            Mark(keep);
            owner.EmitFrameReturn(3);

            return true;

            bool Fresh(params Erlang.Pattern.Variable[] names) => DistinctBindings(names) && names.All(v => !state.Bound.Contains(v.Name));

            int? Field(Expr expression, Erlang.Pattern.Variable variable) =>
                expression is Expr.RecordUpdate
                {
                    Value: Expr.Variable basis, Fields: [{ Index: var index, Value: Expr.Variable value }]
                } update
                && basis.Name == state.Inputs[0].Name && value.Name == variable.Name && update.Name == state.Record.Tag.Name
                && update.Arity == state.Record.Count && index > 0 && index < update.Arity ? index : null;

            bool IsSum(Expr.Binary binary, Erlang.Pattern.Variable variable) =>
                binary is { Operator: ErlangOperators.Plus, Left: Expr.Variable old, Right: Expr.Variable value }
                && old.Name == state.Inputs[2].Name && value.Name == variable.Name;

            void Add(
                Expr.Binary binary,
                int failure,
                int live,
                int destination
            ) =>
                EmitPayloadArithmetic(
                    binary,
                    failure,
                    live,
                    () => owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag),
                    () => owner.Operand(XRegisterTag, 0),
                    destination
                );

            void Update(
                int field,
                int destination,
                int live,
                int extra = 0
            )
            {
                EmitOwnedRecordHeap(state.Record.Count + 1 + extra, live);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(ReuseRecordUpdateHint));
                owner.Operand(BeamWire.UnsignedTag, state.Record.Count);
                owner.EmitTypedRegister(2, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, destination);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, field + 1);
                owner.Operand(XRegisterTag, 1);
            }
        }
    }
}
