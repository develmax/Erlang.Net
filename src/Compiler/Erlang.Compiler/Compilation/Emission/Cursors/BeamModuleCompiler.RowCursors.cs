using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RowCursor(
            Expr.Call Step,
            bool Retain,
            bool Insert,
            int Arity = 0,
            int Position = 0,
            Atom? Wrapper = null,
            Term? Empty = null,
            Term? Index = null,
            Term? Other = null
        );

        private RowCursor? ReadRowCursor(FunctionDefinition function)
        {
            if (function.Clauses is not [..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable parameter], Body: var advance
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null },
                        Erlang.Pattern.Variable initial], Body: var finish
                }]
                || !DistinctBindings(tail, parameter) || !IndependentVariables([head], tail, parameter))
            {
                return null;
            }

            bool retain = advance is Expr.List { Items: [Expr.Variable original] } && original.Name == head.Name && !IsWildcard(head);
            if ((retain ? ((Expr.List)advance).Tail : advance) is not Expr.Call { Module: null, DynamicRemote: false } step
                || step.Function != function.Name || !MatchesVariables(step.Arguments, tail, parameter))
            {
                return null;
            }

            if (retain && function.Clauses.Count == 3 && function.Clauses[0] is
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable added], Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: var l, Right: var r },
                    Body: Expr.List { Items: var prefix, Tail: Expr.Variable end }
                }
                && finish is Expr.List { Items: [Expr.Variable singleton], Tail: null }
                && !IsWildcard(initial) && initial.Name == singleton.Name && DistinctBindings(row, rest, added)
                && end.Name == rest.Name && MatchesVariables(prefix, added, row)
                && Index(l, row) is { } left && Index(r, added) is { } right)
            {
                return new(
                    step,
                    true,
                    true,
                    Index: left,
                    Other: right
                );
            }

            if (!AttributeLiteral.TryNormalizeConstant(finish, out var empty))
            {
                return null;
            }

            if (!retain && function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable value], Tail: Erlang.Pattern.Variable ignored },
                        Erlang.Pattern.List { Items.Count: 0, Tail: null }], Body: Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom tag }, Expr.Variable found]
                        }
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable candidate], Tail: Erlang.Pattern.Variable t },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable remaining }],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: var field, Right: Expr.Variable limit },
                    Body: Expr.Tuple { Items: [Expr.Literal same, Expr.Variable answer] }
                }, _, _]
                && !IsWildcard(value) && value.Name != ignored.Name && value.Name == found.Name && tag.Equals(same.Value)
                && IndependentVariables([candidate, t, key, remaining]) && DistinctBindings(candidate, key)
                && key.Name == limit.Name && candidate.Name == answer.Name && Index(field, candidate) is { } selector)
            {
                return new(
                    step,
                    false,
                    false,
                    Wrapper: tag,
                    Empty: empty,
                    Index: selector
                );
            }

            if (function.Clauses.Count != 3 || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: { Count: > 0 } fields }],
                        Tail: Erlang.Pattern.Variable suffix
                    }, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable selected],
                        Tail: null
                    }], Body: var result
                }
                || !IndependentVariables(fields, suffix) || IsWildcard(selected))
            {
                return null;
            }

            int position = Array.FindIndex(fields.ToArray(), item => item is Erlang.Pattern.Variable v && v.Name == selected.Name);
            if (position < 0)
            {
                return null;
            }

            if (retain)
            {
                return empty is Nil && !IsWildcard(suffix) && result is Expr.Variable restValue && restValue.Name == suffix.Name
                    ? new(
                        step,
                        true,
                        false,
                        fields.Count,
                        position
                    ) : null;
            }

            var columns = fields.Cast<Erlang.Pattern.Variable>().ToArray();

            return result is Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Tuple { Items: var rebuilt }] }
                && DistinctBindings(columns) && MatchesVariables(rebuilt, columns)
                ? new(
                    step,
                    false,
                    false,
                    fields.Count,
                    position,
                    label,
                    empty
                ) : null;

            Term? Index(Expr expression, Erlang.Pattern.Variable tuple) =>
                expression is Expr.Call { Function: AutoImportNames.Element, Arguments: [Expr.Literal indexValue, Expr.Variable source] } call
                    && source.Name == tuple.Name && owner.ResolvesErlangBif(call) ? indexValue.Value : null;
        }

        private bool IsClosedRowCursor(FunctionDefinition function, RowCursor cursor)
        {
            if (!CanUseEntryTypeFacts())
            {
                return false;
            }

            bool seeded = false;
            bool valid = HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(cursor.Step.Arguments, call.Arguments) && ReferenceEquals(function, caller))
                {
                    return true;
                }
                if (owner.IsDeclaredNative((caller.Name, caller.Arity)) || ReadStateReceive(caller) is not { } state
                    || !state.Updates.Any(arm => ReferenceEquals(arm.Effect?.Arguments, call.Arguments)))
                {
                    return false;
                }

                // Seed the state with [] and check every edge that can replace it.
                // Only prepend, remove and tail recursion preserve this invariant.
                foreach (var arm in state.Updates)
                {
                    if (arm.Reply is not null || arm.Effect is null)
                    {
                        continue;
                    }
                    if (arm.Effect is not { Module: null, DynamicRemote: false } update
                        || !localFunctions.TryGetValue((update.Function, 2), out var member)
                        || owner.IsDeclaredNative((update.Function, 2)) || ReadRowCursor(member) is not { Retain: true })
                    {
                        return false;
                    }
                }

                return HasOnlyLocalCalls(
                    caller,
                    2,
                    (source, invocation) =>
                {
                    if (ReferenceEquals(source, caller) && (ReferenceEquals(invocation.Arguments, state.Read.Loop.Arguments)
                        || state.Updates.Any(arm => ReferenceEquals(invocation.Arguments, arm.Loop.Arguments))))
                    {
                        return true;
                    }
                    if (!AttributeLiteral.TryNormalizeConstant(invocation.Arguments[1], out var value) || value is not Nil)
                    {
                        return false;
                    }
                    seeded = true;

                    return true;
                }
                );
            }
            );

            return valid && seeded;
        }

        private bool TryEmitRowCursor(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 2 || ReadRowCursor(function) is not { } cursor)
            {
                return false;
            }

            bool proper = IsClosedRowCursor(function, cursor);
            int alternative = cursor.Index is not null && !cursor.Insert ? Label() : 0;
            int accept = alternative != 0 ? Label() : 0;
            int next = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                cursor.Insert ? 3 : 0
            );
            if (cursor.Insert)
            {
                Guard(cursor.Index!, 2, 4);
                Guard(cursor.Other!, 1, 5);
                Compare(5, 4);
                EmitOwnedRecordHeap(ConsHeapWords, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.instructions.WriteByte(Return);
            }
            else if (cursor.Index is not null)
            {
                owner.EmitNonemptyList(1, alternative);
                owner.Op(GetHead, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 3);
                Guard(cursor.Index, 2, 4);
                Compare(3, 4);
                JumpTo(accept);
                Mark(alternative);
                owner.EmitNilTest(XRegisterTag, 1, next);
                Mark(accept);
            }
            else
            {
                owner.EmitTupleCheck(2, cursor.Arity, next);
                owner.EmitNonemptyList(1, next);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    4
                );
                owner.EmitNilTest(XRegisterTag, 4, next);
                owner.EmitTuplePart(2, cursor.Position, 4);
                owner.Op(cursor.Retain && proper ? ExactNotEqualTest : ExactEqualTest, LabelTag, cursor.Retain && proper ? done : next);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 4);
            }

            if (!cursor.Retain)
            {
                EmitOwnedRecordHeap(3, 3);
                EmitLookupTag(cursor.Wrapper!, 2);
                owner.instructions.WriteByte(Return);
            }
            else if (!cursor.Insert && !proper)
            {
                owner.instructions.WriteByte(Return);
            }
            Mark(next);
            if (cursor.Retain)
            {
                EmitFrameAllocation(cursor.Insert ? 4 : 3, 1);
                SaveOutgoingX(2, 0);
                if (cursor.Insert)
                {
                    owner.MoveToX0(XRegisterTag, 3);
                }
                EmitBranchCall(cursor.Step, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                EmitPreparedTail(cursor.Step, location);
            }
            Mark(done);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }
            if (cursor.Insert)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            }
            else if (!cursor.Retain)
            {
                owner.EmitConstant(cursor.Empty!, 0);
            }
            owner.instructions.WriteByte(Return);

            return true;

            void Guard(Term index, int tuple, int output)
            {
                EmitElementInstruction(next);
                owner.LiteralOperand(index);
                owner.Operand(XRegisterTag, tuple);
                owner.Operand(XRegisterTag, output);
            }

            void Compare(int left, int right)
            {
                owner.Op(IsLess, LabelTag, next);
                owner.Operand(XRegisterTag, left);
                owner.Operand(XRegisterTag, right);
            }
        }
    }
}
