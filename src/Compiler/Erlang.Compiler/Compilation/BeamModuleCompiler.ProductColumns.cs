using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProductColumn(
            EventRecord Message,
            string Source,
            TupleTerm State,
            string? Alias,
            HashSet<string> Bound
        );

        private static ProductColumn? ReadProductColumn(Clause row, Atom expected)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key },
                    var input, var state, Erlang.Pattern.Variable carrier]
                }
                || !key.Equals(expected) || ReadEventRecord(input) is not { Alias: { } alias } record)
            {
                return null;
            }

            var (shape, binding) = UnwrapTerminalPattern(state);
            var names = record.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(names, alias, carrier) || binding is not null && (binding == VariableScopeNames.Wildcard || !names.Add(binding))
                || ReadClosedPattern(shape) is not TupleTerm { Items: [Atom, _] } value)
            {
                return null;
            }

            return new(
                record,
                carrier.Name,
                value,
                binding,
                names
            );
        }

        private bool TryEmitProductDispatch(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Patterns: [Erlang.Pattern.Literal { Value: Atom key }, ..] }, _, ..,
                { Guard: null, Body: Expr.Call tail } fallback]
                || !HasUnconditionalParameters(fallback) || fallback.Patterns.Any(item => item is not Erlang.Pattern.Variable)
                || ReadEntryCall(tail, fallback.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray()) is not { } final)
            {
                return false;
            }

            var plans = new List<(ProductColumn Column, Action<List<Action>> Emit)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadProductColumn(clause, key) is not { } column
                    || (PlanProductLookup(column, clause.Body) ?? PlanProjectedProduct(column, clause.Body)) is not { } action)
                {
                    return false;
                }
                plans.Add((column, action));
            }

            var widths = plans.GroupBy(pair => pair.Column.Message.Count).OrderBy(group => group.Key).ToArray();
            if (widths.Length < 2 || widths.Any(group =>
                group.Select(item => item.Column.Message.Tag).Distinct().Count() != 1
                || group.Select(item => item.Column.State.Items[0]).Distinct().Count() != group.Count()))
            {
                return false;
            }

            var failures = new List<Action>();
            int otherwise = Label();
            owner.EmitAtomTest(0, key.Name, otherwise);
            var arms = widths.Select(group => (Width: group.Key, Label: Label(), Rows: group.ToArray())).ToArray();
            owner.EmitTupleArityDispatch(otherwise, arms.Select(arm => (arm.Width, arm.Label)).ToArray(), 1);
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Label);
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitAtomTest(4, arm.Rows[0].Column.Message.Tag.Name, otherwise);
                if (arm.Rows.Length == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, otherwise);
                    owner.Operand(XRegisterTag, 2);
                    owner.LiteralOperand(arm.Rows[0].Column.State);
                    arm.Rows[0].Emit(failures);
                    continue;
                }

                EmitTupleArityGuard(2, 2, otherwise);
                owner.EmitTuplePart(2, 0, 4);
                owner.EmitTuplePart(2, 1, 5);
                var keys = arm.Rows.Select(item => (Key: (Atom)item.Column.State.Items[0], Target: Label(), Row: item))
                    .OrderBy(item => item.Key, AtomDispatchOrder).ToArray();
                EmitAtomMatrixSelection(4, otherwise, keys.Select(item => (item.Key, item.Target)));
                foreach (var item in keys.Reverse())
                {
                    Mark(item.Target);
                    owner.Op(ExactEqualTest, LabelTag, otherwise);
                    owner.Operand(XRegisterTag, 5);
                    owner.LiteralOperand(item.Row.Column.State.Items[1]);
                    item.Row.Emit(failures);
                }
            }

            Mark(otherwise);
            EmitRegisterTailCall(final);
            foreach (var failure in failures)
            {
                failure();
            }

            return true;
        }

        private Action<List<Action>>? PlanProjectedProduct(ProductColumn column, Expr body)
        {
            var sequence = body as Expr.Sequence;
            var match = sequence?.Items.FirstOrDefault() as Expr.Match;
            var decision = body as Expr.Case;
            if ((match?.Value ?? decision?.Value) is not Expr.Call
                {
                    Arguments: [var request, Expr.RecordAccess { Value: Expr.Variable carrier } access]
                } operation || carrier.Name != column.Source || !IsProductOperation(operation))
            {
                return null;
            }

            var scope = new ProductScope(
                column.Bound,
                column.Source,
                access.Name,
                access.Arity
            );
            var alias = column.Message.Alias!.Name;
            Action<BeamSourceLocation, List<Action>> emit;
            Term? wrapper = null;
            if (decision is not null && request is Expr.Variable input && input.Name == alias
                && PlanProductCases(scope, decision) is { } choice)
            {
                emit = choice;
            }
            else if (match is not null && sequence is not null
                && request is Expr.Tuple { Items: [var prefix, Expr.Variable message] } && message.Name == alias
                && TryFoldSourceConstant(prefix, out wrapper)
                && ReadProductExit(
                    scope,
                    match.Pattern,
                    null,
                    sequence.Items.Skip(1).ToArray()
                ) is { Field: null } exit)
            {
                emit = (previous, failures) =>
                {
                    int failedMatch = Label();
                    EmitDetailRecordTest(
                        0,
                        3,
                        exit.Key,
                        failedMatch
                    );
                    owner.EmitTuplePart(0, 2, 1);
                    EmitTupleArityGuard(1, 2, failedMatch);
                    owner.EmitTuplePart(1, 0, 2);
                    owner.EmitTuplePart(1, 1, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    ReloadOutgoingY(1, 4);
                    owner.EmitConstant(exit.Argument!, 3);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    owner.EmitSlotKills([1]);
                    EmitProductActions(exit, previous);
                    failures.Add(() => EmitColumnMatchFailure(
                        failedMatch,
                        match,
                        XRegisterTag,
                        0
                    ));
                };
            }
            else
            {
                return null;
            }

            return failures =>
            {
                int failedRecord = Label();
                EmitDetailRecordTest(
                    3,
                    access.Arity,
                    new Atom(access.Name),
                    failedRecord
                );
                EmitFrameAllocation(4, 2, wrapper is null ? 0 : 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(3, 1);
                if (wrapper is null)
                {
                    owner.EmitTuplePart(3, access.Index, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(wrapper);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTuplePart(3, access.Index, 1);
                }
                var at = EmitBranchCall(operation, location);
                emit(at, failures);
                failures.Add(() =>
                {
                    if (decision is not null && CaseSourceLocation(decision) is { } line && line.Line == access.SourceLine
                        && line.File == (access.PreprocessorFile ?? location.File))
                    {
                        Mark(failedRecord);
                        owner.Op(BadRecord, XRegisterTag, 3);
                    }
                    else
                    {
                        EmitColumnRecordFailure(
                            failedRecord,
                            access,
                            XRegisterTag,
                            3
                        );
                    }
                });
            };
        }
    }
}
