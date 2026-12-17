using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Each arm gets independent bindings for the same fields. Only
        // the payload columns used by either continuation cross a call.
        private static (Atom Tag, Atom Mode, Erlang.Pattern.Variable Map, Erlang.Pattern.Variable Items)?
            ReadModeColumns(Clause row, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable[] bound)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable map, var skip,
                            Erlang.Pattern.Variable items]
                    }], Guard: { } guard
                }
                || ReadSelectorAtom(guard, mode) is not { } key || !DistinctBindings([.. bound, map, items])
                || !IndependentVariables([skip], [.. bound, map, items]))
            {
                return null;
            }

            return (tag, key, map, items);
        }

        private bool TryEmitGuardedOutcomeMap(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: { } atomGuard, Patterns: [Erlang.Pattern.Variable atom, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Call
                    {
                        Arguments: [
                            Expr.List { Items: [Expr.Variable wrapped], Tail: null }, Expr.Variable nextA, Expr.Variable nextB
                        ]
                    } singleton
                },
                {
                    Guard: { } listGuard, Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable extra, Erlang.Pattern.Variable mode],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable options, Value: Expr.Map { Base: null } map },
                            Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable head, .., Expr.Variable config] } acquire,
                            Clauses: [
                            {
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call { Arguments.Count: 0 } create },
                                                Expr.Call { Arguments: [Expr.Call convert, ..] } forward
                                            ]
                                }
                            } run,
                            {
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Literal { Value: Integer expected },
                                        Value: Expr.Call { Function: AutoImportNames.MapSize } measure
                                    } check,
                                                Expr.Tuple { Items: [Expr.Literal { Value: Atom yes }, Expr.Call finish] }
                                            ]
                                }
                            } verify,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom miss }, Erlang.Pattern.Variable reason,
                                                Erlang.Pattern.Variable failed]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [var discard,
                                                Expr.Tuple { Items: [Expr.Literal { Value: Atom no }, Expr.Variable retained] }]
                                }
                            }
                                ]
                        } decision
                        ]
                    }
                }]
                || !DistinctBindings(atom, a, b) || !DistinctBindings(
                    list,
                    extra,
                    mode,
                    options,
                    reason,
                    failed
                )
                || !IsDirectStateBif(atomGuard, AutoImportNames.IsAtom, atom.Name)
                || !IsDirectStateBif(listGuard, AutoImportNames.IsList, list.Name)
                || wrapped.Name != atom.Name || nextA.Name != a.Name || nextB.Name != b.Name
                || !BindActionCall(ref singleton) || head.Name != list.Name || config.Name != options.Name
                || !HasOrdinaryClosedTryTarget(acquire) || acquire.Arguments.Count >= FirstReservedXRegister
                || forward.Arguments.Count >= FirstReservedXRegister
                || ReadModeColumns(run, mode, [list, extra, mode, options]) is not { } start
                || ReadModeColumns(verify, mode, [list, extra, mode, options]) is not { } end
                || start.Mode.Equals(end.Mode) || !start.Tag.Equals(end.Tag)
                || !DistinctBindings(
                    list,
                    extra,
                    mode,
                    options,
                    start.Map,
                    start.Items,
                    context
                )
                || !BindActionCall(ref create) || !MatchesVariables(convert.Arguments, start.Map) || !BindActionCall(ref convert)
                || ReadEntryCall(
                    forward,
                    [],
                    [start.Items.Name, context.Name, extra.Name],
                    preparedOperand: 0
                ) is not { } next
                || !MatchesVariables(measure.Arguments, end.Map) || !owner.ResolvesErlangBif(measure)
                || !MatchesVariables(finish.Arguments, end.Items) || !BindActionCall(ref finish)
                || retained.Name != reason.Name || UnwrapWildcardMatch(discard) is not Expr.Call cleanup
                || !MatchesVariables(cleanup.Arguments, failed) || !BindActionCall(ref cleanup))
            {
                return false;
            }

            var producer = (acquire.Function, acquire.Arguments.Count);
            var arguments = acquire.Arguments.ToArray();
            arguments[^1] = map;
            if (ReadCallArgumentConstructions(
                arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [list.Name] = 0, [extra.Name] = 1, [mode.Name] = 2 },
                allowMap: true
            ) is not { Constructions: [{ MapLive: 3 }], Live: 3 } prepared
                || owner.ReadOutcomeRows() is not { } facts || !facts.ReturnsOnlyRows(producer, (4, start.Tag), (3, miss))
                || !facts.ReturnsMapField(producer, 4, 1))
            {
                return false;
            }

            int many = Label();
            int dispatch = Label();
            int rejected = Label();
            int invalid = Label();
            int badCase = Label();
            EmitProjectionTest(IsAtom, 0, many);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitPreparedTail(singleton, location);
            Mark(many);
            EmitProjectionTest(IsList, 0, failure);
            EmitGeneralFrame(3, 2, 4);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            EmitCallArgumentConstructions(prepared, -1);
            var at = EmitBranchCall(acquire, location);
            owner.EmitKnownTupleArities(badCase, [(3, rejected), (4, dispatch)]);
            Mark(dispatch);
            EmitRangeProjection(0, 1, 1);
            EmitRangeProjection(0, 3, 0);
            var branches = new[] { start.Mode, end.Mode }.OrderBy(item => item, MapKeyOrder).ToArray();
            var targets = branches.Reverse().ToDictionary(key => key, _ => Label());
            owner.Op(SelectValue, YRegisterTag, 2);
            owner.EmitMembershipSelectTable(badCase, branches.Select(key => ((Term)key, targets[key])).ToArray());
            foreach (var key in branches.Reverse())
            {
                Mark(targets[key]);
                if (key.Equals(end.Mode))
                {
                    owner.EmitCallLine(measure, at);
                    EmitSizeInstruction(measure.Function, 0, 0);
                    owner.EmitTypedRegister(1, MapTypeBits, registerTag: YRegisterTag);
                    owner.Operand(XRegisterTag, 0);
                    owner.Op(ExactEqualTest, LabelTag, invalid);
                    EmitCursorLengthValue(0);
                    owner.LiteralOperand(expected);
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(4, 0);
                    EmitResultAfterAction(
                        finish,
                        yes,
                        false,
                        CallLocation(measure, at)
                    );
                }
                else
                {
                    owner.EmitSlotKills([2]);
                    var started = EmitBranchCall(create, at);
                    SaveOutgoingX(0, 2);
                    ReloadOutgoingY(1, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 3);
                    var converted = EmitBranchCall(convert, started);
                    owner.EmitOrderedTailMoves(next.Moves, next.Constants, next.SavedInputs);
                    EmitPreparedFrameTail(next, converted, 3);
                }
            }

            Mark(rejected);
            EmitRangeProjection(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            EmitRangeTrim(3, 1);
            EmitResultAfterAction(
                cleanup,
                no,
                true,
                at
            );
            EmitColumnMatchFailure(
                invalid,
                check,
                XRegisterTag,
                0
            );
            EmitBinaryCaseFailure(decision, badCase, 0);

            return true;
        }
    }
}
