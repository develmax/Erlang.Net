using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<BeamSourceLocation>? PlanCursorStop(CursorExit exit, bool direct)
        {
            // A stop may consume the stack before returning the untouched
            // cursor. Leave the original cell in the deepest stack slot.
            int start = direct ? 0 : 1;
            if (exit.Tail is not null || exit.Result.Id != -1 - exit.Steps.Count || exit.Steps.Count <= start
                || !direct && exit.Steps[0] is not { Effect: Expr.Call, Arguments: [{ Id: 1 }] })
            {
                return null;
            }

            int heap = 0;
            for (int i = start; i < exit.Steps.Count; ++i)
            {
                var step = exit.Steps[i];
                if (step is not { Effect: null, Pair: false }
                    || step.Arguments.Any(field => field.Literal is null && field.Id != 0
                        && field.Id != (i == 0 ? 1 : -1 - i)))
                {
                    return null;
                }
                heap += step.Words;
            }

            return previous =>
            {
                if (!direct)
                {
                    ReloadOutgoingY(2, 0);
                    EmitRangeTrim(3, 1);
                    EmitBranchCall((Expr.Call)exit.Steps[0].Effect!, previous);
                }

                EmitOwnedRecordHeap(heap, direct ? 0 : 1);
                foreach (var step in exit.Steps.Skip(start))
                {
                    owner.EmitTupleHeader(XRegisterTag, step.Arguments.Length);
                    foreach (var argument in step.Arguments)
                    {
                        if (argument.Literal is { } literal)
                        {
                            owner.LiteralOperand(literal);
                        }
                        else if (argument.Id >= 0)
                        {
                            owner.Operand(YRegisterTag, direct ? 3 - argument.Id : 0);
                        }
                        else
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                    }
                }
                owner.EmitFrameReturn(direct ? 4 : 1);
            };
        }

        private Action? PlanCursorDivider(Clause doubled, Clause single)
        {
            var scope = new CursorBindings();
            if (doubled is not
                {
                    Guard: null, Patterns: [AliasPattern
                    {
                        Left: Erlang.Pattern.Variable source,
                        Right: Erlang.Pattern.List { Items: [Erlang.Pattern.Literal first, Erlang.Pattern.Literal second], Tail: { } skip }
                    },
                    Erlang.Pattern.Variable accumulator]
                }
                || !IsWildcard(skip) || !scope.Bind(source, 0) || !scope.Bind(accumulator, 1)
                || ReadCursorExit(doubled.Body, scope) is not { } matched || PlanCursorExit(matched) is not { } returnBoth
                || single is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal same],
                        Tail: Erlang.Pattern.Variable suffix
                    }, Erlang.Pattern.Variable previous], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call { Arguments: [Expr.Variable rest, var initial] } collect
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable c, Value: Expr.Call transform },
                        Expr.Tuple { Items: [Expr.Tuple pair, Expr.Variable tail] }]
                    }
                }
                || !same.Value.Equals(first.Value) || !DistinctBindings(
                    suffix,
                    previous,
                    a,
                    b,
                    c
                )
                || rest.Name != suffix.Name || !AttributeLiteral.TryNormalizeConstant(initial, out var seed)
                || !MatchesVariables(transform.Arguments, previous) || !MatchesVariables(pair.Items, c, a)
                || tail.Name != b.Name || !TryResolveOrdinaryCallTarget(collect, out _)
                || !ProvesCursorResult(collect, [], 2) || !TryResolveOrdinaryCallTarget(transform, out _))
            {
                return null;
            }

            return () =>
            {
                int shorter = Label();
                int ordinary = Label();
                owner.Op(ExactEqualTest, LabelTag, ordinary);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(first.Value);
                owner.EmitNonemptyList(3, shorter);
                owner.Op(GetHead, XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                owner.Op(ExactEqualTest, LabelTag, shorter);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(second.Value);
                returnBoth();
                Mark(shorter);
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(1, 0);
                owner.EmitConstant(seed, 1);
                owner.MoveToX0(XRegisterTag, 3);
                var at = EmitBranchCall(collect, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(transform, at);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTuplePart(
                    0,
                    0,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    1,
                    2,
                    YRegisterTag
                );
                for (int i = 1; i <= 2; ++i)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, i);
                }
                owner.EmitFrameReturn(1);
                Mark(ordinary);
            };
        }

        private bool TryEmitPredicateCursor(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 2
                || function.Clauses.Count is not (2 or 3 or 5))
            {
                return false;
            }

            bool direct = function.Clauses.Count == 2;
            var step = direct ? function.Clauses[0] : function.Clauses[^1];
            var end = direct ? function.Clauses[^1] : function.Clauses[0];
            var scope = new CursorBindings();
            if (!IsEmptyListPattern(end.Patterns[0]) || ReadCursorReduction(end, 1) is not { } empty
                || step is not
                {
                    Guard: null, Patterns: [var input, Erlang.Pattern.Variable stack],
                    Body: Expr.Case { Value: Expr.Call predicate } choice
                }
                || !ReadBooleanBranches(choice, out var yes, out var no))
            {
                return false;
            }
            if (input is AliasPattern { Left: Erlang.Pattern.Variable whole, Right: var unpacked })
            {
                if (!scope.Bind(whole, 0))
                {
                    return false;
                }
                input = unpacked;
            }
            if (input is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                || !scope.Bind(head, 2) || !scope.Bind(tail, 3) || !scope.Bind(stack, 1)
                || !MatchesVariables(predicate.Arguments, head) || !TryResolveOrdinaryCallTarget(predicate, out _)
                || yes is not Expr.Call
                {
                    Arguments: [Expr.Variable rest, Expr.List
                    {
                        Items: [Expr.Variable item],
                        Tail: Expr.Variable acc
                    }]
                } next || rest.Name != tail.Name || item.Name != head.Name || acc.Name != stack.Name
                || !TryResolveOrdinaryCallTarget(next, out _))
            {
                return false;
            }

            scope.Matched.Add((new(2), new(3)), new(0));
            if (ReadCursorExit(no, scope) is not { } stop || PlanCursorStop(stop, direct) is not { } finish)
            {
                return false;
            }

            Action? guard = null;
            Action? divider = null;
            if (!direct)
            {
                var bindings = new CursorBindings();
                if (function.Clauses[1] is not
                    {
                        Patterns: [AliasPattern
                        {
                            Left: Erlang.Pattern.Variable value,
                            Right: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: { } ignore }
                        },
                        Erlang.Pattern.Variable previous]
                    } row
                    || !IsWildcard(ignore) || !bindings.Bind(value, 0) || !bindings.Bind(previous, 1) || !bindings.Bind(key, 2)
                    || ReadNumericGuardChoices(row.Guard, key) is not { } choices
                    || ReadCursorExit(row.Body, bindings) is not { } exit || PlanCursorExit(exit) is not { } emit
                    || function.Clauses.Count == 5 && (divider = PlanCursorDivider(function.Clauses[2], function.Clauses[3])) is null)
                {
                    return false;
                }

                guard = () =>
                {
                    int accepted = Label();
                    int rejected = Label();
                    EmitNumericGuardChoices(
                        2,
                        0,
                        choices,
                        accepted,
                        rejected
                    );
                    emit();
                    Mark(rejected);
                };
            }

            bool boolean = HasProvenBooleanResult(predicate)
                || predicate.Module is null && localFunctions.TryGetValue((predicate.Function, 1), out var test)
                    && !owner.IsDeclaredNative((test.Name, 1))
                    && test.Clauses.All(clause => clause.Body is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } });
            int nil = owner.nextLabel + (guard is null ? 0 : 2) + (divider is null ? 0 : 2) + (boolean ? 1 : 2);
            owner.EmitNonemptyList(0, nil);
            if (direct)
            {
                EmitFrameAllocation(2, 4);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                ReloadOutgoingY(1, 0);
            }
            else
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                guard!();
                divider?.Invoke();
                EmitFrameAllocation(4, 4);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.MoveToX0(XRegisterTag, 2);
            }

            var at = EmitBranchCall(predicate, location);
            int acceptedBranch = boolean ? 0 : Label();
            int rejectedBranch = Label();
            if (boolean)
            {
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, rejectedBranch);
            }
            else
            {
                owner.EmitMembershipSelect(0, nil + 1, [(Term.A(ErlangBooleanAtoms.False), rejectedBranch),
                    (Term.A(ErlangBooleanAtoms.True), acceptedBranch)]);
                Mark(acceptedBranch);
            }
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, direct ? 1 : 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(direct ? 0 : 1, 0);
            EmitBranchTail(next, 4, at);
            Mark(rejectedBranch);
            finish(at);
            Mark(Label());
            owner.EmitNilTest(XRegisterTag, 0, failure);
            empty();
            if (!boolean)
            {
                Mark(Label());
                EmitCaseEnd(CaseSourceLocation(choice));
            }

            return true;
        }
    }
}
