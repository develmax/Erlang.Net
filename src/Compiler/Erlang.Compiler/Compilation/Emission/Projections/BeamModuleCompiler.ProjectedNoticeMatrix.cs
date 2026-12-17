using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedNotice(
            Expr.Call Header,
            Term Key,
            Expr Input,
            Expr.Call Sink,
            Term Format,
            IReadOnlyList<Expr> Items
        );

        private NestedNotice? ReadNestedNotice(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Call { Arguments: [var key, var input] } heading, var format, var payload]
                } report
                || !AttributeLiteral.TryNormalizeConstant(key, out var kind)
                || !AttributeLiteral.TryNormalizeConstant(format, out var message)
                || !TryResolveOrdinaryCallTarget(heading, out var hm) || !TryResolveOrdinaryCallTarget(report, out var rm))
            {
                return null;
            }

            IReadOnlyList<Expr>? arguments = payload is Expr.List { Tail: null } list
                ? list.Items : IsNilExpression(payload) ? [] : null;

            return arguments is null ? null : new(
                heading with { Module = hm },
                kind,
                input,
                report with { Module = rm },
                message,
                arguments
            );
        }

        private BeamSourceLocation EmitNoticeHeader(NestedNotice notice, BeamSourceLocation previous)
        {
            owner.EmitConstant(notice.Key, 0);

            return EmitBranchCall(notice.Header, previous);
        }

        private sealed record ProjectedNoticeArm(
            Atom Selector,
            NestedNotice Notice,
            Expr.RecordAccess First,
            Expr.RecordAccess Second,
            Expr.Call Invoke
        );

        private bool TryEmitProjectedNoticeMatrix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 2)
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, ProjectedNoticeArm>>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom selector }, _, ..] } input,
                            Erlang.Pattern.Variable state
                        ],
                        Body: Expr.Sequence
                        {
                            Items: [
                                var action,
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result,
                                Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable second } read, ..] } invoke
                            },
                                Expr.Tuple { Items: [Expr.Variable returned, Expr.Variable unchanged] }
                            ]
                        }
                    }
                    || input.Items.Count + 2 >= FirstReservedXRegister || input.Items.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                    || ReadNestedNotice(action) is not { Input: Expr.RecordAccess { Value: Expr.Variable first } initial } notice
                    || first.Name != state.Name || second.Name != state.Name || unchanged.Name != state.Name
                    || initial.Name != read.Name || read.Arity != initial.Arity || initial.Index <= 0 || initial.Index >= initial.Arity
                    || read.Index <= 0 || read.Index >= read.Arity || returned.Name != result.Name
                    || !TryResolveOrdinaryCallTarget(invoke, out var target))
                {
                    return false;
                }

                var data = input.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings([state, result, .. data]) || !MatchesVariables(notice.Items, data)
                    || !MatchesVariables(invoke.Arguments.Skip(1).ToArray(), data))
                {
                    return false;
                }

                if (!groups.TryGetValue(input.Items.Count, out var rows))
                {
                    groups.Add(input.Items.Count, rows = new(AtomDispatchOrder));
                }
                if (!rows.TryAdd(selector, new(
                    selector,
                    notice,
                    initial,
                    read,
                    invoke with { Module = target }
                )))
                {
                    return false;
                }
            }

            if (groups.Count < 2 || groups.Values.Any(entries => entries.Count < 2))
            {
                return false;
            }

            // Keep the input state in the highest slot. The same record
            // proof then covers the second projection across both effects.
            int failure = owner.nextLabel - 2;
            var blocks = groups.Reverse().Select(group =>
                (Width: group.Key, Start: Label(), Arms: group.Value.Values.Reverse().Select(row => (Row: row, Target: Label())).ToArray())
            ).ToArray();
            var errors = blocks.SelectMany(group => group.Arms).ToDictionary(arm => arm.Target, _ => Label());
            owner.EmitTupleArityDispatch(failure, blocks.Reverse().Select(group => (group.Width, group.Start)).ToArray());
            foreach (var (width, start, arms) in blocks)
            {
                Mark(start);
                for (int i = 0; i < width; i++)
                {
                    owner.EmitTuplePart(0, i, i + 2);
                }
                EmitAtomMatrixSelection(2, failure, arms.Reverse().Select(arm => (arm.Row.Selector, arm.Target)));
                foreach (var (row, target) in arms)
                {
                    Mark(target);
                    owner.EmitRecordTest(
                        errors[target],
                        XRegisterTag,
                        1,
                        Term.A(row.First.Name),
                        row.First.Arity
                    );
                    EmitFrameAllocation(width + 2, width);
                    int count = width - 1;
                    for (int i = 0; i < count; i++)
                    {
                        SaveOutgoingX(i + 3, i);
                    }
                    SaveOutgoingX(1, count);
                    owner.EmitTuplePart(1, row.First.Index, 1);
                    var at = EmitNoticeHeader(row.Notice, location);
                    EmitOwnedRecordHeap(count * ConsHeapWords, 1);
                    for (int i = count - 1; i >= 0; i--)
                    {
                        EmitBranchCons(() => owner.Operand(YRegisterTag, i), i == count - 1 ? null : 1, i == 0 ? 2 : 1);
                    }
                    owner.EmitConstant(row.Notice.Format, 1);
                    at = EmitBranchCall(row.Notice.Sink, at);
                    EmitSavedRecordField(count, row.Second.Index, 0);
                    for (int i = 0; i < count; i++)
                    {
                        ReloadOutgoingY(i, i + 1);
                    }
                    EmitRangeTrim(count, 1);
                    EmitBranchCall(row.Invoke, at);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                }
            }
            foreach (var (row, target) in blocks.SelectMany(group => group.Arms))
            {
                EmitProjectionRecordError(row.First, 1, errors[target]);
            }

            return true;
        }
    }
}
