using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A tuple element and a pair accumulator feed two projections,
        // then a reduction. Tuple/list allocation can move past the reduction,
        // but the calls must retain their original evaluation order.
        private bool TryEmitTupleFoldProjection(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Tuple row, Pattern.Tuple
                        { Items: [Pattern.Variable list, Pattern.Variable acc] }], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Pattern.Variable result, Value: Expr.Call
                                { Arguments: [Expr.Variable left, Expr.Variable right] } project
                            },
                    Expr.Tuple
                            {
                                Items: [
                        Expr.List
                                {
                                    Items: [Expr.Tuple
                                    {
                                        Items: [
                            Expr.Variable key, Expr.Variable extra, Expr.Variable value, Expr.Call { Arguments: [Expr.Variable input] } wrap
                        ]
                                    }], Tail: Expr.Variable rest
                                },
                        Expr.Call { Arguments: [Expr.Variable id, Expr.Variable x, Expr.Variable y, Expr.Variable prior] } reduce
                    ]
                            }
                ]
                        }
                    }] || row.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings([.. row.Items.Cast<Pattern.Variable>(), list, acc, result])
                || rest.Name != list.Name || prior.Name != acc.Name || value.Name != result.Name || input.Name != result.Name
                || id.Name != key.Name || x.Name != left.Name || y.Name != right.Name
                || !TryResolveOrdinaryCallTarget(project, out var projectModule)
                || !TryResolveOrdinaryCallTarget(wrap, out var wrapModule)
                || !TryResolveOrdinaryCallTarget(reduce, out var reduceModule))
            {
                return false;
            }

            var fields = row.Items.Cast<Pattern.Variable>().Select(v => v.Name).ToList();
            int a = fields.IndexOf(left.Name);
            int b = fields.IndexOf(right.Name);
            int shared = fields.IndexOf(key.Name);
            int delayed = fields.IndexOf(extra.Name);
            if (new HashSet<int> { a, b, shared, delayed }.Count != 4 || Math.Min(Math.Min(a, b), Math.Min(shared, delayed)) < 0)
            {
                return false;
            }

            EmitTupleShapeTest(
                XRegisterTag,
                0,
                row.Items.Count,
                failure
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                failure
            );
            EmitFrameAllocation(2, 6);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 4);
            SaveOutgoingX(1, 5);
            SaveRequestField(1, 0, 3);
            SaveRequestField(0, a, 2);
            SaveRequestField(0, b, 1);
            ReloadOutgoingY(1, 1);
            owner.MoveToX0(YRegisterTag, 2);
            owner.EmitCallLine(project, location);
            Call(projectModule, project.Function, 2);
            SaveOutgoingX(0, 0);
            owner.EmitCallLine(wrap, CallLocation(project, location));
            Call(wrapModule, wrap.Function, 1);

            // The last read from each saved argument frees its slot for
            // a value needed by the delayed construction.
            EmitSavedRecordField(5, 1, 3);
            owner.Op(GetTupleElement, YRegisterTag, 4);
            owner.Operand(BeamWire.UnsignedTag, shared);
            owner.Operand(YRegisterTag, 5);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(5, 4);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            TrimConsumedInput(5);
            owner.MoveToX0(XRegisterTag, 4);
            owner.EmitCallLine(reduce, CallLocation(wrap, location));
            Call(reduceModule, reduce.Function, 4);
            EmitOwnedRecordHeap(10, 1);
            EmitSavedRecordField(3, delayed, 1);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitListCell(
                XRegisterTag,
                1,
                YRegisterTag,
                2
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);

            return true;
        }

        private sealed record PairConversion(
            Atom Retained,
            Atom Converted,
            Expr.Call Transform,
            string? Module,
            Expr.Call Tail,
            int Entry
        );

        private PairConversion? ReadPairConversion(Clause clause, int retain)
        {
            int convert = 1 - retain;
            if (clause is not { Guard: null, Patterns.Count: 2, Body: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } tail }
                || clause.Patterns[retain] is not AliasPattern alias || !TryReadPatternAlias(alias, out var input, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom common }, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }
                || clause.Patterns[convert] is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom other }, Pattern.Variable payload] }
                || !DistinctBindings(input, payload)
                || tail.Arguments[retain] is not Expr.Variable saved || saved.Name != input.Name
                || tail.Arguments[convert] is not Expr.Tuple { Items: [Expr.Literal { Value: Atom unified }, Expr.Call { Arguments: [Expr.Variable value] } transform] }
                || !common.Equals(unified) || value.Name != payload.Name || common.Equals(other)
                || !TryResolveOrdinaryCallTarget(transform, out var module) || !entries.TryGetValue((tail.Function, 2), out int entry))
            {
                return null;
            }

            return new(
                common,
                other,
                transform,
                module,
                tail,
                entry
            );
        }

        private bool TryEmitPairedTupleFold(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || owner.OnLoadFunction is not null
                || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Variable tag, Pattern.Variable left] },
                        Pattern.Tuple { Items: [Pattern.Variable equal, Pattern.Variable right] }
                    ], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable rows, Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } source },
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [Pattern.Variable list,
                            Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b, Pattern.Variable n] }]
                            },
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: "lists", Function: "foldl",
                                Arguments: [Expr.Fun { SelfName: null } callback, var initial, Expr.Variable folded]
                            } fold
                        },
                        Expr.Match { Pattern: Pattern.Variable total, Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } project },
                        Expr.Match { Pattern: Pattern.Variable prepared, Value: Expr.Call { Arguments: [Expr.Variable values] } transform },
                        Expr.Match { Pattern: Pattern.Variable combined, Value: Expr.Case choice },
                        var finish
                    ]
                    }
                }, var keepLeft, var keepRight
                ] || tag.Name != equal.Name || x.Name != left.Name || y.Name != right.Name || rows.Name != folded.Name
                || first.Name != a.Name || second.Name != b.Name || values.Name != list.Name
                || !DistinctBindings(
                    tag,
                    left,
                    right,
                    rows,
                    list,
                    a,
                    b,
                    n,
                    total,
                    prepared,
                    combined
                )
                || ReadPairConversion(keepLeft, 0) is not { } convertRight || ReadPairConversion(keepRight, 1) is not { } convertLeft
                || !convertRight.Retained.Equals(convertLeft.Retained) || !convertRight.Converted.Equals(convertLeft.Converted)
                || !TryResolveOrdinaryCallTarget(source, out var sourceModule) || !TryResolveOrdinaryCallTarget(project, out var projectModule)
                || !TryResolveOrdinaryCallTarget(transform, out var transformModule)
                || !AttributeLiteral.TryNormalizeConstant(initial, out var seed) || seed is not TupleTerm { Items.Count: 2 }
                || callback.Clauses.Count == 0 || callback.Clauses.Any(c => c.Patterns.Count != 2
                    || (c.Body is Expr.Sequence sequence ? sequence.Items[^1] : c.Body) is not Expr.Tuple { Items.Count: 2 })
                || !ProvesLocalFloat(project)
                || choice is not
                {
                    Value: Expr.Call { Arguments: [var query] } inspect, Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: Expr.Variable original },
                    {
                        Guard: null, Patterns: [Pattern.Variable factor], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Variable scaled, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Variable multiplicand, Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Divide,
                                        Left: Expr.Variable numerator, Right: Expr.Variable denominator
                                    } division
                                } multiply
                            }, var append
                    ]
                        }
                    }
                ]
                }
                || !TryResolveOrdinaryCallTarget(inspect, out var inspectModule) || !AttributeLiteral.TryNormalizeConstant(query, out var key)
                || original.Name != prepared.Name || multiplicand.Name != total.Name || numerator.Name != n.Name || denominator.Name != factor.Name
                || !DistinctBindings(
                    tag,
                    left,
                    right,
                    rows,
                    list,
                    a,
                    b,
                    n,
                    total,
                    prepared,
                    factor,
                    scaled
                )
                || ReadTaggedCons(append, scaled.Name, prepared.Name) is not { } conditional
                || ReadTaggedCons(finish, total.Name, combined.Name) is not { } final)
            {
                return false;
            }

            var available = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [tag.Name] = Nil.Value,
                [left.Name] = Nil.Value,
                [right.Name] = Nil.Value,
                [rows.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, available).Count != 0)
            {
                return false;
            }

            int present = Label();
            int merge = Label();
            int alternative = Label();
            int fromLeft = Label();
            int fromRight = Label();
            int badMatch = Label();
            // Keep the pair roots in X until the common tag is proved.
            // A mismatch still needs both roots for the conversion clauses.
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                failure
            );
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                alternative
            );
            owner.EmitTuplePart(1, 0, 4);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(4, 3);
            EmitFrameInitialization(0, 3);
            owner.EmitTuplePart(1, 1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitCallLine(source, location);
            Call(sourceModule, source.Function, 2);
            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(
                callback,
                emitCapturedFailure: true,
                heapChecked: true,
                destination: 1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(seed, 1);
            owner.EmitCallLine(fold, CallLocation(source, location));
            Call(fold.Module, fold.Function, 3);

            // The seed and all callback returns are pairs. The nested
            // accumulator still needs a full shape check on the original path.
            SaveRequestField(0, 0, 2);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                3,
                badMatch
            );
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 2);
            SaveRequestField(1, 2, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(project, CallLocation(fold, location));
            Call(projectModule, project.Function, 2);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(transform, CallLocation(project, location));
            Call(transformModule, transform.Function, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(key, 0);
            owner.EmitCallLine(inspect, CallLocation(transform, location));
            Call(inspectModule, inspect.Function, 1);
            owner.EmitAtomTest(0, absent.Name, present);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            JumpTo(merge);

            Mark(present);
            var at = CallLocation(inspect, location);
            owner.EmitArithmeticLine(division.SourceLine, ref at);
            owner.Op(FloatConvert, YRegisterTag, 1);
            EmitFloatRegister(0);
            owner.Op(FloatConvert, XRegisterTag, 0);
            EmitFloatRegister(1);
            owner.Op(FloatDivide, LabelTag, 0);
            EmitFloatRegister(0);
            EmitFloatRegister(1);
            EmitFloatRegister(0);
            owner.EmitArithmeticLine(multiply.SourceLine, ref at);
            owner.Op(FloatMove, YRegisterTag, 2);
            EmitFloatRegister(1);
            owner.Op(FloatMultiply, LabelTag, 0);
            EmitFloatRegister(1);
            EmitFloatRegister(0);
            EmitFloatRegister(0);
            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(0, 0);
            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(0);
            owner.Operand(YRegisterTag, 1);
            EmitTaggedCons(conditional);
            SaveOutgoingX(0, 1);
            Mark(merge);
            TrimConsumedInput(2);
            EmitTaggedCons(final);
            owner.EmitFrameReturn(2);

            Mark(alternative);
            var retained = convertLeft.Retained;
            var converted = convertLeft.Converted;
            if (CompareAtoms(retained, converted) < 0)
            {
                owner.EmitAtomSelection(
                    2,
                    failure,
                    retained.Name,
                    fromRight,
                    converted.Name,
                    fromLeft
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    2,
                    failure,
                    converted.Name,
                    fromLeft,
                    retained.Name,
                    fromRight
                );
            }
            Mark(fromLeft);
            EmitConversion(convertLeft, 1);
            Mark(fromRight);
            EmitConversion(convertRight, 0);
            EmitResultFailure(
                badMatch,
                CallLocation(fold, location),
                BadMatch,
                0
            );

            return true;

            void EmitConversion(PairConversion plan, int retain)
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    retain == 1 ? plan.Retained : plan.Converted,
                    2
                );
                EmitFrameAllocation(retain == 1 ? 4 : 2, 1);
                SaveOutgoingX(retain, 0);
                if (retain == 1)
                {
                    owner.MoveToX0(XRegisterTag, 3);
                }
                else
                {
                    owner.EmitTuplePart(1, 1, 0);
                }

                owner.EmitLine(CallLocation(plan.Transform, location));
                Call(plan.Module, plan.Transform.Function, 1);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1 - retain);
                owner.LiteralOperand(plan.Retained);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(0, retain);
                EmitTailLocal(owner.LocalCallTarget(plan.Tail.Function, 2, plan.Entry), 2, 1);
            }

            (Atom Tag, Expr.Call Call, string? Module)? ReadTaggedCons(Expr expression, string value, string tail)
            {
                if (expression is not Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom keyTag },
                    Expr.Variable saved, Expr.Call { Arguments: [Expr.Variable argument] } format]
                        }], Tail: Expr.Variable rest
                    }
                    || rest.Name != tail || saved.Name != value || argument.Name != value
                    || !TryResolveOrdinaryCallTarget(format, out var module))
                {
                    return null;
                }

                return (keyTag, format, module);
            }

            void EmitTaggedCons((Atom Tag, Expr.Call Call, string? Module) plan)
            {
                owner.MoveToX0(YRegisterTag, 1);
                owner.EmitLine(CallLocation(plan.Call, location));
                Call(plan.Module, plan.Call.Function, 1);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(plan.Tag);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                EmitRecordCons(YRegisterTag, 0);
            }
        }

        private bool ProvesLocalFloat(Expr.Call call)
        {
            var signature = (call.Function, call.Arguments.Count);

            return call.Module is null && !call.DynamicRemote && !owner.IsDeclaredNative(signature)
                && localFunctions.TryGetValue(signature, out var producer)
                && producer.Clauses.All(clause => IsFloatResult(clause.Body));

            static bool IsFloatResult(Expr value) => value switch
            {
                Expr.Literal { Value: FloatTerm } or Expr.Binary { Operator: ErlangOperators.Divide } => true,
                Expr.If branches => branches.Clauses.All(c => IsFloatResult(c.Body)),
                Expr.Case branches => branches.Clauses.All(c => IsFloatResult(c.Body)),
                Expr.Sequence sequence => IsFloatResult(sequence.Items[^1]),
                _ => false
            };
        }

        private bool TryEmitCapturedFoldRecordAppend(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable sourceBinding, Value: var source },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable resultBinding,
                            Value: Expr.Call
                            {
                                Module: "lists", Function: "foldl", DynamicRemote: false,
                                Arguments: [Expr.Fun { SelfName: null } callback, var initial, Expr.Variable list]
                            } fold
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.Call
                            {
                                Module: "lists", Function: "reverse", DynamicRemote: false,
                                Arguments: [Expr.Variable result]
                            } reverse,
                            Right: Expr.RecordAccess { Value: Expr.Variable record } access
                        }
                        ]
                    }
                }
                ]
                || !DistinctBindings(input, sourceBinding, resultBinding)
                || list.Name != sourceBinding.Name || result.Name != resultBinding.Name || record.Name != input.Name
                || !TryFoldSourceConstant(source, out Term elements)
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term accumulator))
            {
                return false;
            }

            var available = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [input.Name] = Nil.Value,
                [sourceBinding.Name] = elements
            };
            var captures = ClosureCaptures.Capture(callback, available);
            if (captures.Count != 1 || !captures.ContainsKey(input.Name))
            {
                return false;
            }

            int failure = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(1, 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var previousVariables = variables;
            variables = new(StringComparer.Ordinal) { [input.Name] = 0 };
            EmitGeneralClosure(
                callback,
                emitCapturedFailure: true,
                heapChecked: true,
                x0Capture: input.Name
            );
            variables = previousVariables;
            owner.EmitConstant(elements, 2);
            owner.EmitConstant(accumulator, 1);
            owner.EmitCallLine(fold, location);
            Call(fold.Module, fold.Function, 3);
            owner.EmitCallLine(reverse, CallLocation(fold, location));
            Call(reverse.Module, reverse.Function, 1);
            owner.EmitRecordTest(
                failure,
                YRegisterTag,
                0,
                Term.A(access.Name),
                access.Arity
            );
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, access.Index);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, 1);
            Mark(failure);
            owner.Op(BadRecord, YRegisterTag, 0);

            return true;
        }

        private static bool TryFoldSourceConstant(Expr source, out Term value)
        {
            if (AttributeLiteral.TryNormalizeConstant(source, out value))
            {
                return true;
            }

            if (source is not Expr.Binary { Operator: ErlangOperators.SubtractList } subtraction
                || !AttributeLiteral.TryNormalizeConstant(subtraction.Left, out Term first)
                || !AttributeLiteral.TryNormalizeConstant(subtraction.Right, out Term second))
            {
                return false;
            }

            try
            {
                value = ErlangOperatorValues.Binary(
                    ErlangOperators.SubtractList,
                    first,
                    second,
                    context: null
                );

                return true;
            }
            catch (ErlangException)
            {
                return false;
            }
        }
    }
}
