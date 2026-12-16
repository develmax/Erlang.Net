using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTupleAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal { Value: Integer limit }, Erlang.Pattern.Variable baseValue, var ignored
                    ], Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable index, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Setelement,
                                Arguments: [
                                Expr.Variable position, Expr.Variable original,
                                Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                                    Left: Expr.Call { Function: AutoImportNames.Element, DynamicRemote: false } first,
                                    Right: Expr.Call { Function: AutoImportNames.Element, DynamicRemote: false } second
                                } merge
                            ]
                            } replace
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                Left: Expr.Variable cursor, Right: Expr.Literal { Value: Integer step }
                            } advance,
                                Expr.Variable result, Expr.Variable operand
                            ]
                        } recurse
                    ]
                    }
                }
            ] || !IndependentVariables([ignored], baseValue) || IsWildcard(baseValue) || returned.Name != baseValue.Name
                || !DistinctBindings(
                    index,
                    left,
                    right,
                    updated
                ) || position.Name != index.Name || original.Name != left.Name
                || !MatchesVariables(first.Arguments, index, left) || !MatchesVariables(second.Arguments, index, right)
                || !owner.ResolvesErlangBif(first) || !owner.ResolvesErlangBif(second) || !owner.ResolvesErlangBif(replace)
                || recurse.Function != function.Name || cursor.Name != index.Name || result.Name != updated.Name
                || operand.Name != right.Name || !HasOnlyLocalCalls(
                    function,
                    3,
                    (_, site) => ReferenceEquals(site, recurse)
                    || site.Arguments is [Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.TupleSize, Arguments: [Expr.Variable input]
                    } size, Expr.Variable same, _] && input.Name == same.Name && owner.ResolvesErlangBif(size)
                ))
            {
                return false;
            }

            int next = Label();
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(limit);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(next);
            // The first successful element/2 also bounds Index. This is valid
            // before the second lookup even though B has no incoming tuple fact.
            var at = location;
            owner.EmitCallLine(first, at);
            at = CallLocation(first, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, first.Function, 2));
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 3);
            owner.EmitCallLine(second, at);
            at = CallLocation(second, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, second.Function, 2));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                1,
                SourceBifReturnParameters.MaximumTupleArity
            );
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            owner.EmitArithmeticLine(merge.SourceLine, ref at);
            EmitCheckedArithmetic(merge.Operator, 5);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            at = EmitBranchCall(replace with { Module = ErlangModuleNames.Module }, at);
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, 1);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                1,
                SourceBifReturnParameters.MaximumTupleArity,
                YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedFrameTail(new EntryCall(
                recurse,
                null,
                [],
                []
            ), at, 2);

            return true;
        }

        private bool HasMergedOptionsInput(FunctionDefinition target)
        {
            if (!CanEmitClosedTryTuple(target) || target.Arity == 0)
            {
                return false;
            }

            return HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, site) =>
            {
                if (site.Arguments[0] is not Expr.Variable variable || caller.Clauses is not [
                    { Guard: null, Body: Expr.Sequence steps } clause
                    ] || !HasUnshadowedInvocation(clause, site))
                {
                    return false;
                }

                foreach (var step in steps.Items)
                {
                    if (LocalFunctionEntries.Walk(step).Any(expr => ReferenceEquals(expr, site)))
                    {
                        break;
                    }

                    if (step is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output,
                            Value: Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.Merge, DynamicRemote: false, Arguments.Count: 2
                            }
                        } && output.Name == variable.Name)
                    {
                        return true;
                    }
                }

                return false;
            }
            );
        }

        private bool TryEmitOptionReducer(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Patterns: [MapPattern map] } row]
                || ReadAtomMapFields(map) is not [(var key, var input)] || IsWildcard(input) || !HasMergedOptionsInput(function))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            if (row is
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Call { Function: AutoImportNames.Length } length,
                        Right: Expr.Literal { Value: Integer lower }
                    },
                    Body: Expr.Literal constant
                } && lower.Value <= 0 && IsDirectStateBif(length, AutoImportNames.Length, input.Name))
            {
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    failure,
                    (key, XRegisterTag, 1)
                );
                owner.Op(GcBifOne, LabelTag, failure);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.EmitConstant(constant.Value, 0);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (row is not
                {
                    Guard: null,
                    Body: Expr.Call { DynamicRemote: false, Arguments: [Expr.Fun closure, var seed, Expr.Variable source] } fold
                } || source.Name != input.Name || !TryResolveOrdinaryCallTarget(fold, out var module)
                || !AttributeLiteral.TryNormalizeConstant(seed, out var initial) || closure.SelfName is not null
                || ReadUsedEntryParameters(new Clause([input], null, closure)) is not { Count: 0 })
            {
                return false;
            }

            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (key, XRegisterTag, 1)
            );
            owner.EmitClosureAllocation(0, 2, 1);
            EmitGeneralClosure(closure, heapChecked: true);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(initial, 1);
            EmitRegisterTailTarget(fold with { Module = module }, 3);

            return true;
        }
    }
}
