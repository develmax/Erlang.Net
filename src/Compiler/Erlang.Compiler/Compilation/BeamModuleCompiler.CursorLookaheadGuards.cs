using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<bool>? PlanCursorFault(Expr body, CursorBindings scope)
        {
            if (body is not Expr.Call
                {
                    Arguments: [Expr.Tuple
                    {
                        Items: [Expr.Literal reason, Expr.Call
                        {
                            Arguments: [
                    var source, ..]
                        } describe]
                    }]
                } fail
                || !TryResolveOrdinaryCallTarget(fail, out var module, allowControlTransfer: true)
                || module != ErlangModuleNames.Module || !IsControlTransfer(fail.Function, 1)
                || !TryResolveOrdinaryCallTarget(describe, out _)
                || describe.Arguments.Skip(1).Any(argument => argument is not Expr.Literal))
            {
                return null;
            }
            if (source is Expr.Variable input)
            {
                if (!scope.Names.TryGetValue(input.Name, out var value) || value.Id != 0)
                {
                    return null;
                }
            }
            else if (source is not Expr.List { Items: [Expr.Variable key], Tail: Expr.Variable tail }
                || !scope.Names.TryGetValue(key.Name, out var head) || !scope.Names.TryGetValue(tail.Name, out var rest)
                || !scope.Matched.TryGetValue((head, rest), out var original) || original.Id != 0)
            {
                return null;
            }

            var constants = describe.Arguments.Skip(1).Cast<Expr.Literal>().Select((expr, i) => (expr.Value, Index: i + 1)).ToArray();

            return framed =>
            {
                if (!framed)
                {
                    EmitFrameAllocation(1, 0);
                }

                foreach (var field in framed ? constants : constants.Reverse())
                {
                    owner.EmitConstant(field.Value, field.Index);
                }
                if (framed)
                {
                    ReloadOutgoingY(2, 0);
                    EmitRangeTrim(3, 0);
                }

                var at = EmitBranchCall(describe, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason.Value);
                owner.Operand(XRegisterTag, 0);
                EmitBranchTail(fail, 0, at);
            };
        }

        private bool TryEmitCursorLookaheadGuard(FunctionDefinition function)
        {
            if (function.Arity != 1 || recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                        Tail: Erlang.Pattern.Variable suffix
                    }], Body: Expr.If
                    {
                        Clauses: [
                        {
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Tuple
                                {
                                    Items: [Expr.Literal reason, Expr.List
                                    {
                                        Items: [
                                Expr.Variable a, Expr.Variable b, ..]
                                    } invalid]
                                }]
                            } fail
                        } reject,
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call route }]
                    }
                } pair,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Case { Value: Expr.Call test } choice
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var bad }]
                || !DistinctBindings(first, second, suffix) || first.Name != a.Name || second.Name != b.Name
                || ReadNumericGuardChoices(pair.Guard, first) is not { } starts
                || ReadNumericGuardChoices(reject.Guard, second) is not { } stops
                || invalid.Tail is not null || invalid.Items.Skip(2).Any(field => field is not Expr.Literal)
                || !TryResolveOrdinaryCallTarget(fail, out var module, allowControlTransfer: true)
                || module != ErlangModuleNames.Module || !IsControlTransfer(fail.Function, 1)
                || !DistinctBindings(key, tail) || !MatchesVariables(test.Arguments, key) || !TryResolveOrdinaryCallTarget(test, out _)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Call { Arguments: [Expr.Variable remaining, Expr.List { Items: [Expr.Variable element], Tail: null }] } next
                || remaining.Name != tail.Name || element.Name != key.Name || !TryResolveOrdinaryCallTarget(next, out _))
            {
                return false;
            }

            var two = new CursorBindings();
            var one = new CursorBindings();
            var fallback = new CursorBindings();
            one.Matched.Add((new(1), new(2)), new(0));
            if (!two.Bind(first, 1) || !two.Bind(second, 3) || !two.Bind(suffix, 4)
                || !one.Bind(key, 1) || !one.Bind(tail, 2) || !fallback.Bind(input, 0)
                || ReadCursorExit(route, two) is not { } action || PlanCursorExit(action) is not { } consume
                || PlanCursorFault(no, one) is not { } report || PlanCursorFault(bad, fallback) is not { } empty)
            {
                return false;
            }

            var literal = Cons.From(invalid.Items.Skip(2).Cast<Expr.Literal>().Select(field => field.Value).ToArray());
            int check = Label();
            int stop = Label();
            int advance = Label();
            int single = Label();
            int accepted = Label();
            int denied = Label();
            int other = Label();
            int error = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, single);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitNumericGuardChoices(
                1,
                0,
                starts,
                check,
                single
            );
            EmitNumericGuardChoices(
                3,
                0,
                stops,
                stop,
                advance
            );
            EmitOwnedRecordHeap(2 * ConsHeapWords + 3, 4);
            owner.Op(PutList, XRegisterTag, 3);
            owner.LiteralOperand(literal);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reason.Value);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(fail, location);
            Mark(advance);
            consume();
            Mark(single);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var previous = EmitBranchCall(test, location);
            owner.EmitMembershipSelect(0, error, [(Term.A(ErlangBooleanAtoms.False), denied), (Term.A(ErlangBooleanAtoms.True), accepted)]);
            Mark(accepted);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(next, 3, previous);
            Mark(denied);
            report(true);
            Mark(other);
            empty(false);
            Mark(error);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
