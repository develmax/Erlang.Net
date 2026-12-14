using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Recursing over a statically seeded list of atom keys preserves its
        // element type. A map update on every back edge preserves the map
        // accumulator. Unknown callers, exported entries and fun references
        // prevent both conclusions.
        private bool TryEmitKeyedMapFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                { Guard: null, Patterns: [var skip, var nil, Erlang.Pattern.Variable result], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable state], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable filtered, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Fun { SelfName: null, Clauses.Count: > 0 } closure, Expr.Call
                                    {
                                        DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Get,
                                        Arguments: [Expr.Variable field, Expr.Variable table, var fallback]
                                    }]
                                } filter
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable updated, Value: Expr.Map
                                {
                                    Base: Expr.Variable original, Fields: [
                                        {
                                            Exact: false, Key: Expr.Variable target, Value: Expr.Call
                                            {
                                                Arguments: [
                                Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable lookup, Expr.Variable source] } get, Expr.Variable values]
                                            } combine
                                        }]
                                }
                            },
                        Expr.Call { Module: null, DynamicRemote: false } recur]
                        }
                }]
                || !IsWildcard(skip) || !IsEmptyListPattern(nil) || IsWildcard(result) || same.Name != result.Name
                || !DistinctBindings(
                    input,
                    key,
                    rest,
                    state,
                    filtered,
                    updated
                ) || field.Name != key.Name || table.Name != input.Name
                || !(get is { Module: MapModuleNames.Module, Function: MapModuleNames.Get }
                    || get.Function == AutoImportNames.MapGet && owner.ResolvesErlangBif(get))
                || original.Name != state.Name || lookup.Name != key.Name || target.Name != key.Name || source.Name != state.Name
                || values.Name != filtered.Name || !AttributeLiteral.TryNormalizeConstant(fallback, out var missing)
                || !TryResolveOrdinaryCallTarget(filter, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || !HasNoLiveCaptures(closure, [input, key, rest, state]) || closure.Clauses[0].Patterns.Count > BeamWire.MaximumArity
                || recur.Function != function.Name || !MatchesVariables(
                    recur.Arguments,
                    input,
                    rest,
                    updated
                )
                || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            bool seeded = false;
            bool atomKeys = true;
            bool maps = true;
            bool lists = HasOnlyLocalCalls(
                function,
                3,
                (_, call) =>
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                if (call.Arguments[1] is not Expr.List { Tail: null } keys)
                {
                    return false;
                }

                seeded = true;
                atomKeys &= keys.Items.All(item => item is Expr.Literal { Value: Atom });
                maps &= call.Arguments[2] is Expr.Map || call.Arguments[2] is Expr.Call initial && HasOrdinaryClosedTryTarget(initial)
                    && localFunctions[(initial.Function, initial.Arguments.Count)].Clauses.All(clause => clause.Body is Expr.Map);

                return true;
            }
            ) && seeded;
            atomKeys &= lists;
            maps &= lists;

            int absent = Label();
            int join = Label();
            int bad = Label();
            int done = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitClosureAllocation(0, 3, 1);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitGeneralClosure(closure, heapChecked: true, destination: 4);
            EmitProjectionTest(IsMap, 0, bad);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.Op(GetMapElements, LabelTag, absent);
            owner.EmitTypedRegister(0, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            Key(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            JumpTo(join);
            Mark(absent);
            owner.EmitConstant(missing, 1);
            Mark(join);
            owner.MoveToX0(XRegisterTag, 4);
            var at = EmitBranchCall(filter, location);
            owner.EmitCallLine(combine, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            Key(YRegisterTag, 0);
            if (maps)
            {
                owner.EmitTypedRegister(2, MapTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 2);
            }
            owner.Operand(XRegisterTag, 0);
            Call(combine.Module, combine.Function, 2);
            EmitMapInstruction(
                false,
                0,
                2,
                1,
                1,
                2,
                sourceTag: YRegisterTag
            );
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 4);
            Mark(bad);
            EmitBadMapTuple(0);
            owner.EmitLine(default);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            Mark(done);
            if (!lists)
            {
                owner.EmitNilTest(XRegisterTag, 1, failure);
            }
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            void Key(int tag, int index)
            {
                if (atomKeys)
                {
                    owner.EmitTypedRegister(index, AtomTypeBits, registerTag: tag);
                }
                else
                {
                    owner.Operand(tag, index);
                }
            }
        }
    }
}
