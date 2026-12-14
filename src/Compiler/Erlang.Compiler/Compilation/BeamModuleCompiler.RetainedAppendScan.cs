using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Flatten a finite literal prefix at its consumer. The first cons may take
        // its tail from a retained stack slot, later ones reuse the destination.
        private void EmitRetainedAppendPrefix(
            Term[] prefix,
            int tailTag,
            int tail,
            int destination,
            int live
        )
        {
            EmitOwnedRecordHeap(prefix.Length * ConsHeapWords, live);
            for (int index = prefix.Length - 1; index >= 0; index--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(prefix[index]);
                owner.Operand(tailTag, tail);
                owner.Operand(XRegisterTag, destination);
                tailTag = XRegisterTag;
                tail = destination;
            }
        }

        private Term[]? ReadRetainedAppendPrefix(Expr expression) =>
            AppendPrefix(expression) is { Count: > 0 } items ? ReadConstantArguments(items) : null;

        private void EmitRetainedAppend(Expr.Binary append, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(append.PreprocessorLine > 0 ? append.PreprocessorLine : append.SourceLine, ref previous);
            EmitAppend();
        }

        private bool TryEmitRetainedAppendScan(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var start, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable item, Right: var end
                        } last
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal retry],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.List
                                {
                                    Items: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable left,
                                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var glue, Right: Expr.Variable right }
                                    } merge], Tail: Expr.Variable next
                                }]
                            } recur
                        },
                        {
                            Guard: null, Patterns: [var otherwise],
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable kept, Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: var separator, Right: var mapped
                                    }
                                } combine
                            }
                        }]
                    }
                }]
                || !IsEffectWildcard(otherwise) || !DistinctBindings(single) || !DistinctBindings(first, second, rest)
                || single.Name != item.Name || first.Name != left.Name || first.Name != kept.Name
                || second.Name != right.Name || rest.Name != next.Name || !MatchesVariables(check.Arguments, first)
                || recur.Function != function.Name || !entries.TryGetValue((function.Name, 1), out int entry)
                || !BindActionCall(ref check) || !TryFoldSourceConstant(end, out var suffix)
                || ReadRetainedAppendPrefix(start) is not { } basePrefix
                || ReadRetainedAppendPrefix(glue) is not { } joinedPrefix
                || ReadRetainedAppendPrefix(prefix) is not { } resultPrefix
                || ReadRetainedAppendPrefix(separator) is not { } tailPrefix)
            {
                return false;
            }

            var wrappers = new Stack<Expr.Call>();
            while (mapped is Expr.Call { Arguments: [var argument] } wrap)
            {
                if (!BindActionCall(ref wrap))
                {
                    return false;
                }
                wrappers.Push(wrap);
                mapped = argument;
            }
            if (mapped is not Expr.Call
                {
                    Arguments: [Expr.Fun { SelfName: null } callback,
                    Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }]
                } apply
                || !BindActionCall(ref apply) || head.Name != second.Name || tail.Name != rest.Name
                || !HasNoLiveCaptures(callback, [first, second, rest]))
            {
                return false;
            }

            // The second split names both fields of the original tail. Use
            // that same cons as the argument on the branch that needs both.
            int found = Label();
            int singleton = Label();
            EmitProjectList(
                0,
                1,
                2,
                failure
            );
            EmitProjectionTest(IsNonemptyList, 2, singleton);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(2, 3);
            owner.Op(GetList, XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(check, location);
            owner.Op(ExactEqualTest, LabelTag, found);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(retry.Value);

            EmitRetainedAppendPrefix(
                joinedPrefix,
                YRegisterTag,
                1,
                1,
                0
            );
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitRetainedAppend(merge, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, 1);

            Mark(found);
            owner.EmitClosureAllocation(0, 0, 1);
            EmitGeneralClosure(callback, heapChecked: true);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            at = EmitBranchCall(apply, at);
            foreach (var wrapper in wrappers)
            {
                at = EmitBranchCall(wrapper, at);
            }

            EmitRetainedAppendPrefix(
                tailPrefix,
                XRegisterTag,
                0,
                1,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitRetainedAppend(combine, at);
            EmitRetainedAppendPrefix(
                resultPrefix,
                XRegisterTag,
                0,
                0,
                1
            );
            owner.EmitFrameReturn();

            Mark(singleton);
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(suffix, 1);
            EmitRetainedAppend(last, location);
            EmitRetainedAppendPrefix(
                basePrefix,
                XRegisterTag,
                0,
                0,
                1
            );
            owner.EmitFrameReturn();

            return true;
        }
    }
}
