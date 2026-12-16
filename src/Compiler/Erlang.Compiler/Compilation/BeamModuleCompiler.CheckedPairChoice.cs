using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Both payloads are needed at the tag dispatch. Keep the original
        // result until the literal payload test has succeeded as well.
        private bool TryEmitCheckedPairChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Call producer, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable field]
                                }],
                                Body: Expr.Variable result
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Literal reason]
                                }],
                                Body: Expr.Call fail
                            }
                    ]
                        } choice
                    }]
                || !DistinctBindings(input, field) || field.Name != result.Name || accepted.Equals(rejected)
                || !MatchesVariables(producer.Arguments, input) || !BindColumnCall(ref producer)
                || ReadEntryCall(fail, [], allowControlTransfer: true) is not { } error)
            {
                return false;
            }

            int first = Label();
            int second = Label();
            int invalid = Label();
            bool valueFirst = MapKeyOrder.Compare(accepted, rejected) > 0;
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(producer, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, invalid, [(valueFirst ? rejected : accepted, second),
                (valueFirst ? accepted : rejected, first)]);
            Emit(first, valueFirst);
            Emit(second, !valueFirst);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;

            void Emit(int label, bool project)
            {
                Mark(label);
                if (project)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.EmitFrameReturn();

                    return;
                }

                EmitColumnComparison(2, reason.Value, invalid);
                EmitEntryCallArguments(error);
                EmitPreparedFrameTail(error, at, 0);
            }
        }

        // For a private search, recursive edges pass the unmodified
        // tail. Only a proof at every other call site removes the nil test.
        private bool TryEmitFirstAcceptedHead(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head],
                        Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Case { Value: Expr.Call predicate } choice
                },
                { Guard: null, Patterns: [var empty], Body: var fallback }]
                || !DistinctBindings(head, tail) || !IsEmptyListPattern(empty)
                || !TryFoldSourceConstant(fallback, out var defaultValue)
                || !MatchesVariables(predicate.Arguments, head) || !BindColumnCall(ref predicate)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Variable selected || selected.Name != head.Name
                || no is not Expr.Call { Module: null, DynamicRemote: false } retry
                || retry.Function != function.Name || !MatchesVariables(retry.Arguments, tail)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool seeded = false;
            bool proper = CanUseEntryTypeFacts() && HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (caller.Name == function.Name && caller.Arity == function.Arity)
                {
                    return ReferenceEquals(call, retry);
                }

                seeded = true;
                var actual = call.Arguments[0];
                if ((InferPairFacts(actual) & PairFacts.ProperList) != 0)
                {
                    return true;
                }

                return actual is Expr.Variable name && caller.Clauses.Any(row =>
                    row.Body is Expr.Sequence { Items: [.., var last] } sequence && ReferenceEquals(last, call)
                    && sequence.Items.SkipLast(1).Any(item => item is Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable binding, Value: var value
                    } && binding.Name == name.Name && (InferPairFacts(value) & PairFacts.ProperList) != 0));
            }
            ) && seeded;

            const int frame = 2;
            int accept = Label();
            int advance = Label();
            int exhausted = Label();
            int invalid = Label();
            EmitProjectionTest(IsNonemptyList, 0, exhausted);
            EmitFrameAllocation(1, frame);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(predicate, location);
            EmitAtomMatrixSelection(0, invalid, [(Term.A(ErlangBooleanAtoms.False), advance),
                (Term.A(ErlangBooleanAtoms.True), accept)]);
            Mark(accept);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(frame);
            Mark(advance);
            ReloadOutgoingY(0, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame);
            Mark(exhausted);
            if (!proper)
            {
                EmitProjectionTest(IsNil, 0, failure);
            }

            owner.EmitConstant(defaultValue, 0);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;
        }
    }
}
