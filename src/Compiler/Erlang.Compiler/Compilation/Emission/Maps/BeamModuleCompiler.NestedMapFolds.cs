using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedMapFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Variable outer, Erlang.Pattern.Variable inner, Erlang.Pattern.Variable item
                        ]
                    },
                        Erlang.Pattern.Variable original
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable table,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Get,
                                Arguments: [Expr.Variable key, Expr.Variable source, var missing]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value,
                            Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Find
                                } find,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Ok } }, Erlang.Pattern.Variable prior
                                        ]
                                    }],
                                    Body: Expr.Call
                                    {
                                        Arguments: [
                                            Expr.Call { DynamicRemote: false, Function: AutoImportNames.TupleSize } size,
                                            Expr.Variable next, Expr.Variable previous
                                        ]
                                    } merge
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Error } }],
                                    Body: Expr.Variable fallback
                                }
                                ]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Map
                            {
                                Base: Expr.Variable basis, Fields: [
                                    { Exact: false, Key: Expr.Variable field, Value: Expr.Variable replacement }
                            ]
                            } update
                        },
                        Expr.Map
                        {
                            Base: Expr.Variable parent, Fields: [
                                { Exact: false, Key: Expr.Variable slot, Value: Expr.Variable nested }
                        ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                outer,
                inner,
                item,
                original,
                table,
                value,
                prior,
                result
            )
                || key.Name != outer.Name || source.Name != original.Name || !AttributeLiteral.TryNormalizeConstant(missing, out var initial)
                || !MatchesVariables(find.Arguments, inner, table) || !MatchesVariables(size.Arguments, item)
                || !owner.ResolvesErlangBif(size) || next.Name != item.Name || previous.Name != prior.Name
                || !TryResolveOrdinaryCallTarget(merge, out var target) || fallback.Name != item.Name
                || basis.Name != table.Name || field.Name != inner.Name || replacement.Name != value.Name
                || parent.Name != original.Name || slot.Name != outer.Name || nested.Name != result.Name)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int absent = Label();
            int projected = Label();
            int unmerged = Label();
            int assign = Label();
            int badInner = Label();
            int badOuter = Label();
            EmitTupleArityGuard(0, 3, info);
            owner.frameEntryTupleReads.Add((info + 1, 0, 2, 2));
            owner.EmitTuplePart(0, 2, 2);
            EmitMapTypeTest(1, badOuter);
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            EmitRangeProjection(0, 0, 2);
            EmitVariableMapProjection(
                absent,
                XRegisterTag,
                1,
                YRegisterTag,
                2,
                XRegisterTag,
                1
            );
            SaveOutgoingX(1, 1);
            owner.Op(Jump, LabelTag, projected);
            Mark(absent);
            owner.EmitConstant(initial, 1, YRegisterTag);
            Mark(projected);
            EmitRangeProjection(0, 1, 0);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(find, location);
            owner.Op(IsTuple, LabelTag, unmerged);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitCallLine(size, at);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(3, 4);
            EmitBranchCall(merge with { Module = target }, CallLocation(size, at));
            owner.Op(Jump, LabelTag, assign);
            Mark(unmerged);
            ReloadOutgoingY(3, 0);
            Mark(assign);
            owner.Op(IsMap, LabelTag, badInner);
            owner.Operand(YRegisterTag, 1);
            Store(1, 0);
            Store(4, 2);
            owner.EmitFrameReturn(5);
            Mark(badInner);
            EmitBadMapTuple(1, YRegisterTag);
            owner.EmitLine(new BeamSourceLocation(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 5);
            Mark(badOuter);
            EmitBadMapTuple(1);
            owner.EmitLine(default);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));

            return true;

            void Store(int map, int index)
            {
                EmitMapInstruction(
                    false,
                    0,
                    map,
                    1,
                    1,
                    sourceTag: YRegisterTag
                );
                owner.Operand(YRegisterTag, index);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
