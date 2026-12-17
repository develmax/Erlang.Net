using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Match the list and project the property only after the head tuple
        // guard succeeds. Keep the original argument in the one slot reused
        // for the first map value once the second argument list is built.
        private bool TryEmitProjectedMapValues(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || !owner.CoreMapCallsEnabled || function.IsInlineFailure || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input, Pattern.List
                        {
                            Items: [Pattern.Tuple { Items: var fields }], Tail: Pattern.Variable rest
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Pattern.Variable map, Value: Expr.Call { Arguments: [var property, Expr.Variable info, var initial] } fetch },
                        Expr.Match
                            {
                                Pattern: Pattern.Variable value, Value: Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                                    Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable source, var fallback]
                                }
                            },
                        Expr.Match { Pattern: Pattern.Variable output, Value: Expr.Case { Value: Expr.Variable selected } choice },
                        Expr.Map
                            {
                                Base: null, Fields: [
                                { Exact: false, Key: Expr.Literal { Value: Atom first }, Value: Expr.Call firstCall },
                                { Exact: false, Key: Expr.Literal { Value: Atom second }, Value: Expr.Call secondCall }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    map,
                    value,
                    output
                )
                || !IndependentVariables(
                    fields.Append(rest),
                    input,
                    map,
                    value,
                    output
                )
                || source.Name != map.Name || selected.Name != value.Name
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryFoldSourceConstant(property, out var name)
                || !TryFoldSourceConstant(initial, out var seed) || !TryFoldSourceConstant(fallback, out var missingValue)
                || AtomDispatchOrder.Compare(first, second) >= 0
                || !ReadFormat(firstCall, output, out var firstFormat)
                || secondCall.Arguments is not [var text, Expr.List { Items: [var prefix, Expr.Variable arg], Tail: null }]
                || arg.Name != input.Name || !TryResolveOrdinaryCallTarget(secondCall, out _)
                || !TryFoldSourceConstant(text, out var secondFormat) || !TryFoldSourceConstant(prefix, out var heading))
            {
                return false;
            }

            int field = Array.FindIndex(fields.ToArray(), p => p is Pattern.Variable v && !IsWildcard(v) && v.Name == info.Name);
            if (field < 0)
            {
                return false;
            }

            var bound = fields.Cast<Pattern.Variable>().Concat([rest, input, map, value, output]).ToArray();
            var constants = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            var products = new SortedDictionary<int, SortedDictionary<Atom, (Expr.Call Call, Term Format)>>();
            foreach (var row in choice.Clauses)
            {
                if (row is { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }] }
                    && TryFoldSourceConstant(row.Body, out var literal) && constants.TryAdd(atom, literal))
                {
                    continue;
                }

                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom tag },
                        Pattern.Variable part, ..] elements
                        }], Body: Expr.Call call
                    }
                    || IsWildcard(part) || !IndependentVariables(elements.Skip(1), bound)
                    || !ReadFormat(call, part, out var format))
                {
                    return false;
                }

                if (!products.TryGetValue(elements.Count, out var group))
                {
                    products.Add(elements.Count, group = new(AtomDispatchOrder));
                }

                if (!group.TryAdd(tag, (call, format)))
                {
                    return false;
                }
            }

            if (constants.Count < 2 || products.Count < 2)
            {
                return false;
            }

            int badMap = Label();
            int missing = Label();
            int dispatch = Label();
            int badCase = Label();
            int atoms = Label();
            int join = Label();
            var entriesByArity = products.Keys.Select(arity => (Arity: arity, Label: Label())).ToArray();
            owner.EmitNonemptyList(1, failure);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTupleArityGuard(2, fields.Count, failure);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(2, field, 1);
            owner.EmitConstant(seed, 2);
            owner.EmitConstant(name, 0);
            var at = EmitBranchCall(fetch, location);
            EmitMapTypeTest(0, badMap);
            EmitSelectedMapLookup([(key, 0)], missing);
            JumpTo(dispatch);
            Mark(missing);
            owner.EmitConstant(missingValue, 0);
            Mark(dispatch);
            owner.EmitTupleArityDispatch(badCase, entriesByArity, typeFailure: atoms);
            foreach (var (arity, label) in entriesByArity.Reverse())
            {
                Mark(label);
                owner.EmitTuplePart(0, 0, 1);
                var group = products[arity];
                if (group.Count == 1)
                {
                    var pair = group.Single();
                    EmitColumnComparison(1, pair.Key, badCase);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    FormatValue(0, pair.Value);
                    continue;
                }

                owner.EmitTuplePart(0, 1, 2);
                foreach (var (tag, target) in SelectTags(group.Keys, 1))
                {
                    Mark(target);
                    EmitOwnedRecordHeap(ConsHeapWords, 3);
                    FormatValue(2, group[tag]);
                }
            }

            Mark(atoms);
            foreach (var (atom, target) in SelectTags(constants.Keys, 0))
            {
                Mark(target);
                owner.EmitConstant(constants[atom], 0);
                if (!atom.Equals(constants.First().Key))
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            Singleton(XRegisterTag, 0);
            owner.EmitConstant(firstFormat, 0);
            var next = EmitBranchCall(firstCall, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            Singleton(YRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(heading);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(secondFormat, 0);
            EmitBranchCall(secondCall, next);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                2
            );
            owner.LiteralOperand(first);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(second);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(badMap);
            EmitIndexedBadMap(0, 1, default);
            EmitBooleanCaseFailure(badCase, CaseSourceLocation(choice));

            return true;

            bool ReadFormat(Expr.Call call, Pattern.Variable variable, out Term format)
            {
                format = null!;

                return call.Arguments is [var template, Expr.List { Items: [Expr.Variable item], Tail: null }]
                    && item.Name == variable.Name && TryResolveOrdinaryCallTarget(call, out _)
                    && TryFoldSourceConstant(template, out format);
            }

            IEnumerable<(Atom, int)> SelectTags(IEnumerable<Atom> tags, int register)
            {
                var labels = tags.Select(tag => (tag, Label())).ToArray();
                owner.Op(SelectValue, XRegisterTag, register);
                owner.EmitMembershipSelectTable(badCase, labels.Select(pair => ((Term)pair.tag, pair.Item2)).ToArray());

                return labels.Reverse();
            }

            void Singleton(int tag, int register)
            {
                owner.Op(PutList, tag, register);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 1);
            }

            void FormatValue(int register, (Expr.Call Call, Term Format) branch)
            {
                Singleton(XRegisterTag, register);
                owner.EmitConstant(branch.Format, 0);
                EmitBranchCall(branch.Call, at);
                JumpTo(join);
            }
        }

        private bool TryEmitProjectedFormatting(FunctionDefinition function, int failure)
        {
            if (TryEmitProjectedMapValues(function, failure))
            {
                return true;
            }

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
