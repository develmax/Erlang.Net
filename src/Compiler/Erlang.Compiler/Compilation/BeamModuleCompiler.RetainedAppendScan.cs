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

        // The terminal and recursive rows share the head tuple, but
        // only the terminal edge consumes the entire list. Keep the
        // original X0 available to the final catch-all until selection.
        private bool TryEmitRetainedTupleAppend(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable seq, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable baseAcc],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Left: Expr.Call { DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Reverse } reverse,
                        Right: Expr.Variable end
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Variable count] }], Tail: null
                    },
                            Erlang.Pattern.Variable values, Erlang.Pattern.Variable state, Erlang.Pattern.Variable acc],
                    Body: Expr.Call terminal
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Literal { Value: Atom more }, Erlang.Pattern.Variable last] }], Tail: Erlang.Pattern.Variable tail
                    },
                            Erlang.Pattern.Variable data, Erlang.Pattern.Variable context, Erlang.Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable front, Erlang.Pattern.Variable rest, Erlang.Pattern.Variable next] },
                            Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c, Expr.Variable d, var empty] } split
                        },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable list, Expr.Variable remainder, Expr.Variable updated,
                                Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable lhs, Right: Expr.Variable rhs } append]
                        } recur]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, ..],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit,
                        Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable original] }]
                    } exit
                } fallback]
                || !IsEmptyListPattern(nil) || !DistinctBindings(seq, baseAcc) || ignored.Name == seq.Name || ignored.Name == baseAcc.Name
                || !MatchesVariables(reverse.Arguments, seq) || end.Name != baseAcc.Name
                || !DistinctBindings(
                    key,
                    count,
                    values,
                    state,
                    acc
                ) || stop.Equals(more)
                || !MatchesVariables(
                    terminal.Arguments,
                    key,
                    count,
                    values,
                    state,
                    acc
                )
                || !DistinctBindings(
                    first,
                    last,
                    tail,
                    data,
                    context,
                    saved,
                    front,
                    rest,
                    next
                )
                || a.Name != first.Name || b.Name != last.Name || c.Name != data.Name || d.Name != context.Name || !IsNilExpression(empty)
                || list.Name != tail.Name || remainder.Name != rest.Name || updated.Name != next.Name || lhs.Name != front.Name || rhs.Name != saved.Name
                || !HasOrdinaryClosedTryTarget(terminal) || !HasOrdinaryClosedTryTarget(split) || !HasFixedTupleCallResult(split, 3)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || !HasUnconditionalParameters(fallback) || IsWildcard(input) || original.Name != input.Name || !owner.ResolvesErlangBif(exit))
            {
                return false;
            }

            int emptyList = Label();
            int invalid = Label();
            bool terminalFirst = TermOrder.Compare(stop, more, exact: true) > 0;
            int firstArm = Label();
            int secondArm = Label();
            owner.EmitNonemptyList(0, emptyList);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            EmitTupleShapeTest(
                XRegisterTag,
                4,
                3,
                invalid
            );
            owner.EmitTuplePart(4, 0, 6);
            owner.EmitTuplePart(4, 1, 7);
            owner.EmitTuplePart(4, 2, 4);
            owner.Op(SelectValue, XRegisterTag, 7);
            owner.EmitMembershipSelectTable(invalid, [(terminalFirst ? more : stop, secondArm), (terminalFirst ? stop : more, firstArm)]);
            Mark(firstArm);
            EmitArm(terminalFirst);
            Mark(secondArm);
            EmitArm(!terminalFirst);
            Mark(emptyList);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(3, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(reverse, location);
            ReloadOutgoingY(0, 1);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, 1);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            owner.EmitCallLine(exit, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));

            return true;

            void EmitArm(bool isTerminal)
            {
                if (isTerminal)
                {
                    owner.EmitNilTest(XRegisterTag, 5, invalid);
                    // The last projection takes the first argument of the
                    // shifted range. Rotate from the last retained input.
                    for (int to = function.Arity - 1; to > 0; to--)
                    {
                        owner.Op(Swap, XRegisterTag, to == 1 ? function.Arity : to - 1);
                        owner.Operand(XRegisterTag, to);
                    }
                    owner.MoveToX0(XRegisterTag, 6);
                    int finish = owner.LocalCallTarget(terminal.Function, 5, entries[(terminal.Function, 5)]);
                    EmitTailLocal(finish, 5, null);

                    return;
                }

                EmitFrameAllocation(7, 2);
                SaveOutgoingX(5, 0);
                SaveOutgoingX(3, 1);
                owner.EmitArgumentMoves([(3, 2), (2, 1), (1, 4)], []);
                owner.EmitConstant(Nil.Value, 4);
                owner.MoveToX0(XRegisterTag, 6);
                var at = EmitBranchCall(split, location);
                owner.EmitTuplePart(0, 0, 1);
                ReloadOutgoingY(1, 2);
                SaveOutgoingX(0, 1);
                owner.EmitArgumentMoves([(0, 1), (1, 2)], []);
                EmitRetainedAppend(append, at);
                EmitSavedTuplePart(
                    1,
                    1,
                    XRegisterTag,
                    1
                );
                EmitSavedTuplePart(
                    1,
                    2,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(0, 0);
                int entry = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
                EmitTailLocal(entry, function.Arity, 2);
            }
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
