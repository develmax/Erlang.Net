using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PayloadBranch(Clause Row, Dictionary<string, int> Fields, Expr Body);

        private bool TryEmitGuardedPayloadColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (1 or 2)
                || function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.Variable original, ..], Body: Expr.Call { Arguments: [Expr.Call convert, ..] } retry } fromAtom,
                {
                    Patterns: [Erlang.Pattern.Variable source, ..],
                    Body: Expr.Case { Value: Expr.Call read, Clauses: [_, _, .., var fallback] } choice
                } fromList
                ]
                || !HasEntryGuard(fromAtom, original, AutoImportNames.IsAtom)
                || !HasEntryGuard(fromList, source, AutoImportNames.IsList)
                || !MatchesVariables(convert.Arguments, original) || !TryResolveOrdinaryCallTarget(convert, out var module)
                || !HasOrdinaryClosedTryTarget(retry) || retry.Arguments.Count != function.Arity
                || !MatchesVariables(retry.Arguments.Skip(1).ToArray(), fromAtom.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(read.Arguments, source) || !HasOrdinaryClosedTryTarget(read) || !HasFixedTupleCallResult(read, 2)
                || fallback is not { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable returned }
                || value.Name != returned.Name || !DistinctBindings([.. fromList.Patterns.Cast<Erlang.Pattern.Variable>(), value]))
            {
                return false;
            }

            int width = 0;
            Atom? tag = null;
            var rows = new List<PayloadBranch>();
            var names = fromList.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray();
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Tuple inner] }]
                    || inner.Items.Count < 2 || tag is not null && (!key.Equals(tag) || width != inner.Items.Count))
                {
                    return false;
                }

                width = inner.Items.Count;
                tag = key;
                var fields = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int index = 0; index < width; index++)
                {
                    if (!IsEffectWildcard(inner.Items[index]) && (inner.Items[index] is not Erlang.Pattern.Variable field
                        || names.Contains(field.Name) || !fields.TryAdd(field.Name, index)))
                    {
                        return false;
                    }
                }
                rows.Add(new(row, fields, SkipIgnoredLiterals(row.Body)));
            }

            Action<BeamSourceLocation, int, int>? body = function.Arity == 1
                ? ReadCyclicPayloadBranch(names, rows)
                : ReadLimitedPayloadBranch(names, rows);
            if (body is null || tag is null)
            {
                return false;
            }

            int arity = function.Arity;
            int failure = owner.nextLabel - 2;
            int alternate = Label();
            owner.Op(IsAtom, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            EmitIntegerGuard();
            EmitFrameAllocation(arity, arity - 1);
            if (arity == 2)
            {
                SaveOutgoingX(1, 0);
            }
            var at = EmitBranchCall(convert with { Module = module }, location);
            if (arity == 2)
            {
                ReloadOutgoingY(0, 1);
            }
            EmitPreparedFrameTail(new(
                retry,
                null,
                [],
                []
            ), at, arity - 1);

            Mark(alternate);
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitIntegerGuard();
            EmitBranchFrame(arity, 0);
            at = EmitBranchCall(read, location);
            int first = Label();
            int second = Label();
            int miss = Label();
            EmitProvenTupleTag(
                0,
                tag,
                2,
                miss
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, width, miss);
            body(at, first, second);
            Mark(miss);
            owner.EmitFrameReturn(arity);

            return true;

            bool HasEntryGuard(Clause clause, Erlang.Pattern.Variable parameter, string name) =>
                DistinctBindings(parameter)
                && (clause.Patterns.Count == 1
                    ? clause.Guard is { } guard && IsDirectStateBif(guard, name, parameter.Name)
                    : clause.Patterns[1] is Erlang.Pattern.Variable extra && DistinctBindings(parameter, extra)
                        && clause.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both
                        && IsDirectStateBif(both.Left, name, parameter.Name)
                        && IsDirectStateBif(both.Right, AutoImportNames.IsInteger, extra.Name));

            void EmitIntegerGuard()
            {
                if (arity == 2)
                {
                    owner.Op(IsInteger, LabelTag, failure);
                    owner.Operand(XRegisterTag, 1);
                }
            }
        }

        private void EmitProvenTupleTag(
            int input,
            Atom key,
            int width,
            int miss
        )
        {
            owner.Op(IsTaggedTuple, LabelTag, miss);
            owner.EmitTypedRegister(input, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.LiteralOperand(key);
        }

        private void EmitPayloadArithmetic(
            Expr.Binary expression,
            int failure,
            int live,
            Action left,
            Action right,
            int destination,
            int destinationTag = XRegisterTag
        )
        {
            owner.Op(GcBifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, expression.Operator, 2));
            left();
            right();
            owner.Operand(destinationTag, destination);
        }

        private Action<BeamSourceLocation, int, int>? ReadCyclicPayloadBranch(string[] names, List<PayloadBranch> rows)
        {
            if (rows is not [var preferred, var fallback] || fallback.Row.Guard is not null
                || preferred.Row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable lhs,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable rhs, Right: Expr.Literal { Value: Integer k }
                    } check
                }
                || !preferred.Fields.TryGetValue(lhs.Name, out int current) || !preferred.Fields.TryGetValue(rhs.Name, out int limit)
                || current >= limit || ReadMatch(preferred) is not (Expr.Literal { Value: Integer preset }, var first)
                || ReadMatch(fallback) is not (Expr.Case
                {
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Remainder,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable input, Right: Expr.Literal { Value: Integer step }
                        } sum,
                        Right: Expr.Variable bound
                    } modulo,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer special }], Body: Expr.Variable replacement },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable residual], Body: Expr.Variable unchanged }
                    ]
                }, var second)
                || !fallback.Fields.TryGetValue(input.Name, out int i) || i != current
                || !fallback.Fields.TryGetValue(bound.Name, out int j) || j != limit
                || replacement.Name != bound.Name || residual.Name != unchanged.Name
                || !DistinctBindings(residual) || names.Contains(residual.Name) || fallback.Fields.ContainsKey(residual.Name))
            {
                return null;
            }

            return (previous, retry, join) =>
            {
                owner.EmitTuplePart(1, current, 0);
                owner.EmitTuplePart(1, limit, 1);
                EmitPayloadArithmetic(
                    check,
                    retry,
                    2,
                    () => owner.Operand(XRegisterTag, 1),
                    () => owner.LiteralOperand(k),
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, retry);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTypedRegister(2, NumberTypeBits);
                owner.EmitConstant(preset, 1);
                owner.EmitConstant(preset, 2);
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new(
                    first,
                    null,
                    [],
                    []
                ), previous, 1);

                Mark(retry);
                owner.EmitArithmeticLine(sum.SourceLine, ref previous);
                EmitPayloadArithmetic(
                    sum,
                    0,
                    2,
                    () => owner.Operand(XRegisterTag, 0),
                    () => owner.LiteralOperand(step),
                    0
                );
                owner.EmitArithmeticLine(modulo.SourceLine, ref previous);
                EmitPayloadArithmetic(
                    modulo,
                    0,
                    2,
                    () => owner.EmitTypedRegister(0, NumberTypeBits),
                    () => owner.Operand(XRegisterTag, 1),
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, join);
                owner.EmitTypedRegister(2, IntegerTypeBits);
                owner.LiteralOperand(special);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                Mark(join);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new(
                    second,
                    null,
                    [],
                    []
                ), previous, 1);
            };

            (Expr, Expr.Call)? ReadMatch(PayloadBranch branch)
            {
                if (branch.Body is not Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable assigned, Value: var expression },
                            Expr.Call { Arguments: [Expr.Variable original, Expr.Variable a, Expr.Variable b] } invoke
                        ]
                    }
                    || !DistinctBindings(assigned) || names.Contains(assigned.Name) || branch.Fields.ContainsKey(assigned.Name)
                    || original.Name != names[0] || a.Name != assigned.Name || b.Name != assigned.Name
                    || !HasOrdinaryClosedTryTarget(invoke))
                {
                    return null;
                }

                return (expression, invoke);
            }
        }

        private Action<BeamSourceLocation, int, int>? ReadLimitedPayloadBranch(string[] names, List<PayloadBranch> rows)
        {
            if (rows is not [var preferred, var next, var otherwise] || otherwise.Row.Guard is not null
                || preferred.Row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable high, Right: Expr.Variable requested
                }
                || requested.Name != names[1] || !preferred.Fields.TryGetValue(high.Name, out int limit)
                || next.Row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable field, Right: Expr.Variable compare },
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable again,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable width, Right: Expr.Literal { Value: Integer step }
                        } sum
                    }
                }
                || compare.Name != names[1] || field.Name != again.Name || !next.Fields.TryGetValue(field.Name, out int current)
                || !next.Fields.TryGetValue(width.Name, out int index) || index != limit || current == limit
                || preferred.Body is not Expr.Call primary || next.Body is not Expr.Call alternate || primary.Function != alternate.Function
                || !HasOrdinaryClosedTryTarget(primary) || !HasOrdinaryClosedTryTarget(alternate)
                || ReadChoice(primary) is not { } key || ReadChoice(alternate) is not { } other
                || TermOrder.Compare(key, other, exact: true) != 0
                || otherwise.Body is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom outer },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, Expr.Call failure] }]
                }
                || ReadEntryCall(failure, [], [names[1], names[0]]) is not { } report)
            {
                return null;
            }

            return (previous, join, rejected) =>
            {
                owner.EmitTuplePart(1, limit, 0);
                owner.Op(IsLess, LabelTag, join);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
                owner.EmitTuplePart(1, current, 1);
                owner.Op(ExactEqualTest, LabelTag, rejected);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
                EmitPayloadArithmetic(
                    sum,
                    rejected,
                    2,
                    () => owner.EmitTypedRegister(0, NumberTypeBits),
                    () => owner.LiteralOperand(step),
                    0
                );
                owner.Op(ExactEqualTest, LabelTag, rejected);
                owner.EmitTypedRegister(1, IntegerTypeBits);
                owner.EmitTypedRegister(0, NumberTypeBits);

                Mark(join);
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(key, 2);
                ReloadOutgoingY(1, 0);
                EmitPreparedFrameTail(new(
                    primary,
                    null,
                    [],
                    []
                ), previous, 2);

                Mark(rejected);
                owner.EmitOrderedTailMoves(report.Moves, report.Constants, report.SavedInputs);
                EmitRangeTrim(2, 0);
                EmitBranchCall(failure with { Module = report.Module }, previous);
                EmitNestedTagResult((outer, inner), 0, 0);
            };

            Term? ReadChoice(Expr.Call call) =>
                call.Arguments is [Expr.Variable a, Expr.Variable b, Expr.Literal constant]
                && a.Name == names[0] && b.Name == names[1] ? constant.Value : null;
        }
    }
}
