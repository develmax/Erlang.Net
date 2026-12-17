using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Relayed variables retain a type only when every external seed has
        // that type and the back edge forwards the very same binding. For a
        // case arm use the assignments of that arm, never a sibling's scope.
        private bool HasRecursiveColumnFact(
            FunctionDefinition function,
            Expr.Call recurse,
            int column,
            Func<Expr, bool> test
        )
        {
            bool seeded = false;

            return HasClosedRelayedInputs(function, column, Accept) && seeded;

            bool Accept(FunctionDefinition caller, Expr.Call site, int index)
            {
                if (ReferenceEquals(site, recurse))
                {
                    return true;
                }

                if (HasKnownArgumentBinding(
                    caller,
                    site,
                    index,
                    test
                ))
                {
                    seeded = true;

                    return true;
                }

                if (site.Arguments[index] is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, site))
                    {
                        continue;
                    }

                    // The invocation may be dominated by a binding in a
                    // single if or case arm. Sibling branches cannot supply it.
                    foreach (var decision in LocalFunctionEntries.Walk(clause.Body))
                    {
                        var branches = decision switch
                        {
                            Expr.Case choice => choice.Clauses,
                            Expr.If conditional => conditional.Clauses,
                            _ => null
                        };
                        if (branches is null)
                        {
                            continue;
                        }

                        foreach (var branch in branches)
                        {
                            if (branch.Body is Expr.Sequence sequence && HasUnshadowedInvocation(branch, site)
                                && LocalFunctionEntries.Walk(sequence).Any(x => ReferenceEquals(x, site))
                                && sequence.Items.TakeWhile(item => !LocalFunctionEntries.Walk(item).Any(x => ReferenceEquals(x, site)))
                                    .Any(item => item is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var source }
                                        && name.Name == variable.Name && test(source)))
                            {
                                seeded = true;

                                return true;
                            }
                        }
                    }
                }

                return false;
            }
        }

        private bool ReturnsConvertedTuple(Expr expression) => expression switch
        {
            Expr.Tuple or Expr.Literal { Value: TupleTerm } => true,
            Expr.Call { Function: AutoImportNames.ListToTuple, Arguments.Count: 1 } conversion when owner.ResolvesErlangBif(conversion) => true,
            Expr.Sequence { Items: [.., var last] } => ReturnsConvertedTuple(last),
            Expr.Call call when HasOrdinaryClosedTryTarget(call) =>
                localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(row =>
                    (row.Body is Expr.Sequence { Items: [.., var result] } ? result : row.Body) is
                        Expr.Call { Function: AutoImportNames.ListToTuple, Arguments.Count: 1 } finish
                    && owner.ResolvesErlangBif(finish)),
            _ => false
        };

        private static bool IsNumberExit(Expr expression) => expression switch
        {
            Expr.Literal { Value: Integer or FloatTerm } => true,
            Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply } => true,
            Expr.Sequence { Items: [.., var last] } => IsNumberExit(last),
            Expr.If test => test.Clauses.All(row => IsNumberExit(row.Body)),
            Expr.Case choice => choice.Clauses.All(row => IsNumberExit(row.Body)),
            _ => false
        };

        private bool TryEmitIndexedConsMap(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable index], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable input],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { Function: AutoImportNames.Element } read],
                        Tail: Expr.Call step
                    }
                },
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable], Body: var done }]
                || !DistinctBindings(index, tail, input) || !MatchesVariables(read.Arguments, index, input)
                || !owner.ResolvesErlangBif(read) || !IsEmptyListPattern(empty) || !IsNilExpression(done)
                || !MatchesVariables(step.Arguments, tail, input) || step.Function != function.Name || !HasOrdinaryClosedTryTarget(step))
            {
                return false;
            }

            bool tuple = HasRecursiveColumnFact(
                function,
                step,
                1,
                ReturnsConvertedTuple
            );
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(read, location);
            EmitElementInstruction(0);
            owner.Operand(XRegisterTag, 2);
            if (tuple)
            {
                owner.EmitTypedRegister(1, TupleTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            EmitBranchCall(step, CallLocation(read, location));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitOffsetTupleUpdates(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable index, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable offset, Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable rest, Expr.Variable kept, Expr.Call
                        {
                            Function: AutoImportNames.Setelement, Arguments: [
                                    Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                Left: Expr.Variable field, Right: Expr.Variable baseValue
                            } compute,
                                    Expr.Variable original, Expr.Variable replacement]
                        } apply]
                    } step
                },
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable final],
                    Body: Expr.Variable result
                }]
                || !DistinctBindings([index, value, tail, offset, input]) || !IsEmptyListPattern(empty)
                || !IndependentVariables([unused, final]) || IsWildcard(final) || final.Name != result.Name
                || rest.Name != tail.Name || kept.Name != offset.Name || field.Name != index.Name || baseValue.Name != offset.Name
                || original.Name != input.Name || replacement.Name != value.Name || !owner.ResolvesErlangBif(apply)
                || step.Function != function.Name || !HasOrdinaryClosedTryTarget(step))
            {
                return false;
            }

            bool numeric = HasRecursiveColumnFact(
                function,
                step,
                1,
                IsNumberExit
            );
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 2, failure);
            owner.EmitTuplePart(3, 0, 0);
            var at = location;
            owner.EmitArithmeticLine(compute.SourceLine, ref at);
            EmitCheckedArithmetic(compute.Operator, 5);
            owner.Operand(XRegisterTag, 0);
            if (numeric)
            {
                owner.EmitTypedRegister(1, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }
            owner.Operand(XRegisterTag, 0);

            EmitFrameAllocation(5, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(3, 1, 1);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            at = EmitBranchCall(apply, at);
            Load(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            Load(0);
            EmitRetiredBranch(step, 2, at);

            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
