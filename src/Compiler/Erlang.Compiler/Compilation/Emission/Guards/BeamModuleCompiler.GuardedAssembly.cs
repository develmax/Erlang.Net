using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The tuple remains live only on the right edge of orelse. Reuse
        // its fields for comparisons and its slots for the boolean and
        // subsequent builder, without retaining the tuple in another slot.
        private bool TryEmitGuardedAssembly(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable initial, Value: Expr.Call
                            { Arguments: [var keyValue, Expr.Variable input] } resolve
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.Call open },
                    Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call { Arguments: [var seed] } create },
                    Expr.Call attach,
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable tuple, Value: Expr.Tuple
                            {
                                Items: [
                        Expr.Call { Arguments: [var firstOperand] } first,
                        Expr.Call { Arguments: [var secondOperand] } second,
                        Expr.Call { Arguments: [var lastOperand] } last]
                            }
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable decision, Value: Expr.Case
                            {
                                Value: Expr.Variable test, Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, var skip] }],
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.AndAlso,
                                        Left: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable a, Right: Expr.Literal minimum },
                                        Right: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable b, Right: Expr.Literal threshold } comparison
                                    },
                                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                                },
                                { Guard: null, Patterns: [var any], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } }]
                            }
                        },
                    Expr.Binary
                        {
                            Operator: ErlangOperators.OrElse, Left: Expr.Variable enabled, Right: Expr.Call
                            { Arguments: [Expr.Variable log, Expr.Literal message, Expr.List { Tail: null, Items: [Expr.Variable details] }] } report
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable child, Value: Expr.Call
                            { Arguments: [Expr.Variable parent, var mode, var title] } build
                        },
                    Expr.Call { Arguments: [Expr.Variable recipient, Expr.Call { Arguments: [var size] } prepare] } setup,
                    Expr.Call { Arguments: [Expr.Variable ownerValue, Expr.Variable linked, var metadata] } register,
                    Expr.Match { Pattern: Erlang.Pattern.Variable fixedRows, Value: var rows },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Value: Expr.Call { Module: null, DynamicRemote: false } factory
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable leaf, Value: Expr.Call
                            { Arguments: [Expr.Variable container, var identifier, var style] } add
                        },
                    Expr.Call { Arguments: [Expr.Call read, Expr.Variable saved] } bind,
                    Expr.Match { Pattern: Erlang.Pattern.Variable selected, Value: Expr.Call project },
                    .., Expr.Tuple { Items: [Expr.Variable returned, Expr.RecordConstruction { Wildcard: null } record] }
                ]
                    } sequence
                }]
                || !DistinctBindings(
                    source,
                    initial,
                    target,
                    context,
                    tuple,
                    decision,
                    child,
                    fixedRows,
                    left,
                    right,
                    leaf,
                    selected,
                    x,
                    y
                )
                || !IsWildcard(any) || !IsWildcard(skip) || x.Name != a.Name || y.Name != b.Name
                || source.Name != input.Name || !MatchesVariables(open.Arguments, initial)
                || !MatchesVariables(attach.Arguments, target, context) || test.Name != tuple.Name
                || enabled.Name != decision.Name || log.Name != source.Name || details.Name != tuple.Name
                || parent.Name != target.Name || recipient.Name != child.Name || linked.Name != child.Name || ownerValue.Name != context.Name
                || !MatchesVariables(
                    factory.Arguments,
                    child,
                    fixedRows,
                    decision
                )
                || !(owner.layoutProbeSource ?? owner).mappedEffects.TryGetValue((factory.Function, factory.Arguments.Count), out var family)
                || family.Recur.Function != factory.Function
                || !HasOrdinaryClosedTryTarget(factory) || container.Name != child.Name || !MatchesVariables(read.Arguments, child)
                || saved.Name != leaf.Name || !MatchesVariables(project.Arguments, leaf) || returned.Name != target.Name
                || !TryFoldSourceConstant(keyValue, out var key) || !TryFoldSourceConstant(seed, out var setting)
                || !TryFoldSourceConstant(firstOperand, out var firstKey) || !TryFoldSourceConstant(secondOperand, out var secondKey)
                || !TryFoldSourceConstant(lastOperand, out var lastKey) || !TryFoldSourceConstant(mode, out var kind)
                || !TryFoldSourceConstant(title, out var name) || !TryFoldSourceConstant(size, out var scale)
                || !TryFoldSourceConstant(metadata, out var data) || !TryFoldSourceConstant(rows, out var values)
                || !TryFoldSourceConstant(identifier, out var id) || !TryFoldSourceConstant(style, out var options)
                || !BindColumnCall(ref resolve) || !BindColumnCall(ref open) || !BindColumnCall(ref create)
                || !BindColumnCall(ref attach) || !BindColumnCall(ref first) || !BindColumnCall(ref second) || !BindColumnCall(ref last)
                || !BindColumnCall(ref report) || !BindColumnCall(ref build) || !BindColumnCall(ref prepare) || !BindColumnCall(ref setup)
                || !BindColumnCall(ref register) || !BindColumnCall(ref add) || !BindColumnCall(ref read) || !BindColumnCall(ref bind)
                || !BindColumnCall(ref project))
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, bool LastContext, List<(int, Term)> Literals)>();
            foreach (var stage in sequence.Items.Skip(15).SkipLast(1))
            {
                if (stage is not Expr.Call { Arguments: [Expr.Variable receiver, ..] } call || !BindColumnCall(ref call)
                    || receiver.Name != target.Name && receiver.Name != context.Name)
                {
                    return false;
                }

                var literals = new List<(int, Term)>();
                foreach (var operand in call.Arguments.Skip(1))
                {
                    if (!TryFoldSourceConstant(operand, out var literal))
                    {
                        return false;
                    }

                    literals.Add((literals.Count + 1, literal));
                }
                effects.Add((call, receiver.Name == context.Name, literals));
            }

            if (effects.Count(e => e.LastContext) != 1)
            {
                return false;
            }

            var result = RecordExpressions.Create(record);
            var fields = new Dictionary<string, (int Tag, int Index)>(StringComparer.Ordinal)
            {
                [left.Name] = (XRegisterTag, 0),
                [right.Name] = (XRegisterTag, 1),
                [source.Name] = (YRegisterTag, 3),
                [target.Name] = (YRegisterTag, 2),
                [selected.Name] = (YRegisterTag, 1)
            };
            if (result.Items.Any(field => field is not Expr.Literal && (field is not Expr.Variable v || !fields.ContainsKey(v.Name))))
            {
                return false;
            }

            EmitFrameAllocation(1, 5);
            EmitFrameInitialization(0, 4);
            SaveOutgoingX(0, 4);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key, 0);
            var at = EmitBranchCall(resolve, location);
            at = EmitBranchCall(open, at);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(setting, 0);
            at = EmitBranchCall(create, at);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(attach, at);

            int failed = Label();
            int joined = Label();
            int enabledBranch = Label();
            owner.EmitConstant(firstKey, 0);
            at = EmitBranchCall(first, at);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(secondKey, 0);
            at = EmitBranchCall(second, at);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(lastKey, 0);
            at = EmitBranchCall(last, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTagMatchTuple(
                0,
                (YRegisterTag, 1),
                (YRegisterTag, 0),
                (XRegisterTag, 0)
            );
            owner.Op(IsGreaterOrEqual, LabelTag, failed);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(minimum.Value);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, comparison.Operator, 2));
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(threshold.Value);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(1, 1);
            JumpTo(joined);
            Mark(failed);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 1, YRegisterTag);
            Mark(joined);
            owner.Op(ExactNotEqualTest, LabelTag, enabledBranch);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            owner.EmitConstant(message.Value, 1);
            owner.EmitSlotKills([0]);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(report, at);
            Mark(enabledBranch);

            owner.EmitOrderedTailMoves([], [(1, kind), (2, name)], [(0, 3)]);
            at = EmitBranchCall(build, location);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(scale, 0);
            at = EmitBranchCall(prepare, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(setup, at);
            owner.EmitOrderedTailMoves([], [(2, data)], [(0, 2), (1, 0)]);
            at = EmitBranchCall(register, at);
            owner.EmitOrderedTailMoves(
                [],
                [(1, values)],
                [(0, 0), (2, 1)],
                [1]
            );
            at = EmitBranchCall(factory, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 1);
            owner.EmitOrderedTailMoves([(0, 1)], [(1, id), (2, options)]);
            at = EmitBranchCall(add, at);
            at = EmitReusedContextLookup(
                0,
                read,
                bind,
                project,
                at
            );
            SaveOutgoingX(0, 0);

            bool trimmed = false;
            foreach (var effect in effects)
            {
                int slot = effect.LastContext || trimmed ? 2 : 3;
                if (effect.Literals.Count == 1)
                {
                    ReloadOutgoingY(slot, 0);
                    owner.EmitConstant(effect.Literals[0].Item2, 1);
                }
                else
                {
                    owner.EmitOrderedTailMoves([], effect.Literals, [(0, slot)]);
                }
                if (effect.LastContext)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(1, 4);
                    trimmed = true;
                }
                at = EmitBranchCall(effect.Call, at);
            }

            EmitOwnedRecordHeap(result.Items.Count + 4, 0);
            owner.EmitTuplePart(
                0,
                0,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (var field in result.Items)
            {
                if (field is Expr.Literal constant)
                {
                    owner.LiteralOperand(constant.Value);
                }
                else
                {
                    var operand = fields[((Expr.Variable)field).Name];
                    owner.Operand(operand.Tag, operand.Index);
                }
            }
            owner.EmitTagMatchTuple(0, (YRegisterTag, 2), (XRegisterTag, 0));
            owner.EmitFrameReturn(4);

            return true;
        }
    }
}
