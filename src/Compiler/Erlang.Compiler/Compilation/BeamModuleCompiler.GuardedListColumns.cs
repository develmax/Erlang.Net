using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private HashSet<Atom>? ReadGuardedEntryKeys(FunctionDefinition function, int index)
        {
            var keys = new HashSet<Atom>();
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments[index] is Expr.Literal { Value: Atom constant })
                    {
                        keys.Add(constant);

                        return true;
                    }
                    if (call.Arguments[index] is not Expr.Variable item)
                    {
                        return false;
                    }
                    foreach (var clause in caller.Clauses)
                    {
                        var values = new List<Atom>();
                        if (clause.Guard is { } guard && HasUnshadowedInvocation(clause, call)
                            && ReadAtomGuardKeys(guard, item.Name, values) && values.Count > 0)
                        {
                            keys.UnionWith(values);

                            return true;
                        }
                    }

                    return false;
                }
                ))
            {
                return null;
            }

            return keys;
        }

        private bool TryEmitGuardedConstantResults(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: Expr.Literal yes },
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable variable], Body: Expr.Literal next },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal other }]
                || IsWildcard(variable) || ReadGuardedEntryKeys(function, 0) is not { Count: >= 2 } possible || !possible.Contains(first))
            {
                return false;
            }
            var keys = new List<Atom>();
            if (!ReadAtomGuardKeys(guard, variable.Name, keys))
            {
                return false;
            }
            var remaining = possible.Where(key => !first.Equals(key))
                .Select(key => keys.Contains(key) ? next.Value : other.Value).Distinct().ToArray();
            if (remaining is not [var no])
            {
                return false;
            }

            int alternate = Label();
            owner.EmitAtomTest(
                0,
                first.Name,
                alternate,
                AtomTypeBits
            );
            owner.EmitLiteralReturn(yes.Value);
            Mark(alternate);
            owner.EmitLiteralReturn(no);

            return true;
        }

        private void EmitSingletonColumn(ColumnListCall call, BeamSourceLocation at, bool framed = false)
        {
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitColumnList(call, (XRegisterTag, 0));
            if (framed)
            {
                EmitBranchTail(call.Call, 0, at);
            }
            else
            {
                EmitPreparedTail(call.Call, at);
            }
        }

        private bool TryEmitGuardedListColumn(FunctionDefinition function)
        {
            var keys = new List<Atom>();
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable input], Body: var hit },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal miss }]
                || IsWildcard(input) || !ReadAtomGuardKeys(guard, input.Name, keys) || keys.Count < 2 || keys.Distinct().Count() != keys.Count
                || ReadColumnList(hit, 1, 1) is not { Values: [Expr.Call convert] } call
                || !MatchesVariables(convert.Arguments, input) || !TryResolveOrdinaryCallTarget(convert, out _))
            {
                return false;
            }

            keys.Sort(CompareAtoms);
            int transform = Label();
            int fallback = Label();
            owner.EmitMembershipSelect(
                0,
                fallback,
                keys.Select(key => ((Term)key, transform)),
                HasIncomingAtom(function, 0) ? AtomTypeBits : 0
            );
            Mark(transform);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(convert, location);
            EmitSingletonColumn(call, at, true);
            Mark(fallback);
            owner.EmitLiteralReturn(miss.Value);

            return true;
        }

        private bool TryEmitThresholdListColumn(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Call { Function: AutoImportNames.IsInteger } test,
                    Body: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Less, Left: Expr.Variable selector,
                            Right: Expr.Literal { Value: Integer limit }
                        }, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var low },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var high }]
                    }
                }]
                || IsWildcard(input) || !MatchesVariables(test.Arguments, input) || !owner.ResolvesErlangBif(test)
                || input.Name != selector.Name || TermOrderLowerBound(limit) is not long minimum
                || ReadColumnList(low, 1, 1) is not { } direct || !MatchesVariables(direct.Values, input)
                || ReadColumnList(high, 1, 1) is not
                {
                    Values: [Expr.Call
                    {
                        Function: AutoImportNames.Round or AutoImportNames.Trunc,
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Divide, Left: Expr.Variable numerator,
                            Right: Expr.Literal { Value: Integer denominator }
                        } divide]
                    } convert]
                } scaled
                || numerator.Name != input.Name || !owner.ResolvesErlangBif(convert) || !denominator.TryToDouble(out _))
            {
                return false;
            }
            bool numeric = !owner.IsDeclaredNative((function.Name, 1)) && HasOnlyLocalCalls(
                function,
                1,
                (_, call) =>
                call.Arguments[0] is Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus or ErlangOperators.Multiply }
            );
            int upper = Label();
            owner.Op(IsInteger, LabelTag, failure);
            if (numeric)
            {
                owner.EmitTypedRegister(0, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.Op(IsGreaterOrEqual, LabelTag, upper);
            owner.LiteralOperand(new Integer(limit.Value - 1));
            owner.EmitTypedRegister(0, IntegerTypeBits);
            EmitSingletonColumn(direct, location);
            Mark(upper);
            var at = location;
            owner.EmitArithmeticLine(divide.SourceLine, ref at);
            EmitDivisionInput(divide.Left, 0, () => owner.EmitTypedRegister(0, IntegerTypeBits, lower: minimum));
            EmitDivisionInput(divide.Right, 1, () => owner.LiteralOperand(denominator));
            EmitFloatDivisionResult(0, 0);
            EmitUnaryGc(convert.Function, 1);
            owner.EmitTypedRegister(0, FloatTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitSingletonColumn(scaled, at);

            return true;
        }

        private bool TryEmitProjectedExitMap(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom field }, Value: Erlang.Pattern.Literal empty }]
                    }], Body: Expr.Literal immediate
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal same, MapPattern
                    {
                        Fields: [
                        { Key: Expr.Literal column, Value: Erlang.Pattern.Variable value }]
                    }],
                    Body: Expr.Sequence { Items: [Expr.Call release, Expr.Literal result] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable reason, MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom another }, Value: Erlang.Pattern.Variable target }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Variable first, Expr.Literal format,
                            Expr.List { Tail: null } list]
                        } report, Expr.Literal final]
                    }
                }]
                || !key.Equals(same.Value) || !field.Equals(column.Value) || IsWildcard(value) || !MatchesVariables(release.Arguments, value)
                || !DistinctBindings(reason, target) || !MatchesVariables(list.Items, reason) || target.Name != first.Name
                || !TryResolveOrdinaryCallTarget(release, out _) || !TryResolveOrdinaryCallTarget(report, out _))
            {
                return false;
            }

            int selected = Label();
            int other = Label();
            owner.EmitAtomTest(0, key.Name, other);
            EmitMapTest(1, failure);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                other,
                (field, XRegisterTag, 2)
            );
            owner.Op(ExactEqualTest, LabelTag, selected);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(empty.Value);
            owner.EmitLiteralReturn(immediate.Value);
            Mark(selected);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(release, location);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(other);
            EmitMapColumn(
                1,
                2,
                [another],
                failure
            );
            EmitFrameAllocation(3, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitConstant(format.Value, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCall(report, location);
            owner.EmitConstant(final.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
