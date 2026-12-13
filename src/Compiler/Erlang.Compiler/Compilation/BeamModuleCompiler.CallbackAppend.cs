using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCallbackAppend(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !function.IsRecursiveListMapper)
            {
                return false;
            }

            if (owner.callbackPairSources.Contains((function.Name, function.Arity)))
            {
                return TryEmitProjectedPairAppend(function);
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable value],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable part, Erlang.Pattern.Variable ending,
                        Erlang.Pattern.Variable env, Erlang.Pattern.Variable prefix],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Variable same, Expr.Call
                            {
                                Arguments: [
                            Expr.Variable context, Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable first,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Literal { Value: Cons { Head: var a, Tail: Nil } },
                                        Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Call project,
                                            Right: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Append, Left: Expr.Literal { Value: Cons { Head: var b, Tail: Nil } },
                                                Right: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable last, Right: Expr.Literal suffix }
                                                inner
                                            }
                                        } middle
                                    }
                                } outer]
                            } combine]
                        }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items.Count: 0 }, ..] end,
                    Body: Expr.List { Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable item] }] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, ..] failure,
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } },
                                Expr.Variable rejected]
                        }]
                    }
                }]
                || !DistinctBindings(
                    value,
                    tail,
                    part,
                    ending,
                    env,
                    prefix
                ) || !IndependentVariables(end.Skip(1))
                || end[2] is not Erlang.Pattern.Variable bound || IsWildcard(bound) || bound.Name != item.Name
                || !failure.Skip(1).All(IsWildcard) || IsWildcard(bad) || bad.Name != rejected.Name
                || same.Name != value.Name || context.Name != env.Name || first.Name != prefix.Name || last.Name != part.Name
                || !MatchesVariables(project.Arguments, value) || !TryResolveOrdinaryCallTarget(project, out _)
                || !TryResolveOrdinaryCallTarget(combine, out _) || recur.Function != function.Name
                || !MatchesVariables(
                    recur.Arguments,
                    tail,
                    part,
                    ending,
                    env,
                    prefix
                ))
            {
                return false;
            }

            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(5, 7);
            EmitFrameInitialization(0, 1);
            for (int i = 1; i < 5; i++)
            {
                SaveOutgoingX(5 - i, i + 2);
            }
            owner.EmitListParts(
                0,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(project, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(6, 0);
            owner.EmitConstant(suffix.Value, 1);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            Append(
                b,
                0,
                middle,
                true
            );
            Append(
                a,
                2,
                outer,
                false
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(combine, at);
            ReloadOutgoingY(0, 5);
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(5, 1);
            SaveOutgoingX(0, 5);
            ReloadOutgoingY(2, 4);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 2);
            owner.MoveToX0(XRegisterTag, 5);
            owner.EmitArithmeticLine(location.Line, ref at);
            EmitBranchCall(recur, location);
            EmitDelayedPairCons();
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitListMappingError(1, 0, ComprehensionErrorReasons.BadGenerator);

            return true;

            void Append(
                Term head,
                int slot,
                Expr.Binary node,
                bool trim
            )
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.LiteralOperand(head), 0, 1);
                ReloadOutgoingY(slot, 0);
                if (trim)
                {
                    EmitRangeTrim(1, 6);
                }
                owner.EmitArithmeticLine(node.SourceLine, ref at);
                EmitAppend();
            }
        }

        private bool TryEmitProjectedPairAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                        }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.List
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Literal constant, Expr.List
                            {
                                Tail: null, Items: [
                            Expr.Variable name, Expr.Call first, Expr.Call second]
                            }]
                        } call],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }, _,
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal suffix }]
                || !DistinctBindings(key, value, tail) || name.Name != key.Name || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, tail) || !MatchesVariables(first.Arguments, value)
                || !MatchesVariables(second.Arguments, value) || new[] { first, second, call }.Any(c => !TryResolveOrdinaryCallTarget(c, out _)))
            {
                return false;
            }

            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            EmitFrameAllocation(1, 3);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(second, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            EmitRangeTrim(2, 1);
            owner.EmitConstant(constant.Value, 0);
            at = EmitBranchCall(call, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitArithmeticLine(location.Line, ref at);
            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(finish);
            owner.EmitLiteralReturn(suffix.Value);

            return true;
        }
    }
}
