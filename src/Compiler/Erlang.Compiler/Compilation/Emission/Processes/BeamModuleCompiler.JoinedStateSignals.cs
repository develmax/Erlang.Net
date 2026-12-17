using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadJoinedSignalRows(IReadOnlyList<Clause> rows)
        {
            if (rows.Count < 2 || rows[^1] is not { Patterns: [_, Erlang.Pattern.Variable ignore, Erlang.Pattern.Variable input], Body: var result }
                || !BindRequestNames(new(StringComparer.Ordinal), ignore, input)
                || !AttributeLiteral.TryNormalizeConstant(result, out var otherwise))
            {
                return null;
            }

            if (rows.Count == 2 && rows[0].Patterns[1] is Erlang.Pattern.Literal { Value: Atom key })
            {
                return ReadUpdatedSignal(rows[0], key, otherwise);
            }

            var branches = new Dictionary<int, Action<int>>();
            foreach (var row in rows.SkipLast(1))
            {
                if (row.Patterns[1] is not Erlang.Pattern.Tuple tuple || ReadJoinedSignal(row, tuple) is not { } emit
                    || !branches.TryAdd(tuple.Items.Count, emit))
                {
                    return null;
                }
            }

            if (branches.Count < 2)
            {
                return null;
            }

            return () =>
            {
                int skip = Label();
                var order = branches.OrderByDescending(p => p.Key).Select(p => (Width: p.Key, Start: Label(), Emit: p.Value)).ToArray();
                owner.EmitTupleArityDispatch(skip, order.Reverse().Select(p => (p.Width, p.Start)).ToArray(), 1);
                foreach (var branch in order)
                {
                    Mark(branch.Start);
                    branch.Emit(skip);
                }

                Mark(skip);
                owner.EmitLiteralReturn(otherwise);
            };
        }

        private sealed record SignalState(
            Atom Tag,
            Atom Key,
            Expr Value,
            Term Suffix
        );

        private static SignalState? ReadSignalState(Expr expression, string source) =>
            expression is Expr.Tuple
            {
                Items: [
                    Expr.Literal { Value: Atom tag },
                    Expr.Map { Base: Expr.Variable original, Fields: [{ Exact: false, Key: Expr.Literal { Value: Atom key }, Value: var value }] },
                    var last
                ]
            } && source == original.Name && AttributeLiteral.TryNormalizeConstant(last, out var suffix)
                ? new(
                    tag,
                    key,
                    value,
                    suffix
                )
                : null;

        private void EmitSignalState(SignalState result, Term? fixedValue)
        {
            EmitMapInstruction(
                false,
                0,
                0,
                fixedValue is null ? 1 : 0,
                1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(result.Key);
            if (fixedValue is null)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.LiteralOperand(fixedValue);
            }

            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(result.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(result.Suffix);
            owner.EmitFrameReturn(1);
        }

        private Action? ReadUpdatedSignal(Clause row, Atom key, Term fallback)
        {
            if (row.Patterns[2] is not AliasPattern alias || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not MapPattern map || ReadAtomMapFields(map) is not [var a, var b]
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Call effect,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            DynamicRemote: false, Module: not null,
                            Arguments: [
                                    Expr.Variable timeout,
                                    Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments.Count: 0 } self,
                                    Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable data] }
                                ]
                        } send
                    }, var last
                    ]
                }
                || !DistinctBindings(
                    state,
                    a.Variable,
                    b.Variable,
                    result
                ) || !MatchesVariables(effect.Arguments, state)
                || !TryResolveOrdinaryCallTarget(effect, out var module) || !owner.ResolvesErlangBif(self)
                || ReadSignalState(last, state.Name) is not { Value: Expr.Variable returned } update || returned.Name != result.Name)
            {
                return null;
            }

            if (a.Variable.Name != timeout.Name)
            {
                (a, b) = (b, a);
            }

            if (a.Variable.Name != timeout.Name || b.Variable.Name != data.Name)
            {
                return null;
            }

            return () =>
            {
                int skip = Label();
                owner.EmitAtomTest(1, key.Name, skip);
                EmitMapTypeTest(2, skip);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    skip,
                    (a.Key, XRegisterTag, 0),
                    (b.Key, XRegisterTag, 1)
                );
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(2, 2);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(effect with { Module = module }, location);
                EmitOwnedRecordHeap(3, 0);
                EmitReceiverSelf(1);
                owner.EmitTupleHeader(XRegisterTag, 2, 2);
                owner.LiteralOperand(tag.Value);
                owner.Operand(YRegisterTag, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(2, 1);
                EmitBranchCall(send, at);
                EmitSignalState(update, null);
                Mark(skip);
                owner.EmitLiteralReturn(fallback);
            };
        }

        private Action<int>? ReadJoinedSignal(Clause row, Erlang.Pattern.Tuple tuple)
        {
            if (ReadAliasedMapCell(row.Patterns[2]) is not { } column
                || tuple.Items.Count < 2 || tuple.Items[0] is not Erlang.Pattern.Literal { Value: Atom })
            {
                return null;
            }

            var bound = new HashSet<string>([column.Map.Name], StringComparer.Ordinal);
            var literalChecks = new List<(int Field, Atom Expected)>();
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Erlang.Pattern.Literal { Value: Atom expected })
                {
                    literalChecks.Add((i, expected));
                }
                else if (tuple.Items[i] is Erlang.Pattern.Variable variable && BindRequestNames(bound, variable))
                {
                    if (!IsWildcard(variable))
                    {
                        fields.Add(variable.Name, i);
                    }
                }
                else
                {
                    return null;
                }
            }

            if (!fields.TryGetValue(column.Value.Name, out int index))
            {
                return null;
            }

            fields.Remove(column.Value.Name);
            var action = ReadSignalBody(row.Body, column.Map, fields);
            if (action is null)
            {
                return null;
            }

            return skip =>
            {
                foreach (var (field, atom) in literalChecks)
                {
                    owner.EmitTuplePart(1, field, 0);
                    owner.EmitAtomTest(0, atom.Name, skip);
                }

                EmitMapTypeTest(2, skip);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    skip,
                    (column.Key, XRegisterTag, 0)
                );
                int destination = fields.Count == 0 ? 1 : 3;
                owner.EmitTuplePart(1, index, destination);
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, destination);
                action();
            };
        }

        private Action? ReadSignalBody(Expr body, Erlang.Pattern.Variable map, Dictionary<string, int> fields)
        {
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable test, Right: Expr.Literal skip
                            },
                            Body: Expr.Call perform
                        },
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable other, Right: Expr.Literal equal
                            },
                            Body: Expr.Literal
                        }
                            ]
                    },
                        var result
                    ]
                }
                && fields.TryGetValue(test.Name, out int index) && other.Name == test.Name && equal.Value.Equals(skip.Value)
                && MatchesVariables(perform.Arguments, map) && TryResolveOrdinaryCallTarget(perform, out var target)
                && AttributeLiteral.TryNormalizeConstant(result, out var done))
            {
                return () =>
                {
                    int finish = Label();
                    EmitFrameAllocation(3, 0);
                    owner.EmitTuplePart(1, index, 0);
                    owner.Op(ExactNotEqualTest, LabelTag, finish);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(skip.Value);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitBranchCall(perform with { Module = target }, location);
                    Mark(finish);
                    owner.EmitConstant(done, 0);
                    owner.EmitFrameReturn(0);
                };
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom call }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments.Count: 0 } self, var arg]
                            } effect
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ignored }], Body: Expr.Literal }
                            ]
                    }, var next
                    ]
                }
                || call.Equals(ignored) || !MatchesVariables(read.Arguments, map)
                || !HasOrdinaryClosedTryTarget(read) || !HasExhaustiveLiteralResults(read, [call, ignored])
                || !owner.ResolvesErlangBif(self) || !AttributeLiteral.TryNormalizeConstant(arg, out var argument)
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || ReadSignalState(next, map.Name) is not { } update || !AttributeLiteral.TryNormalizeConstant(update.Value, out var fixedValue))
            {
                return null;
            }

            return () =>
            {
                int finish = Label();
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(read, location);
                owner.Op(ExactNotEqualTest, LabelTag, finish);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(ignored);
                EmitReceiverSelf(0);
                owner.EmitConstant(argument, 1);
                EmitBranchCall(effect with { Module = module }, at);
                Mark(finish);
                EmitSignalState(update, fixedValue);
            };
        }
    }
}
