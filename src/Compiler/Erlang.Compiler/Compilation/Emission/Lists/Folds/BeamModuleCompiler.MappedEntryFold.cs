using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Erlang.Pattern.Variable Map, Atom Key, Erlang.Pattern.Variable Value)? ReadAliasedMapCell(Erlang.Pattern pattern)
        {
            if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var input, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable value }] }
                || !DistinctBindings(input, value))
            {
                return null;
            }

            return (input, key, value);
        }

        private bool HasFixedCallResult(Expr.Call call, Func<Expr, bool> test)
        {
            int arity = call.Arguments.Count;
            if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative((call.Function, arity))
                || !localFunctions.TryGetValue((call.Function, arity), out var local))
            {
                return false;
            }

            return local.Clauses.All(row => Safe(row.Body));

            bool Safe(Expr expression) => expression switch
            {
                Expr.Case choice => choice.Clauses.All(row => Safe(row.Body)),
                Expr.If branch => branch.Clauses.All(row => Safe(row.Body)),
                Expr.Sequence { Items: [.., var last] } => Safe(last),
                _ => test(expression)
            };
        }

        private void EmitSavedMapPut(int map, int key)
        {
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.Operand(YRegisterTag, map);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(YRegisterTag, key);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitMappedEntryFold(FunctionDefinition function, int failure)
        {
            if (!owner.CoreMapCallsEnabled || recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, var a, Erlang.Pattern.Literal { Value: Atom match },
                        Erlang.Pattern.Literal { Value: Atom selected }, var b, var shortAlias],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Variable first, Expr.Literal text,
                            Expr.List { Tail: null } args]
                        } shortCall, Expr.Variable unchanged]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, Erlang.Pattern.Variable kind,
                        Erlang.Pattern.Variable operation, Erlang.Pattern.Variable original, var alias], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable group, Value: Expr.Call classify },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable nested, Value: Expr.Call
                                {
                                    DynamicRemote: false
                                } get
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable items, Value: Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                                    Arguments: [Expr.Variable key, Expr.Variable map, var fallback]
                                }
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable value, Value: Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                        Arguments: [Expr.Variable source, Expr.Literal offset, Expr.Variable list]
                                    } find, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                        Body: Expr.Variable same
                                    }, { Guard: null, Patterns: [var any], Body: Expr.Literal replacement }]
                                }
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable row, Value: Expr.Tuple entry },
                            Expr.ListComprehension
                            {
                                Items: [Expr.Call effect], Qualifiers: [
                                ComprehensionQualifier.Filter { Expression: Expr.Call test }]
                            },
                            Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false, Arguments: [
                                Expr.Variable outerKey, Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                                    Arguments: [Expr.Variable innerKey, Expr.List { Items: [Expr.Variable added], Tail: Expr.Variable rest },
                                        Expr.Variable inner]
                                }, Expr.Variable outer]
                            }]
                        }
                }]
                || ReadAliasedMapCell(shortAlias) is not { } special || !IndependentVariables(
                    [a, b],
                    special.Map,
                    special.Value,
                    item
                )
                || IsWildcard(item) || first.Name != special.Value.Name || unchanged.Name != special.Map.Name
                || !MatchesVariables(args.Items, item) || !TryResolveOrdinaryCallTarget(shortCall, out _)
                || ReadAliasedMapCell(alias) is not { } state || !DistinctBindings(
                    left,
                    right,
                    kind,
                    operation,
                    original,
                    state.Map,
                    state.Value,
                    group,
                    nested,
                    items,
                    value,
                    row
                )
                || !MatchesVariables(classify.Arguments, kind) || !TryResolveOrdinaryCallTarget(classify, out _)
                || !(get is { Module: MapModuleNames.Module, Function: MapModuleNames.Get }
                    || get.Function == AutoImportNames.MapGet && owner.ResolvesErlangBif(get))
                || !MatchesVariables(get.Arguments, group, state.Map) || key.Name != operation.Name || map.Name != nested.Name
                || !TryFoldSourceConstant(fallback, out var initial) || source.Name != original.Name || list.Name != items.Name
                || same.Name != original.Name || !IsWildcard(any) || !MatchesVariables(
                    entry.Items,
                    left,
                    right,
                    kind,
                    value
                )
                || !MatchesVariables(test.Arguments, kind) || !HasFixedCallResult(test, HasBooleanOperatorResult)
                || !MatchesVariables(
                    effect.Arguments,
                    state.Value,
                    operation,
                    row
                ) || !TryResolveOrdinaryCallTarget(effect, out _)
                || outerKey.Name != group.Name || innerKey.Name != operation.Name || added.Name != row.Name || rest.Name != items.Name
                || inner.Name != nested.Name || outer.Name != state.Map.Name)
            {
                return false;
            }

            bool atom = HasFixedCallResult(classify, expr => expr is Expr.Literal { Value: Atom });
            int normal = Label();
            int absent = Label();
            int joined = Label();
            int replace = Label();
            int build = Label();
            int finish = Label();
            int invalid = Label();
            owner.EmitAtomTest(2, match.Name, normal);
            owner.EmitAtomTest(3, selected.Name, normal);
            EmitMapTest(5, failure);
            EmitKnownMapFields(
                XRegisterTag,
                5,
                normal,
                (special.Key, XRegisterTag, 6)
            );
            EmitFrameAllocation(7, 1, ConsHeapWords);
            SaveOutgoingX(5, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            owner.EmitConstant(text.Value, 1);
            owner.MoveToX0(XRegisterTag, 6);
            EmitBranchCall(shortCall, location);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(normal);
            EmitMapColumn(
                5,
                6,
                [state.Key],
                failure
            );
            EmitBranchFrame(7, 3);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(classify, location);
            owner.EmitArithmeticLine(get.SourceLine, ref at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            if (atom)
            {
                owner.EmitTypedRegister(0, AtomTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.EmitTypedRegister(4, MapTypeBits, registerTag: YRegisterTag);
            owner.Operand(YRegisterTag, 2);
            SaveOutgoingX(0, 1);
            owner.Op(IsMap, LabelTag, invalid);
            owner.Operand(YRegisterTag, 2);
            owner.Op(GetMapElements, LabelTag, absent);
            owner.EmitTypedRegister(2, MapTypeBits, registerTag: YRegisterTag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            JumpTo(joined);
            Mark(absent);
            owner.EmitConstant(initial, 0, YRegisterTag);
            Mark(joined);
            owner.EmitConstant(offset.Value, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(find, at);
            owner.Op(ExactEqualTest, LabelTag, replace);
            owner.EmitTypedRegister(0, TupleTypeBits | AtomTypeBits);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
            ReloadOutgoingY(5, 0);
            JumpTo(build);
            Mark(replace);
            owner.EmitConstant(replacement.Value, 0);
            Mark(build);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(YRegisterTag, 4, 9);
            for (int slot = 9; slot >= 7; --slot)
            {
                owner.Operand(YRegisterTag, slot);
            }
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(7, 0);
            owner.EmitSlotKills([5, 7, 8]);
            at = EmitBranchCall(test, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, finish);
            ReloadOutgoingY(6, 1);
            ReloadOutgoingY(9, 2);
            ReloadOutgoingY(3, 0);
            owner.EmitSlotKills([3]);
            EmitBranchCall(effect, at);
            Mark(finish);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 9);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitSavedMapPut(2, 6);
            EmitSavedMapPut(4, 1);
            owner.EmitFrameReturn(10);
            Mark(invalid);
            EmitBadMapTuple(2, YRegisterTag);
            owner.EmitLine(default);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 10);

            return true;
        }
    }
}
