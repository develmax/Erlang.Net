using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionalRowFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [var empty, var unused, Erlang.Pattern.Variable initial], Body: Expr.Variable output },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable acc], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable updated,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call fetch, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                        Erlang.Pattern.Literal { Value: Atom found }, Erlang.Pattern.Variable value]
                                        }], Body: Expr.Call visit
                                    },
                                    { Guard: null, Patterns: [var fallback], Body: Expr.Variable unchanged }]
                                }
                            }, Expr.Call next]
                        }
                }]
                || !IsEmptyListPattern(empty) || !IndependentVariables([unused], initial) || IsWildcard(initial) || output.Name != initial.Name
                || !DistinctBindings(
                    first,
                    rest,
                    context,
                    acc,
                    updated,
                    value
                ) || !IsWildcard(fallback) || unchanged.Name != acc.Name
                || !MatchesVariables(fetch.Arguments, first) || !MatchesVariables(
                    visit.Arguments,
                    first,
                    value,
                    context,
                    acc
                )
                || !MatchesVariables(
                    next.Arguments,
                    rest,
                    context,
                    updated
                )
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(visit, out _) || !TryResolveOrdinaryCallTarget(next, out _))
            {
                return false;
            }

            int skip = Label();
            int join = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(fetch, location);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                found,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1, 2]);
            EmitBranchCall(visit, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            JumpTo(join);
            Mark(skip);
            ReloadOutgoingY(2, 2);
            Mark(join);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(next, 4, location);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Action<int, int>? ReadConvergentListKeys(
            Expr.Case match,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable acc
        )
        {
            if (match.Clauses is not [_, _, .., { Guard: null, Patterns: [var other], Body: Expr.Variable same }]
                || !IsWildcard(other) || same.Name != acc.Name)
            {
                return null;
            }
            var keys = new List<Term>();
            foreach (var row in match.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons literals }],
                        Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable end }
                    }
                    || value.Name != item.Name || end.Name != acc.Name)
                {
                    return null;
                }
                keys.Add(literals);
            }

            var prefix = new List<Term>();
            while (keys[0] is Cons first && keys.All(value => value is Cons cell && cell.Head.Equals(first.Head)))
            {
                prefix.Add(first.Head);
                keys = keys.Cast<Cons>().Select(cell => cell.Tail).ToList();
            }
            if (keys[0] is not Cons branch || keys.Any(key => key is not Cons { Head: Integer } cell || !cell.Tail.Equals(branch.Tail)))
            {
                return null;
            }
            var entries = keys.Cast<Cons>().Select(cell => (Integer)cell.Head).OrderBy(number => number.Value).ToArray();
            if (entries.Distinct().Count() != entries.Length)
            {
                return null;
            }

            return (join, fail) =>
            {
                foreach (var value in prefix)
                {
                    owner.EmitNonemptyList(0, fail);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        0
                    );
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(value);
                }
                owner.EmitNonemptyList(0, fail);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitMembershipSelect(1, fail, entries.Select(key => ((Term)key, join)));
                Mark(join);
                if (branch.Tail is Nil)
                {
                    owner.EmitNilTest(XRegisterTag, 0, fail);
                }
                else
                {
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(branch.Tail);
                }
            };
        }

        private bool TryEmitConditionalRowFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [var unused, var empty, var ignored, Erlang.Pattern.Variable initial], Body: Expr.Variable output },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable flag, Erlang.Pattern.Variable acc], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call transform },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable updated,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call first, Clauses: [
                                    {
                                        Guard: Expr.Variable condition, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }],
                                        Body: Expr.Call
                                        {
                                            Arguments: [Expr.List { Items: [Expr.Variable single], Tail: null },
                                            Expr.Variable known, Expr.Variable state]
                                        } expand
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal other], Body: Expr.Variable same },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }],
                                        Body: Expr.Case
                                        {
                                            Value: Expr.Call second, Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Literal found],
                                                Body: Expr.Case { Value: Expr.Call selector } choice
                                            },
                                            { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Variable unchanged }]
                                        } filter
                                    }]
                                } test
                            },
                            Expr.Call next]
                        }
                }]
                || !IsEmptyListPattern(empty) || !IndependentVariables([unused, ignored], initial) || IsWildcard(initial)
                || output.Name != initial.Name || !DistinctBindings(
                    context,
                    item,
                    rest,
                    flag,
                    acc,
                    value,
                    updated
                )
                || yes.Name != ErlangBooleanAtoms.True || !yes.Equals(other.Value) || !yes.Equals(found.Value)
                || !no.Equals(missing.Value) || CompareAtoms(yes, no) <= 0 || condition.Name != flag.Name
                || single.Name != value.Name || known.Name != flag.Name || state.Name != acc.Name
                || same.Name != acc.Name || unchanged.Name != acc.Name || !MatchesVariables(transform.Arguments, context, item)
                || !MatchesVariables(first.Arguments, value) || !MatchesVariables(second.Arguments, value)
                || !MatchesVariables(selector.Arguments, item) || !MatchesVariables(
                    next.Arguments,
                    context,
                    rest,
                    flag,
                    updated
                )
                || new[] { transform, first, second, selector, expand, next }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadConvergentListKeys(choice, value, acc) is not { } keys)
            {
                return false;
            }

            int active = Label();
            int ordinary = Label();
            int select = Label();
            int append = Label();
            int skip = Label();
            int join = Label();
            int end = Label();
            int invalidFilter = Label();
            int invalidTest = Label();
            owner.EmitNonemptyList(1, end);
            EmitFrameAllocation(4, 6);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(0, 5);
            owner.EmitListParts(
                1,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            ReloadOutgoingY(2, 1);
            var at = EmitBranchCall(transform, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(first, at);
            owner.EmitMembershipSelect(0, invalidTest, [(no, ordinary), (yes, active)]);
            Mark(active);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(YRegisterTag, 4);
            owner.LiteralOperand(yes);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(yes, 1);
            owner.EmitSlotKills([0, 2, 3]);
            EmitBranchCall(expand, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            JumpTo(join);
            Mark(ordinary);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(second, at);
            owner.EmitMembershipSelect(0, invalidFilter, [(no, skip), (yes, select)]);
            Mark(select);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2]);
            EmitBranchCall(selector, at);
            keys(append, skip);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 3);
            JumpTo(join);
            Mark(skip);
            ReloadOutgoingY(3, 3);
            Mark(join);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(5, 0);
            EmitRetiredBranch(next, 6, location);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.MoveToX0(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
            EmitBooleanCaseFailure(invalidFilter, CaseSourceLocation(filter));
            EmitBooleanCaseFailure(invalidTest, CaseSourceLocation(test));

            return true;
        }
    }
}
