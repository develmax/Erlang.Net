using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool IsProductField(Expr.RecordAccess field, Expr.RecordAccess basis) =>
            field.Name == basis.Name && field.Arity == basis.Arity && field.Value == basis.Value;

        private Action<BeamSourceLocation, List<Action>>? PlanProductForward(
            ProductColumn column,
            ProductScope scope,
            Expr.RecordAccess basis,
            Expr expression
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable message, Expr.RecordAccess access, Expr.Variable value] } operation
                } decision || !IsProductOperation(operation)
                || message.Name != column.Message.Alias!.Name || !IsProductField(access, basis)
                || basis.Value is not Expr.Variable record || value.Name != record.Name
                || PlanProductCases(scope, decision) is not { } cases)
            {
                return null;
            }

            return (previous, failures) =>
            {
                EmitSavedRecordField(1, access.Index, 1);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([1, 4]);
                cases(EmitBranchCall(operation, previous), failures);
            };
        }

        private Action? PlanProductReplacement(ProductColumn column, Expr expression)
        {
            if (expression is not Expr.Tuple
                {
                    Items: [.., Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple
                        {
                            Items: [.., Expr.RecordUpdate { Value: Expr.Variable alias, Fields: [var changed] } update]
                        } packet]
                    }]
                } result || alias.Name != column.Message.Alias!.Name || update.Name != column.Message.Tag.Name
                || update.Arity != column.Message.Count || changed.Index <= 0 || changed.Index >= update.Arity
                || !TryFoldSourceConstant(changed.Value, out var field)
                || ReadProductConstants(packet.Items.SkipLast(1)) is not { } inner
                || ReadProductConstants(result.Items.SkipLast(1)) is not { } outer)
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(update.Arity + 1 + inner.Length + 2 + 2 + outer.Length + 2, 0);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    YRegisterTag,
                    4,
                    0,
                    [(changed.Index, 0, 0, field)],
                    forceCopy: update.Arity >= RecordUpdateArityLimit
                );
                Wrap(inner);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                Wrap(outer);
                owner.EmitFrameReturn(5);
            };

            void Wrap(Term[] prefix)
            {
                owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1);
                foreach (var literal in prefix)
                {
                    owner.LiteralOperand(literal);
                }
                owner.Operand(XRegisterTag, 0);
            }
        }

        private Action<BeamSourceLocation, List<Action>>? PlanProductMembership(
            ProductColumn column,
            ProductScope scope,
            Expr.RecordAccess basis,
            Expr expression
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: "lists", Function: "member", DynamicRemote: false,
                        Arguments: [Expr.Variable target, Expr.RecordAccess access]
                    } test,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }] } yes,
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }] } no]
                }
                || target.Name != scope.Selector || !IsProductField(access, basis)
                || PlanProductForward(
                    column,
                    scope,
                    basis,
                    yes.Body
                ) is not { } chosen
                || PlanProductReplacement(column, no.Body) is not { } replacement)
            {
                return null;
            }

            return (previous, failures) =>
            {
                int miss = Label();
                EmitSavedRecordField(1, access.Index, 1);
                ReloadOutgoingY(0, 0);
                var at = EmitBranchCall(test, previous);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, miss);
                chosen(at, failures);
                Mark(miss);
                replacement();
            };
        }

        private Action<BeamSourceLocation, List<Action>>? PlanProductFailure(
            ProductColumn column,
            ProductScope scope,
            Expr.Variable key,
            Expr expression
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                        Value: Expr.Call
                        {
                            Arguments: [
                                    var code,
                                    Expr.Call { Arguments: [var template, Expr.List { Tail: null, Items: [Expr.Variable name] }] } render,
                                    var origin, var position, Expr.Variable state, Expr.Variable context]
                        } operation
                    } match,
                        Expr.Tuple { Items: [.., Expr.Variable a, Expr.Variable b] } result]
                }
                || name.Name != key.Name || state.Name != column.Alias || context.Name != scope.Carrier
                || !BindOnce(new HashSet<string>(scope.Bound), first, second) || first.Name != a.Name || second.Name != b.Name
                || !IsProductOperation(operation) || !IsProductOperation(render)
                || ReadProductConstants([code, template, origin, position]) is not { } arguments
                || ReadProductConstants(result.Items.SkipLast(2)) is not { } prefix)
            {
                return null;
            }

            return (previous, failures) =>
            {
                int failed = Label();
                EmitOwnedRecordHeap(2, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(4, 1);
                owner.EmitConstant(arguments[1], 0);
                var at = EmitBranchCall(render, previous);
                owner.EmitConstant(arguments[3], 3);
                owner.EmitConstant(arguments[2], 2);
                owner.EmitConstant(column.State, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 5);
                EmitRangeTrim(1, 0);
                owner.EmitConstant(arguments[0], 0);
                EmitBranchCall(operation, at);
                EmitTupleArityGuard(0, 2, failed);
                EmitOwnedRecordHeap(prefix.Length + 3, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, prefix.Length + 2);
                foreach (var literal in prefix)
                {
                    owner.LiteralOperand(literal);
                }
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn();
                failures.Add(() => EmitColumnMatchFailure(
                    failed,
                    match,
                    XRegisterTag,
                    0
                ));
            };
        }

        private void EmitProductPrefix(Term value, int source, int failure)
        {
            while (value is Cons cell)
            {
                EmitProjectList(
                    source,
                    2,
                    3,
                    failure
                );
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(cell.Head);
                source = 3;
                value = cell.Tail;
            }
            if (value is Nil)
            {
                EmitProjectionTest(IsNil, source, failure);
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, source);
                owner.LiteralOperand(value);
            }
        }

        private Action<List<Action>>? PlanProductLookup(ProductColumn column, Expr body)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable carrier,
                        Value: Expr.Call { Arguments: [Expr.Variable data, Expr.Variable anchor] } prepare
                    },
                        Expr.Match { Pattern: var shape, Value: Expr.Variable checkedValue } match,
                        Expr.Case
                    {
                        Value: Expr.Tuple
                        {
                            Items: [Expr.Variable key, Expr.RecordAccess { Value: Expr.Variable nested } access,
                                Expr.Variable selector]
                        },
                        Clauses: [_, ..,
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [var primary, var secondary, Erlang.Pattern.Variable selected]
                            }]
                        } general,
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested, Right: Expr.Literal except },
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable compared, var skip, var ignored] }]
                        } alternative]
                    } decision]
                }
                || !IsProductOperation(prepare) || data.Name != column.Source || checkedValue.Name != carrier.Name
                || !column.Message.Fields.TryGetValue(anchor.Name, out int anchorField)
                || !column.Message.Fields.TryGetValue(key.Name, out int keyField)
                || !column.Message.Fields.TryGetValue(selector.Name, out int selectorField)
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(nested.Name, out int nestedField)
                || selected.Name != selector.Name || tested.Name != key.Name || compared.Name != key.Name
                || !IsEffectWildcard(skip) || !IsEffectWildcard(ignored)
                || ReadClosedPattern(primary) is not { } left || ReadClosedPattern(secondary) is not { } right)
            {
                return null;
            }

            var bound = new HashSet<string>(column.Bound);
            if (!BindOnce(bound, carrier) || !bound.Add(nested.Name))
            {
                return null;
            }

            var scope = new ProductScope(
                bound,
                carrier.Name,
                record.Tag.Name,
                record.Count,
                anchor.Name,
                selector.Name
            );
            if ((PlanProductMembership(
                column,
                scope,
                access,
                general.Body
            )
                    ?? PlanProductForward(
                        column,
                        scope,
                        access,
                        general.Body
                    )) is not { } defaultAction
                || PlanProductFailure(
                    column,
                    scope,
                    key,
                    alternative.Body
                ) is not { } report)
            {
                return null;
            }

            var branches = new List<(Term Constant, Action<BeamSourceLocation, List<Action>> Emit)>();
            foreach (var row in decision.Clauses.SkipLast(2))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var a, var b, var c] }] }
                    || !left.Equals(ReadClosedPattern(a)) || !right.Equals(ReadClosedPattern(b))
                    || ReadClosedPattern(c) is not { } constant
                    || PlanProductForward(
                        column,
                        scope,
                        access,
                        row.Body
                    ) is not { } action)
                {
                    return null;
                }
                branches.Add((constant, action));
            }

            return failures =>
            {
                int badMatch = Label();
                int badField = Label();
                int fallback = Label();
                int reject = Label();

                EmitFrameAllocation(4, 5);
                EmitFrameInitialization(0, 3);
                SaveOutgoingX(1, 4);
                EmitSavedTupleField(
                    XRegisterTag,
                    1,
                    anchorField,
                    3
                );
                ReloadOutgoingY(3, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                var at = EmitBranchCall(prepare, location);
                SaveOutgoingX(0, 2);
                EmitDetailRecordTest(
                    0,
                    record.Count,
                    record.Tag,
                    badMatch
                );
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    nestedField,
                    1
                );
                owner.Op(IsTaggedTuple, LabelTag, badField);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, access.Arity);
                owner.LiteralOperand(new Atom(access.Name));
                EmitSavedRecordField(1, access.Index, 0);
                EmitSavedRecordField(4, keyField, 1);
                EmitSavedTupleField(
                    YRegisterTag,
                    4,
                    selectorField,
                    0
                );
                EmitProductPrefix(left, 1, fallback);
                EmitProductPrefix(right, 0, fallback);
                foreach (var branch in branches)
                {
                    int next = Label();
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(YRegisterTag, 0);
                    owner.LiteralOperand(branch.Constant);
                    branch.Emit(at, failures);
                    Mark(next);
                }
                defaultAction(at, failures);

                Mark(fallback);
                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(except.Value);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                EmitCaseEnd(CaseSourceLocation(decision));
                Mark(reject);
                report(at, failures);
                failures.Add(() => EmitColumnRecordFailure(
                    badField,
                    access,
                    YRegisterTag,
                    1
                ));
                failures.Add(() => EmitColumnMatchFailure(
                    badMatch,
                    match,
                    XRegisterTag,
                    0
                ));
            };
        }
    }
}
