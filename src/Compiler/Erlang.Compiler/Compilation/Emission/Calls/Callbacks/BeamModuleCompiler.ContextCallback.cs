using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ContextRow(Clause Row, Erlang.Pattern.Variable[] Fields, Erlang.Pattern.Variable State);

        private bool TryEmitContextCallbackMatrix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 3
                || function.Clauses.Count < 4 || owner.receiveScratchRegisters is not null
                || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable sender, Erlang.Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Arguments: [
                            var format, Expr.List { Items: [Expr.Variable item, Expr.Variable source], Tail: null }
                        ]
                        } report,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom status }, Expr.Variable unchanged] }
                    ]
                    }
                } || !DistinctBindings(input, sender, saved) || input.Name != item.Name || sender.Name != source.Name
                || saved.Name != unchanged.Name || !AttributeLiteral.TryNormalizeConstant(format, out var message)
                || !TryResolveOrdinaryCallTarget(report, out var destination))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, List<ContextRow>>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns is not [var selector, _, Erlang.Pattern.Variable state] || IsWildcard(state))
                {
                    return false;
                }

                Atom key;
                int width;
                Erlang.Pattern.Variable[] variables;
                if (selector is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                    && tuple.Items.Count + 3 <= FirstReservedXRegister && IndependentVariables(tuple.Items.Skip(1), state))
                {
                    key = tag;
                    width = tuple.Items.Count;
                    variables = tuple.Items.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
                    if (variables.Length != width - 1 || variables.Any(IsWildcard))
                    {
                        return false;
                    }
                }
                else if (selector is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    key = atom;
                    width = 0;
                    variables = [];
                }
                else
                {
                    return false;
                }

                if (!groups.TryGetValue(width, out var columns))
                {
                    groups.Add(width, columns = new(AtomDispatchOrder));
                }

                if (!columns.TryGetValue(key, out var rows))
                {
                    columns.Add(key, rows = []);
                }

                rows.Add(new(row, variables, state));
            }

            var errors = new List<Action>();
            var actions = new Dictionary<(int, Atom), Action>();
            foreach (var (width, columns) in groups)
            {
                foreach (var (key, rows) in columns)
                {
                    if (ReadContextRows(rows, columns.Count > 1 && width > 0, errors) is not { } emit)
                    {
                        return false;
                    }

                    actions.Add((width, key), emit);
                }
            }

            if (!groups.Remove(0, out var literals) || groups.Count < 2)
            {
                return false;
            }

            int fallback = Label();
            int alternative = Label();
            var labels = groups.Reverse().Select(group => (group.Key, group.Value, Label: Label())).ToArray();
            owner.EmitTupleArityDispatch(fallback, labels.Reverse().Select(group => (group.Key, group.Label)).ToArray(), typeFailure: alternative);
            foreach (var (width, columns, label) in labels)
            {
                Mark(label);
                owner.EmitTuplePart(0, 0, 3);
                if (columns.Count > 1)
                {
                    for (int i = 1; i < width; i++)
                    {
                        owner.EmitTuplePart(0, i, 3 + i);
                    }
                }

                Dispatch(width, columns.Keys, 3);
            }

            Mark(alternative);
            Dispatch(0, literals.Keys, 0);
            Mark(fallback);
            EmitFrameAllocation(3, 1, 2 * ConsHeapWords);
            SaveOutgoingX(2, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(message, 0);
            EmitBranchCall(report with { Module = destination }, location);
            EmitStackPair(status, 0, 1);
            foreach (var emit in errors)
            {
                emit();
            }

            return true;

            void Dispatch(int width, IEnumerable<Atom> keys, int register)
            {
                var choices = keys.Reverse().ToArray();
                if (choices.Length == 1)
                {
                    owner.EmitAtomTest(register, choices[0].Name, fallback);
                    actions[(width, choices[0])]();

                    return;
                }

                var cases = choices.Select(key => (key, Label: Label())).ToArray();
                EmitAtomMatrixSelection(register, fallback, cases.Reverse());
                foreach (var (key, label) in cases)
                {
                    Mark(label);
                    actions[(width, key)]();
                }
            }
        }

        private Action? ReadContextRows(List<ContextRow> rows, bool projected, List<Action> errors)
        {
            if (rows is [var guarded, var fallback])
            {
                return projected ? ReadContextGuard(guarded, fallback) : null;
            }

            if (rows is not [{ Row: { Guard: null, Patterns: [_, Erlang.Pattern.Variable unused, _] } row, Fields: var fields, State: var state }]
                || !DistinctBindings([unused, state, .. fields]))
            {
                return null;
            }

            if (row.Body is Expr.Tuple { Items: [Expr.Literal reply, Expr.Call call, Expr.Variable kept] }
                && kept.Name == state.Name && MatchesVariables(call.Arguments, fields)
                && TryResolveOrdinaryCallTarget(call, out var target))
            {
                return () =>
                {
                    int count = fields.Length;
                    EmitFrameAllocation(projected ? 4 + count : 3, 1);
                    SaveOutgoingX(2, 0);
                    var moves = new List<(int Destination, int Source)>();
                    for (int i = 0; i < count; i++)
                    {
                        int register = projected ? 4 + i : i == count - 1 ? 0 : 1 + i;
                        if (!projected)
                        {
                            owner.EmitTuplePart(0, i + 1, register);
                        }

                        if (i != register)
                        {
                            moves.Add((i, register));
                        }
                    }

                    owner.EmitOrderedTailMoves(moves, []);
                    EmitBranchCall(call with { Module = target }, location);
                    EmitStateReply(
                        reply.Value,
                        1,
                        4,
                        updated: false
                    );
                };
            }

            if (row.Body is Expr.Tuple { Items: [.., Expr.Variable same] } result && same.Name == state.Name
                && result.Items.SkipLast(1).All(item => item is Expr.Literal))
            {
                return () =>
                {
                    EmitOwnedRecordHeap(result.Items.Count + 1, 3);
                    owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
                    foreach (var literal in result.Items.SkipLast(1).Cast<Expr.Literal>())
                    {
                        owner.LiteralOperand(literal.Value);
                    }

                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(Return);
                };
            }

            return projected ? null : ReadNestedContextAction(
                row.Body,
                fields,
                state,
                unused,
                errors
            );
        }

        private Action? ReadContextGuard(ContextRow guarded, ContextRow fallback)
        {
            var (row, fields, state) = guarded;
            if (fields.Length is 0 or > 3 || row.Guard is null || !IsDirectStateBif(row.Guard, AutoImportNames.IsList, fields[^1].Name)
                || row.Patterns[1] is not AliasPattern alias || !TryReadPatternAlias(alias, out var name, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }
                || !DistinctBindings([name, first, second, state, .. fields])
                || row.Body is not Expr.Tuple { Items: [Expr.Literal reply, Expr.Call call, Expr.Variable kept] }
                || kept.Name != state.Name || !MatchesVariables(call.Arguments, [first, .. fields])
                || !TryResolveOrdinaryCallTarget(call, out var target)
                || fallback.Row is not
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Variable skip, _],
                    Body: Expr.Tuple { Items: [Expr.Literal other, var reason, Expr.Variable last] }
                }
                || !DistinctBindings([skip, fallback.State, .. fallback.Fields]) || last.Name != fallback.State.Name
                || !AttributeLiteral.TryNormalizeConstant(reason, out var failure))
            {
                return null;
            }

            return () =>
            {
                int fail = Label();
                EmitTupleArityGuard(1, 2, fail);
                owner.Op(IsList, LabelTag, fail);
                owner.Operand(XRegisterTag, fields.Length + 3);
                EmitFrameAllocation(fields.Length + 4, 1);
                SaveOutgoingX(2, 0);
                owner.EmitTuplePart(1, 0, 0);
                for (int i = fields.Length; i > 0; i--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 3,
                        XRegisterTag,
                        i
                    );
                }

                EmitBranchCall(call with { Module = target }, location);
                EmitStateReply(
                    reply.Value,
                    1,
                    4,
                    updated: false
                );
                Mark(fail);
                EmitOwnedRecordHeap(4, 3);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(other.Value);
                owner.LiteralOperand(failure);
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(Return);
            };
        }

        private sealed record PairedStage(
            Expr.Case Decision,
            Expr.Call Invoke,
            int Input,
            int Tail,
            Term[] Prefix,
            Atom Success,
            Atom Failure,
            Erlang.Pattern.Variable Handle,
            Expr.Match Binding,
            Expr.Call Release
        );

        private PairedStage? ReadPairedStage(
            Expr.Case choice,
            Erlang.Pattern.Variable[] fields,
            HashSet<string> bound
        )
        {
            if (choice is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input, Expr.List { Items.Count: > 0, Tail: Expr.Variable tail } options] } open,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable handle
                            ]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable result } binding,
                                Expr.Call release, Expr.Variable carried
                            ]
                        }
                    },
                    {
                        Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable unchanged
                    }
                    ]
                }
                || !TryReadPatternAlias(alias, out var error, out var shape) || IsWildcard(error)
                || bound.Contains(error.Name) || error.Name != unchanged.Name
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failure }, var ignored] }
                || !IsEffectWildcard(ignored) || failure.Equals(success) || !BindOnce(bound, handle, result)
                || carried.Name != result.Name || !MatchesVariables(release.Arguments, handle)
                || !TryResolveOrdinaryCallTarget(open, out var module) || !TryResolveOrdinaryCallTarget(release, out var cleanup))
            {
                return null;
            }

            int first = Array.FindIndex(fields, field => field.Name == input.Name);
            int rest = Array.FindIndex(fields, field => field.Name == tail.Name);
            if (first < 0 || rest < 0)
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var item in options.Items)
            {
                if (!AttributeLiteral.TryNormalizeConstant(item, out var value))
                {
                    return null;
                }

                prefix.Add(value);
            }

            return new(
                choice,
                open with { Module = module },
                first + 1,
                rest + 1,
                prefix.ToArray(),
                success,
                failure,
                handle,
                binding,
                release with { Module = cleanup }
            );
        }

        private Action? ReadNestedContextAction(
            Expr body,
            Erlang.Pattern.Variable[] fields,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable sender,
            List<Action> errors
        )
        {
            var bound = fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable answer, Value: Expr.Case initial },
                Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable returned, Expr.Variable kept] }
            ]
                } || !BindOnce(
                    bound,
                    state,
                    sender,
                    answer
                )
                || reply.Value is not Atom || returned.Name != answer.Name || kept.Name != state.Name
                || ReadPairedStage(initial, fields, bound) is not { Binding.Value: Expr.Case nested } first
                || ReadPairedStage(nested, fields, bound) is not { Binding.Value: Expr.Call invoke } second
                || invoke.Arguments is not [Expr.Variable left, Expr.Variable right, ..]
                || left.Name != first.Handle.Name || right.Name != second.Handle.Name
                || !TryResolveOrdinaryCallTarget(invoke, out var target))
            {
                return null;
            }

            var extra = new List<int>();
            foreach (var argument in invoke.Arguments.Skip(2))
            {
                int index = argument is Expr.Variable variable ? Array.FindIndex(fields, field => field.Name == variable.Name) : -1;
                if (index < 0)
                {
                    return null;
                }

                extra.Add(index + 1);
            }

            return () =>
            {
                int outerFailure = Label();
                int innerFailure = Label();
                int join = Label();
                int outerError = Label();
                int innerError = Label();
                EmitFrameAllocation(3, 4, ConsHeapWords * first.Prefix.Length);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(2, 2);
                SaveOutgoingX(0, 3);
                var at = Stage(
                    first,
                    false,
                    outerFailure,
                    outerError,
                    location
                );
                var current = Stage(
                    second,
                    true,
                    innerFailure,
                    innerError,
                    at
                );
                owner.Op(GetTupleElement, YRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                for (int i = 0; i < extra.Count; i++)
                {
                    EmitSavedRecordField(3, extra[i], i + 2);
                }

                ReloadOutgoingY(0, 1);
                EmitFrameInitialization(3, 4);
                ReloadOutgoingY(1, 0);
                current = EmitBranchCall(invoke with { Module = target }, current);
                SaveOutgoingX(0, 3);
                ReloadOutgoingY(0, 0);
                EmitFrameInitialization(0, 1);
                EmitBranchCall(second.Release, current);
                owner.Op(Jump, LabelTag, join);
                Mark(innerFailure);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
                Mark(join);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(2, 2);
                EmitBranchCall(first.Release, at);
                Reply(
                    YRegisterTag,
                    1,
                    0,
                    2
                );
                Mark(outerFailure);
                Reply(
                    XRegisterTag,
                    0,
                    2,
                    4
                );
                errors.Add(() =>
                {
                    Mark(innerError);
                    owner.EmitLine(CaseSourceLocation(nested) ?? CallLocation(second.Invoke, at));
                    owner.Op(CaseEnd, YRegisterTag, 0);
                    Mark(outerError);
                    EmitCaseEnd(CaseSourceLocation(initial));
                });

                void Reply(
                    int tag,
                    int result,
                    int retained,
                    int size
                )
                {
                    EmitOwnedRecordHeap(4, tag == XRegisterTag ? 1 : 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(reply.Value);
                    owner.Operand(tag, result);
                    owner.Operand(YRegisterTag, retained);
                    owner.EmitFrameReturn(size);
                }
            };

            BeamSourceLocation Stage(
                PairedStage plan,
                bool inner,
                int failed,
                int error,
                BeamSourceLocation previous
            )
            {
                if (inner)
                {
                    EmitOwnedRecordHeap(ConsHeapWords * plan.Prefix.Length, 0);
                    EmitSavedRecordField(3, plan.Tail, 0);
                }
                else
                {
                    owner.EmitTuplePart(0, plan.Tail, 0);
                }

                for (int i = plan.Prefix.Length - 1; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(plan.Prefix[i]), 0, i == 0 ? 1 : 0);
                }

                EmitSavedRecordField(3, plan.Input, 0);
                var at = EmitBranchCall(plan.Invoke, previous);
                if (inner)
                {
                    SaveOutgoingX(0, 0);
                }

                EmitTupleArityGuard(0, 2, error);
                owner.EmitTuplePart(0, 0, inner ? 0 : 1);
                if (!inner)
                {
                    EmitRangeProjection(0, 1, 1);
                }

                int success = Label();
                var arms = new[] { (plan.Success, success), (plan.Failure, failed) };
                EmitAtomMatrixSelection(inner ? 0 : 1, error, arms.OrderBy(item => item.Item1, AtomDispatchOrder));
                Mark(success);

                return at;
            }
        }
    }
}
