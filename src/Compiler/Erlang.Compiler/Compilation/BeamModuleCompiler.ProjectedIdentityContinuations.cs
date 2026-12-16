using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedMapFieldTail(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                { Guard: null, Body: Expr.Call call } clause
                ]
                || !TryResolveOrdinaryCallTarget(call, out string? module) || module is not null
                || call.Arguments.Any(argument => argument is not Expr.Variable))
            {
                return TryEmitLiteralMapFieldTail(function);
            }

            if (ReadEntryMapProjection(clause) is not { } projection
                || projection.Fields.Any(field => !call.Arguments.OfType<Expr.Variable>().Any(value => value.Name == field.Variable.Name))
                || ReadEntryCall(call, projection.Parameters) is not { } tail)
            {
                return false;
            }

            EmitEntryMapProjection(projection, function.Arity, owner.nextLabel - 2);
            EmitEntryCallArguments(tail);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(LabelTag, entries[(call.Function, call.Arguments.Count)]);

            return true;
        }

        private sealed record EntryMapProjection(
            int Input,
            (Atom Key, Pattern.Variable Variable)[] Fields,
            string[] Parameters
        );

        private static EntryMapProjection? ReadEntryMapProjection(Clause clause)
        {
            int mapInput = -1;
            (Atom Key, Pattern.Variable Variable)[]? fields = null;
            var parameters = new List<string>();
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                Pattern shape = clause.Patterns[index];
                if (shape is Pattern.Variable parameter)
                {
                    parameters.Add(parameter.Name);
                    continue;
                }

                string aliasName = VariableScopeNames.Wildcard;
                if (shape is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var aliased))
                {
                    aliasName = binding.Name;
                    shape = aliased;
                }

                if (mapInput >= 0 || shape is not MapPattern map
                    || ReadAtomMapFields(map) is not { Length: > 0 } projected
                    || projected.Any(field => field.Variable.Name == VariableScopeNames.Wildcard))
                {
                    return null;
                }

                mapInput = index;
                fields = projected;
                parameters.Add(aliasName);
            }

            if (fields is null || clause.Patterns.Count + fields.Length >= FirstReservedXRegister)
            {
                return null;
            }

            parameters.AddRange(fields.Select(field => field.Variable.Name));
            string[] names = parameters.Where(name => name != VariableScopeNames.Wildcard).ToArray();
            if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            {
                return null;
            }

            return new EntryMapProjection(mapInput, fields, parameters.ToArray());
        }

        private void EmitEntryMapProjection(EntryMapProjection projection, int arity, int failure)
        {
            // Keep the original X arguments intact on either failure. As in beam_block,
            // a later independent extraction precedes earlier ones in the combined list.
            int mapInput = projection.Input;
            var fields = projection.Fields;
            EmitMapTest(mapInput, failure);
            owner.Op(GetMapElements, LabelTag, failure);
            owner.EmitTypedRegister(mapInput, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            for (int index = fields.Length - 1; index >= 0; index--)
            {
                owner.LiteralOperand(fields[index].Key);
                owner.Operand(XRegisterTag, arity + index);
            }
        }

        private sealed record ForwardedMapReturn(string Source, SortedDictionary<Term, Term?> Fields);

        private ForwardedMapReturn? ReadForwardedMapReturn(ForwardedCall? forwarded)
        {
            if (forwarded is not
                {
                    Result: { } result,
                    ReusedInput: null,
                    Continuation.Items: [Expr.Map { Base: Expr.Variable source, Fields.Count: > 0 } map]
                }
                || source.Name == result || !owner.entryMatchedMapUpdates.Contains(map))
            {
                return null;
            }

            // A null field operand denotes the second call's result. Every
            // other field is a constant, so no other Y origin can be read.
            var fields = new SortedDictionary<Term, Term?>(MapExpressionKeyOrder);
            foreach (MapField field in map.Fields)
            {
                if (field.Exact || !AttributeLiteral.TryNormalizeConstant(field.Key, out Term key))
                {
                    return null;
                }

                Term? value = null;
                if (field.Value is not Expr.Variable variable || variable.Name != result)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(field.Value, out Term constant))
                    {
                        return null;
                    }

                    value = constant;
                }

                if (!fields.TryAdd(key, value))
                {
                    return null;
                }
            }

            return fields.Values.Any(value => value is null) ? new ForwardedMapReturn(source.Name, fields) : null;
        }

        private bool TryEmitCapturedBooleanContinuation(
            Expr.Sequence rest,
            string input,
            BeamSourceLocation previous
        )
        {
            if (rest.Items is not
                [
                Expr.Binary
                {
                    Operator: ErlangOperators.OrElse or ErlangOperators.AndAlso,
                    Left: Expr.Call { Arguments: [Expr.Fun { SelfName: null } first, Expr.Variable leftValue] } left,
                    Right: Expr.Call { Arguments: [Expr.Fun { SelfName: null } second, Expr.Variable rightValue] } right
                } choice
                ]
                || leftValue.Name != input || rightValue.Name != input
                || !owner.HasBooleanCallResult(left, entries.ContainsKey((left.Function, left.Arguments.Count)))
                || !TryResolveOrdinaryCallTarget(left, out string? leftModule) || leftModule is null
                || !TryResolveOrdinaryCallTarget(right, out string? rightModule)
                || rightModule is null or ErlangModuleNames.Module
                || IsTrappingTailBif(rightModule, right.Function, right.Arguments.Count))
            {
                return false;
            }

            var scope = variables.Keys.Append(input).Select(name => (Erlang.Pattern)new Pattern.Variable(name)).ToArray();
            if (ReadUsedEntryParameters(new Clause(scope, null, first)) is not { } firstUses
                || ReadUsedEntryParameters(new Clause(scope, null, second)) is not { } secondUses
                || firstUses.Contains(input) || secondUses.Contains(input))
            {
                return false;
            }

            // The first closure consumes its captures before the result is
            // saved. A slot still captured by the other arm cannot be reused.
            int retired = firstUses.Where(name => !secondUses.Contains(name))
                .Select(name => variables[name]).DefaultIfEmpty(-1).Min();
            if (retired < 0)
            {
                return false;
            }

            owner.EmitClosureAllocation(firstUses.Count, 1, 1);
            EmitGeneralClosure(first, heapChecked: true, destination: 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                retired
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitCallLine(left, previous);
            Call(leftModule, left.Function, left.Arguments.Count);

            // The left call has a boolean success type. Exceptions still
            // escape from the original call site. Return the short-circuit
            // value unchanged, materializing the other closure only on demand.
            int evaluateRight = Label();
            string shortCircuit = choice.Operator == ErlangOperators.OrElse ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False;
            owner.EmitAtomTest(0, shortCircuit, evaluateRight);
            owner.EmitFrameReturn(frameSize);
            Mark(evaluateRight);
            EmitGeneralClosure(second);
            owner.MoveRegister(
                YRegisterTag,
                retired,
                XRegisterTag,
                1
            );
            EmitPreparedFrameTail(
                new EntryCall(
                    right,
                    rightModule,
                    [],
                    []
                ),
                CallLocation(left, previous),
                frameSize
            );

            return true;
        }

        private bool TryEmitLiteralMapFieldTail(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Arity >= FirstReservedXRegister || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Call { Module: not (null or ErlangModuleNames.Module) } call
                } clause
                ])
            {
                return false;
            }

            var parameters = new string[function.Arity];
            int mapInput = -1;
            Atom? key = null;
            Atom? value = null;
            for (int index = 0; index < parameters.Length; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable parameter)
                {
                    parameters[index] = parameter.Name;
                    continue;
                }

                if (mapInput >= 0 || clause.Patterns[index] is not AliasPattern alias
                    || !TryReadPatternAlias(alias, out Pattern.Variable binding, out Pattern shape)
                    || shape is not MapPattern
                    {
                        Fields:
                        [
                            { Key: Expr.Literal { Value: Atom field }, Value: Pattern.Literal { Value: Atom expected } }
                        ]
                    } || binding.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                mapInput = index;
                parameters[index] = binding.Name;
                key = field;
                value = expected;
            }

            string[] named = parameters.Where(name => name != VariableScopeNames.Wildcard).ToArray();
            if (mapInput < 0 || key is null || value is null
                || named.Distinct(StringComparer.Ordinal).Count() != named.Length
                || !call.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == parameters[mapInput])
                || ReadEntryCall(call, parameters) is not { Module: { } module } tail)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int destination = function.Arity;
            EmitMapTest(mapInput, failure);
            owner.Op(GetMapElements, LabelTag, failure);
            owner.EmitTypedRegister(mapInput, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, destination);
            owner.EmitAtomTest(destination, value.Name, failure);

            EmitEntryCallArguments(tail);
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module, call.Function, call.Arguments.Count));

            return true;
        }

        private bool TryEmitIdentityFailureCallChain(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity < 4
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable options] } prepare,
                        Clauses:
                            [
                            {
                                Guard: null,
                                Patterns: [Pattern.Literal { Value: Atom preparedTag }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Variable readSource, Expr.Literal key] } read,
                                    Clauses:
                                        [
                                        {
                                            Guard: null,
                                            Patterns: [Pattern.Tuple
                                            {
                                                Items: [Pattern.Literal { Value: Atom resultTag }, Pattern.Variable payload]
                                            }],
                                            Body: Expr.Sequence
                                            {
                                                Items:
                                                    [
                                                        Expr.Match
                                                    {
                                                        Pattern: Pattern.Variable merged,
                                                        Value: Expr.If
                                                        {
                                                            Clauses:
                                                                [
                                                                {
                                                                    Guard: Expr.Binary
                                                                    {
                                                                        Operator: ErlangOperators.ExactEqual,
                                                                        Left: Expr.Variable compared,
                                                                        Right: Expr.Literal { Value: Atom discriminator }
                                                                    },
                                                                    Body: Expr.Literal selected
                                                                },
                                                                {
                                                                    Guard: Expr.Literal { Value: Atom { Name: "true" } },
                                                                    Body: Expr.Call { Arguments: [Expr.Variable mode] } alternate
                                                                }
                                                                ]
                                                        }
                                                    },
                                                        Expr.Case
                                                    {
                                                        Value: Expr.Call invoke,
                                                        Clauses:
                                                            [
                                                            {
                                                                Patterns: [Pattern.Literal { Value: Atom invokeTag }],
                                                                Guard: Expr.Binary
                                                                {
                                                                    Operator: ErlangOperators.ExactNotEqual,
                                                                    Left: Expr.Variable checkedMode,
                                                                    Right: Expr.Literal { Value: Atom rejectedMode }
                                                                },
                                                                Body: Expr.Call tailCall
                                                            },
                                                                var invokeFailure
                                                            ]
                                                    }
                                                    ]
                                            }
                                        },
                                            var readFailure
                                        ]
                                }
                            },
                                var prepareFailure
                            ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || !discriminator.Equals(rejectedMode)
                || !TryResolveOrdinaryCallTarget(prepare, out string? prepareModule)
                || !TryResolveOrdinaryCallTarget(read, out string? readModule)
                || !TryResolveOrdinaryCallTarget(alternate, out string? alternateModule)
                || !TryResolveOrdinaryCallTarget(invoke, out string? invokeModule)
                || !TryResolveOrdinaryCallTarget(tailCall, out string? tailModule) || tailModule is not null)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            int width = parameters.Length;
            Pattern.Variable[] prefix = parameters[..^2];
            Pattern.Variable last = parameters[^1];
            if (!DistinctBindings([.. parameters, payload, merged])
                || source.Name != prefix[0].Name || readSource.Name != source.Name || options.Name != parameters[^2].Name
                || compared.Name != last.Name || mode.Name != last.Name || checkedMode.Name != last.Name
                || !UsesParameters(invoke, [.. prefix, merged]) || !UsesParameters(tailCall, [.. prefix, payload, last])
                || !ReturnsFreshIdentity(prepareFailure) || !ReturnsFreshIdentity(readFailure) || !ReturnsFreshIdentity(invokeFailure))
            {
                return false;
            }

            int failed = Label();
            int compute = Label();
            int ready = Label();
            int resultRegister = prefix.Length;
            EmitFrameAllocation(width, width);
            EmitFrameInitialization(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                width - 1,
                YRegisterTag,
                1
            );
            for (int index = prefix.Length - 1; index >= 0; index--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    index,
                    YRegisterTag,
                    width - index - 1
                );
            }

            owner.MoveRegister(
                XRegisterTag,
                width - 2,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(prepare, location);
            Call(prepareModule, prepare.Function, 2);
            owner.EmitAtomTest(0, preparedTag.Name, failed);

            owner.EmitConstant(key.Value, 1);
            owner.MoveRegister(
                YRegisterTag,
                width - 1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(read, CallLocation(prepare, location));
            Call(readModule, read.Function, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                0,
                resultTag,
                2
            );
            EmitModeTest(ExactEqualTest, compute);
            owner.EmitConstant(selected.Value, resultRegister);
            JumpTo(ready);
            Mark(compute);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(alternate, CallLocation(read, location));
            Call(alternateModule, alternate.Function, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                resultRegister
            );
            Mark(ready);
            LoadPrefix();
            owner.EmitCallLine(invoke, CallLocation(alternate, location));
            Call(invokeModule, invoke.Function, invoke.Arguments.Count);
            owner.EmitAtomTest(0, invokeTag.Name, failed);
            EmitModeTest(ExactNotEqualTest, failed);

            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, resultRegister);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                width - 1
            );
            LoadPrefix();
            EmitPreparedFrameTail(new EntryCall(
                tailCall,
                tailModule,
                [],
                []
            ), CallLocation(invoke, location), width);

            Mark(failed);
            owner.EmitFrameReturn(width);

            return true;

            static bool UsesParameters(Expr.Call call, Pattern.Variable[] expected) =>
                call.Arguments.Count == expected.Length && call.Arguments.Zip(expected)
                    .All(pair => pair.First is Expr.Variable value && value.Name == pair.Second.Name);

            bool ReturnsFreshIdentity(Clause branch) => branch is
            { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable variable }
                && other.Name == variable.Name && other.Name != VariableScopeNames.Wildcard
                && other.Name != payload.Name && other.Name != merged.Name
                && !parameters.Any(parameter => parameter.Name == other.Name);

            void EmitModeTest(byte opcode, int failure)
            {
                owner.Op(opcode, LabelTag, failure);
                owner.Operand(YRegisterTag, 1);
                owner.LiteralOperand(discriminator);
            }

            void LoadPrefix()
            {
                for (int index = prefix.Length - 1; index >= 0; index--)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        width - index - 1,
                        XRegisterTag,
                        index
                    );
                }
            }
        }
    }
}
