using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A list-argument gate consumes all but two values. Its success
        // path obtains a key by unwrapping a singleton or converting the
        // original list. Keep X0 intact until both singleton tests pass.
        private Action<List<(int Label, BeamSourceLocation Location)>>? ReadEntryListKeyGate(
            Expr body,
            string[] parameters
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Variable callback, Expr.List { Items: { Count: > 0 } args, Tail: null }]
                    } gate,
                    Clauses: [
                    {
                        Guard: null, Patterns: [var success], Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: var pattern, Value: Expr.Call { Arguments: [Expr.Variable context] } read
                            } match,
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable key,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Variable info, Expr.Variable index] } split,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.List
                                        {
                                            Items: [Erlang.Pattern.Variable item], Tail: null
                                        }],
                                        Body: Expr.Variable single
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable all],
                                        Body: Expr.Call convert
                                    }]
                                }
                            },
                                    Expr.Call
                            {
                                Arguments: [Expr.Tuple { Items: [Expr.Variable parent, Expr.Variable selected] }]
                            } effect,
                                    var last]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable returned }]
                }
                || !BindColumnCall(ref gate) || !BindColumnCall(ref read)
                || !BindColumnCall(ref split) || !BindColumnCall(ref convert) || !BindColumnCall(ref effect)
                || ReadClosedTuplePatternLiteral(success) is not { } accepted || !TryFoldSourceConstant(last, out var final)
                || error.Name != returned.Name || item.Name != single.Name || !MatchesVariables(convert.Arguments, all)
                || context.Name != parent.Name || selected.Name != key.Name
                || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(info.Name, out int field))
            {
                return null;
            }

            var bound = parameters.ToHashSet(StringComparer.Ordinal);
            var data = new Erlang.Pattern.Variable(info.Name);
            if (parameters.Length >= FirstReservedXRegister || parameters.Length == 0 || parameters[0] != context.Name
                || !DistinctBindings(data, key) || !DistinctBindings(data, item) || !DistinctBindings(data, all)
                || !DistinctBindings(error)
                || new[] { data, key, item, all, error }.Any(value => bound.Contains(value.Name)))
            {
                return null;
            }

            int source = Array.IndexOf(parameters, index.Name);
            int receiver = Array.IndexOf(parameters, callback.Name);
            if (source <= 0 || receiver <= 1 || parameters[source] == VariableScopeNames.Wildcard
                || parameters[receiver] == VariableScopeNames.Wildcard || context.Name == VariableScopeNames.Wildcard)
            {
                return null;
            }

            int live = Math.Max(source, receiver) + 1;
            var cells = new List<Action>();
            foreach (var cell in args)
            {
                if (cell is Expr.Variable variable)
                {
                    int input = Array.IndexOf(parameters, variable.Name);
                    if (input < 0 || variable.Name == VariableScopeNames.Wildcard)
                    {
                        return null;
                    }

                    live = Math.Max(live, input + 1);
                    cells.Add(input == 0
                        ? () => owner.Operand(YRegisterTag, 1)
                        : () => owner.Operand(XRegisterTag, input));
                }
                else if (TryFoldSourceConstant(cell, out var value))
                {
                    cells.Add(() => owner.LiteralOperand(value));
                }
                else
                {
                    return null;
                }
            }

            return failures =>
            {
                int fallback = Label();
                int join = Label();
                int declined = Label();
                int invalid = Label();
                EmitFrameAllocation(live, 2, cells.Count * ConsHeapWords);
                SaveOutgoingX(source, 0);
                SaveOutgoingX(0, 1);
                for (int i = cells.Count - 1; i >= 0; i--)
                {
                    EmitBranchCons(cells[i], i == cells.Count - 1 ? null : 0, i == 0 ? 1 : 0);
                }

                owner.MoveToX0(XRegisterTag, receiver);
                var at = EmitBranchCall(gate, location);
                EmitColumnComparison(0, accepted, declined);

                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(read, at);
                owner.EmitRecordTest(
                    invalid,
                    XRegisterTag,
                    0,
                    record.Tag,
                    record.Count
                );
                owner.EmitTuplePart(0, field, 0);
                ReloadOutgoingY(0, 1);
                owner.EmitSlotKills([0]);
                at = EmitBranchCall(split, at);

                owner.EmitNonemptyList(0, fallback);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitNilTest(XRegisterTag, 2, fallback);
                owner.MoveToX0(XRegisterTag, 1);
                JumpTo(join);
                Mark(fallback);
                at = EmitBranchCall(convert, at);
                Mark(join);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                EmitRangeTrim(2, 0);
                EmitBranchCall(effect, at);
                owner.EmitConstant(final, 0);
                owner.EmitFrameReturn(0);
                Mark(declined);
                owner.EmitFrameReturn(2);

                var line = match.SourceLine > 0
                    ? new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine)
                    : CallLocation(read, location);
                failures.Add((invalid, line));
            };
        }

        private bool TryEmitEntryListKeyGate(
            Expr body,
            string[] parameters,
            List<(int Label, BeamSourceLocation Location)> failures
        )
        {
            if (ReadEntryListKeyGate(body, parameters) is not { } emit)
            {
                return false;
            }

            emit(failures);

            return true;
        }
    }
}
