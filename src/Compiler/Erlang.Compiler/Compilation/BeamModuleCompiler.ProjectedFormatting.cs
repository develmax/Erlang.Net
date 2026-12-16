using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedFormatting(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return function.Arity switch
            {
                2 => TryEmitClosedTupleApplication(function, failure),
                3 => TryEmitProjectedArguments(function),
                _ => false
            };
        }

        private bool TryEmitClosedTupleApplication(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Patterns: [AliasPattern alias, Erlang.Pattern.Variable callback],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var tupleTest, Right: var functionTest },
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                                Value: Expr.Apply { Function: Expr.Variable variable } apply
                            },
                                Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, Expr.Variable field] } finish
                            ]
                    }
                }
                ]
                || !TryReadPatternAlias(alias, out var whole, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || !DistinctBindings(
                    whole,
                    callback,
                    left,
                    right
                ) || !IndependentVariables(
                    tuple.Items,
                    whole,
                    callback,
                    left,
                    right
                )
                || !IsUnaryEntryTest(tupleTest, AutoImportNames.IsTuple, whole) || !IsUnaryEntryTest(functionTest, AutoImportNames.IsFunction, callback)
                || variable.Name != callback.Name || !MatchesVariables(apply.Arguments, whole)
                || first.Name != left.Name || second.Name != right.Name || !TryResolveOrdinaryCallTarget(finish, out _))
                return false;

            int index = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable v && !IsWildcard(v) && v.Name == field.Name);
            if (index < 0)
                return false;

            // Replace call_fun only if every incoming reference is the very
            // same closed lifted function and the original tuple is preserved.
            string? target = null;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, site) =>
                {
                    if (caller.Clauses is not
                        [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable input],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun
                                    { SelfName: null, Clauses: [{ Patterns.Count: 1 }] } closure
                                },
                                    Expr.Call { Arguments: [Expr.Variable source, Expr.Variable argument] } invoke]
                            }
                        }
                        ]
                        || !ReferenceEquals(invoke, site) || !DistinctBindings(input, binding)
                        || input.Name != source.Name || argument.Name != binding.Name || !HasClosureInputs(closure, [input])
                        || LocalFunctionEntries.Walk(caller.Clauses[0].Body).Count(e => e is Expr.Fun) != 1)
                        return false;

                    int ordinal = closure.CoreOrdinal ?? 0;
                    string name = owner.ReadSsaClosureName(caller, closure, ordinal) ?? AnonymousClosureName(caller, ordinal);
                    if (target is not null && target != name || entries.ContainsKey((name, 1)))
                    {
                        return false;
                    }

                    target = name;

                    return true;
                }
            ) || target is null)
                return false;

            int entry = owner.DeferListClosureTarget(target);
            int bad = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, failure);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.EmitFieldCall(1, entry);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTuplePart(
                0,
                index,
                2,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitProtectedProjectionTail(finish, 1, at);
            Mark(bad);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitProjectedArguments(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple first, Value: Expr.Variable left } checkOne,
                            Expr.Match { Pattern: Erlang.Pattern.Tuple second, Value: Expr.Variable right } checkTwo,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [var format, Expr.List
                                {
                                    Tail: null, Items: [.., Expr.Binary
                                    {
                                        Operator: ErlangOperators.IntegerDivide or ErlangOperators.Remainder,
                                        Left: Expr.Variable number,
                                        Right: Expr.Literal { Value: Integer divisor }
                                    } operation]
                                } args]
                            } build
                        },
                            Expr.Call finish]
                    }
                }
                ]
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    result
                ) || left.Name != a.Name || right.Name != b.Name || number.Name != c.Name
                || first.Items.Count < 2 || second.Items.Count < 2 || args.Items.Count >= FirstReservedXRegister
                || !IndependentVariables(
                    first.Items.Concat(second.Items),
                    a,
                    b,
                    c,
                    result
                )
                || !TryFoldSourceConstant(format, out var pattern) || !TryResolveOrdinaryCallTarget(build, out _)
                || !MatchesVariables(finish.Arguments, result) || !TryResolveOrdinaryCallTarget(finish, out _))
                return false;

            var fields = first.Items.Concat(second.Items).Cast<Erlang.Pattern.Variable>().ToArray();
            if (fields.Any(IsWildcard) || !MatchesVariables(args.Items.SkipLast(1).ToArray(), fields))
                return false;

            int badSecond = Label();
            int badFirst = Label();
            EmitTupleArityGuard(0, first.Items.Count, badFirst);
            EmitTupleArityGuard(1, second.Items.Count, badSecond);
            var at = location;
            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            EmitChainArithmetic(operation.Operator, 3);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(divisor);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(3, 0, 2 * args.Items.Count);
            int free = 3;
            var secondFields = Project(1, second.Items.Count);
            var firstFields = Project(0, first.Items.Count);
            EmitFormatCons(
                XRegisterTag,
                2,
                null,
                0,
                2
            );
            int tail = 2;
            Append(secondFields, 1, 1);
            Append(firstFields, 0, 1);
            owner.EmitConstant(pattern, 0);
            at = EmitBranchCall(build, at);
            EmitProtectedProjectionTail(finish, 0, at);
            Mark(badSecond);
            owner.EmitLine(new(checkTwo.PreprocessorFile ?? location.File, checkTwo.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 1);
            Mark(badFirst);
            owner.EmitLine(new(checkOne.PreprocessorFile ?? location.File, checkOne.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            int[] Project(int input, int size)
            {
                var registers = new int[size];
                for (int i = 0; i < size; i++)
                {
                    int destination = i == size - 1 ? input : free++;
                    registers[i] = destination;
                    owner.EmitTuplePart(input, i, destination);
                }

                return registers;
            }

            void Append(int[] values, int temporary, int final)
            {
                for (int i = values.Length - 1; i >= 0; i--)
                {
                    int destination = i == 0 ? final : temporary;
                    EmitFormatCons(
                        XRegisterTag,
                        values[i],
                        XRegisterTag,
                        tail,
                        destination
                    );
                    tail = destination;
                }
            }
        }
    }
}
