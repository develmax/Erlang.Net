using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record CallbackProduct(
        string Outer,
        string Inner,
        int Width,
        int[] Operands,
        int InnerSource,
        int Remainder,
        Expr.Apply Apply
    );

    private readonly Dictionary<(string Name, int Arity), CallbackProduct> callbackProducts = [];

    private sealed partial class GeneralEmitter
    {
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractMappedCallbackProduct(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation fallback,
                HashSet<(string Name, int Arity)> declared,
                IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
            )
        {
            if (compiler.ModuleOptimizationDisabled || !compiler.SsaTypeInferenceEnabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Patterns: [MapPattern map, Erlang.Pattern.Variable payload, Erlang.Pattern.Variable token, Erlang.Pattern.Variable callback],
                    Guard: not null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Arguments: [
                                    Expr.ListComprehension
                                {
                                    Items: [Expr.Apply
                                    {
                                        Function: Expr.Variable invoked, Arguments: [Expr.Tuple tuple]
                                    } apply],
                                    Qualifiers: [
                                            ComprehensionQualifier.Generator
                                    {
                                        Strict: false, Pattern: Erlang.Pattern.Variable first, Source: Expr.Variable left
                                    },
                                            ComprehensionQualifier.Generator
                                    {
                                        Strict: false, Pattern: Erlang.Pattern.Variable second, Source: Expr.Variable right
                                    }
                                        ]
                                } comprehension
                                ]
                            }
                        },
                            Expr.Tuple { Items: [Expr.Variable saved, Expr.Variable output] }
                        ]
                    }
                } clause,
                { Guard: null } other
                ] || !other.Patterns.All(IsEffectWildcard) || ReadAtomMapFields(map) is not { Length: >= 2 } fields
                    || !DistinctBindings([payload, token, callback, result, first, second, .. fields.Select(field => field.Variable)])
                    || callback.Name != invoked.Name || output.Name != result.Name || fields[^1].Variable.Name != left.Name
                    || !fields.Any(field => field.Variable.Name == right.Name) || right.Name == left.Name
                    || !fields.Any(field => field.Variable.Name == saved.Name) || tuple.Items.Count == 0
                    || !HasOnlyLocalCalls(
                        function,
                        4,
                        compiler.exportedFunctions,
                        localFunctions,
                        HasKnownSource
                    ))
            {
                return null;
            }

            // Direct entry parameters precede values introduced by the map match.
            // Give the existing letrec planner its lexical environment in
            // reverse projection order without modifying the original guards.
            var bindings = new Erlang.Pattern[] { payload, token, callback }.Concat(fields.Reverse().Select(pair => pair.Variable)).ToArray();
            var lexical = clause with { Patterns = bindings, Guard = null };
            string outer = MappingName(function.Name, function.Arity);
            string inner = MappingName(
                function.Name,
                function.Arity,
                1,
                1
            );
            if (compiler.PlanRecursiveListGenerators(
                function,
                comprehension,
                lexical,
                fallback,
                outer,
                inner,
                declared,
                localFunctions
            ) is not { } plan || plan.Call.Arguments.Count != bindings.Length
                    || plan.Inner.Function.Arity != bindings.Length + 2
                    || plan.Call.Arguments is not [Expr.Variable start, Expr.Variable context, Expr.Variable key, Expr.Variable callable, ..]
                    || start.Name != left.Name || context.Name != payload.Name || key.Name != token.Name || callable.Name != callback.Name
                    || plan.Inner.Function.Arity >= FirstReservedXRegister)
            {
                return null;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [second.Name] = 0, [first.Name] = bindings.Length + 1 };
            for (int i = 1; i < plan.Call.Arguments.Count; i++)
            {
                if (plan.Call.Arguments[i] is not Expr.Variable variable || !registers.TryAdd(variable.Name, i))
                {
                    return null;
                }
            }

            int[] operands = tuple.Items.Select(item => item is Expr.Variable field ? registers.GetValueOrDefault(field.Name, -1) : -1).ToArray();
            if (operands.Any(register => register < 0) || !registers.TryGetValue(right.Name, out int innerSource))
            {
                return null;
            }

            var product = new CallbackProduct(
                outer,
                inner,
                bindings.Length,
                operands,
                innerSource,
                bindings.Length,
                apply
            );
            var outerId = (outer, plan.Outer.Function.Arity);
            var innerId = (inner, plan.Inner.Function.Arity);
            declared.Add(outerId);
            declared.Add(innerId);
            compiler.callbackProducts.Add((function.Name, function.Arity), product);
            compiler.callbackProducts.Add(outerId, product);
            compiler.callbackProducts.Add(innerId, product);
            compiler.recursiveDefinitionOrder.Add((function.Name, function.Arity), [innerId, outerId]);
            var body = BeamTargetedInlining.Rewrite(
                clause.Body,
                expression => expression,
                rewriteScope: expression => ReferenceEquals(expression, comprehension) ? plan.Call : null
            );

            return (function with { Clauses = [clause with { Body = body }, other] }, [plan.Inner, plan.Outer]);

            bool HasKnownSource(FunctionDefinition caller, Expr.Call site)
            {
                if (site.Arguments is not [Expr.Variable options, _, Expr.Variable marker, var fn]
                    || ReadExternalFunctionLiteral(fn) is not { Arity: 1 }
                    || caller.Clauses is not [{ Body: Expr.Sequence sequence } row] || !HasUnshadowedInvocation(row, site))
                {
                    return false;
                }

                bool fresh = false;
                bool merged = false;
                foreach (var step in sequence.Items)
                {
                    if (LocalFunctionEntries.Walk(step).Any(item => ReferenceEquals(item, site)))
                    {
                        return fresh && merged;
                    }

                    if (step is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call { DynamicRemote: false } producer
                        })
                    {
                        fresh |= marker.Name == binding.Name && producer is { Function: AutoImportNames.MakeRef, Arguments: [] }
                            && compiler.ResolvesErlangBif(producer);
                        merged |= options.Name == binding.Name && producer is
                        { Module: MapModuleNames.Module, Function: MapModuleNames.Merge, Arguments.Count: 2 };
                    }
                }

                return false;
            }
        }

        private bool TryEmitCallbackProductLoop(FunctionDefinition function)
        {
            if (!owner.callbackProducts.TryGetValue((function.Name, function.Arity), out var plan)
                || function.Name != plan.Outer && function.Name != plan.Inner
                || !entries.TryGetValue((plan.Outer, plan.Width), out int outer)
                || !entries.TryGetValue((plan.Inner, plan.Width + 2), out int inner))
            {
                return false;
            }

            int done = Label();
            int bad = Label();
            int width = plan.Width + 2;
            owner.EmitNonemptyList(0, done);
            if (function.Name == plan.Outer)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    width - 1,
                    XRegisterTag,
                    plan.Remainder
                );
                owner.MoveToX0(XRegisterTag, plan.InnerSource);
                EmitTailLocal(inner, width, null);
                Mark(done);
                owner.EmitNilTest(XRegisterTag, 0, bad);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitFrameAllocation(width, width, 1 + plan.Operands.Length);
                for (int i = width - 1; i > 0; i--)
                {
                    SaveOutgoingX(i, width - i);
                }

                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.EmitTupleHeader(XRegisterTag, plan.Operands.Length);
                foreach (int index in plan.Operands)
                {
                    owner.Operand(XRegisterTag, index);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                var at = location;
                owner.EmitArithmeticLine(plan.Apply.SourceLine, ref at);
                owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
                ReloadOutgoingY(0, width);
                for (int i = 2; i < width; i++)
                {
                    ReloadOutgoingY(i, width - i);
                }

                SaveOutgoingX(0, width - 1);
                ReloadOutgoingY(1, width - 1);
                EmitRangeTrim(width - 2, 2);
                owner.MoveToX0(XRegisterTag, width);
                if (at != location)
                {
                    owner.EmitLine(location);
                }

                owner.EmitFieldCall(width, inner);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(2);
                Mark(done);
                owner.EmitNilTest(XRegisterTag, 0, bad);
                owner.MoveToX0(XRegisterTag, plan.Remainder);
                EmitTailLocal(outer, plan.Width, null);
            }

            Mark(bad);
            EmitOwnedRecordHeap(3, 3);
            owner.Op(ReceiveMarkerClear, XRegisterTag, 2);
            owner.EmitProtectedPair(AtomTag, owner.Intern(ErlangErrorReasons.BadGenerator), 0);
            owner.EmitTailRemote(ErlangModuleNames.Module, ErlangModuleNames.Error, framed: false);

            return true;
        }

        private bool TryEmitCallbackProductEntry(FunctionDefinition function)
        {
            if (!owner.callbackProducts.TryGetValue((function.Name, function.Arity), out var plan)
                || function.Clauses is not [
                {
                    Guard: { } condition, Patterns: [
                            MapPattern map, Erlang.Pattern.Variable payload, Erlang.Pattern.Variable token, Erlang.Pattern.Variable callable
                        ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Value: Expr.Call { Arguments: [Expr.Call call] } reduce },
                            Expr.Tuple { Items: [Expr.Variable saved, _] }
                        ]
                    }
                },
                { Body: Expr.Call reject }
                ] || call.Function != plan.Outer || !entries.ContainsKey((call.Function, call.Arguments.Count))
                    || ReadAtomMapFields(map) is not { } fields || !TryResolveOrdinaryCallTarget(reduce, out var target)
                    || ReadEntryCall(reject, [], allowControlTransfer: true) is not { } abort)
            {
                return false;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [payload.Name] = 1,
                [token.Name] = 2,
                [callable.Name] = 3
            };
            for (int i = 0; i < fields.Length; i++)
            {
                registers.Add(fields[i].Variable.Name, i == fields.Length - 1 ? 0 : i + 4);
            }

            if (!registers.TryGetValue(saved.Name, out int retained))
            {
                return false;
            }

            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < call.Arguments.Count; i++)
            {
                if (call.Arguments[i] is not Expr.Variable input || !registers.TryGetValue(input.Name, out int source))
                {
                    return false;
                }

                if (source != i)
                {
                    moves.Add((i, source));
                }
            }

            var guards = new List<Action<int>>();
            var lower = new Dictionary<int, Integer>();
            foreach (var guard in PredicateConjuncts(condition))
            {
                if (guard is Expr.Call { Arguments: [Expr.Variable list] }
                    && IsDirectStateBif(guard, AutoImportNames.IsList, list.Name) && registers.TryGetValue(list.Name, out int register))
                {
                    guards.Add(failure =>
                    {
                        owner.Op(IsList, LabelTag, failure);
                        owner.Operand(XRegisterTag, register);
                    });
                }
                else if (guard is Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual or ErlangOperators.LessOrEqual, Left: Expr.Variable value
                } range && registers.TryGetValue(value.Name, out int index) && ReadShiftedNatural(range.Right) is { } limit)
                {
                    if (range.Operator == ErlangOperators.GreaterOrEqual)
                    {
                        lower[index] = limit;
                        guards.Add(failure =>
                        {
                            owner.Op(IsGreaterOrEqual, LabelTag, failure);
                            owner.Operand(XRegisterTag, index);
                            owner.LiteralOperand(limit);
                        });
                    }
                    else
                    {
                        var prior = lower.GetValueOrDefault(index);
                        guards.Add(failure =>
                        {
                            owner.Op(IsGreaterOrEqual, LabelTag, failure);
                            owner.LiteralOperand(limit);
                            if (prior is not null)
                            {
                                owner.EmitTypedRegister(index, AnyTypeBits, lower: TermOrderLowerBound(prior));
                            }
                            else
                            {
                                owner.Operand(XRegisterTag, index);
                            }
                        });
                    }
                }
                else
                {
                    return false;
                }
            }

            int failure = Label();
            foreach (var field in fields)
            {
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    failure,
                    (field.Key, XRegisterTag, registers[field.Variable.Name])
                );
            }

            foreach (var test in guards)
            {
                test(failure);
            }

            EmitFrameAllocation(plan.Width, 1);
            SaveOutgoingX(retained, 0);
            owner.EmitOrderedTailMoves(moves, []);
            var at = EmitBranchCall(call, location);
            EmitBranchCall(reduce with { Module = target }, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(failure);
            owner.Op(ReceiveMarkerClear, XRegisterTag, 2);
            EmitRegisterTailCall(abort);

            return true;
        }
    }
}
