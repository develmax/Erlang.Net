using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleOptionWrite(
            Atom Key,
            int Slot,
            int? TupleArity,
            Term? Constant
        );

        // The state is a known-width tuple only when every initial call
        // supplies one and every back edge replaces one field in that tuple.
        private sealed record TupleOptionPlan(
            int Width,
            TupleOptionWrite Flag,
            List<TupleOptionWrite> Tagged,
            Expr.Call Reject,
            Term Value
        );

        private TupleOptionPlan? ReadTupleOptionWrites(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 5
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Tuple initial],
                    Body: Expr.Tuple identity
                }
                || !IsEmptyListPattern(empty) || initial.Items.Count < 2 || initial.Items.Count >= FirstReservedXRegister
                || initial.Items.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(initial.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(identity.Items, initial.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var any, var ignored],
                    Body: Expr.Call { Function: AutoImportNames.Throw, Arguments: [var reason] } reject
                }
                || !IsEffectWildcard(any) || !IsEffectWildcard(ignored)
                || !owner.ResolvesErlangBif(reject) || !TryFoldSourceConstant(reason, out var value))
            {
                return null;
            }

            int width = initial.Items.Count;
            var tagged = new List<TupleOptionWrite>();
            TupleOptionWrite? flag = null;
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List { Items: [var option], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Tuple state],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Tuple update] } call
                    } || call.Function != function.Name || tail.Name != rest.Name || IsWildcard(tail)
                    || state.Items.Count != width || update.Items.Count != width
                    || state.Items.Any(p => p is not Erlang.Pattern.Variable)
                    || !DistinctBindings([tail, .. state.Items.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v))]))
                {
                    return null;
                }

                int changed = -1;
                for (int i = 0; i < width; i++)
                {
                    if (update.Items[i] is Expr.Variable field && field.Name == ((Erlang.Pattern.Variable)state.Items[i]).Name)
                    {
                        continue;
                    }

                    if (changed != -1)
                    {
                        return null;
                    }

                    changed = i;
                }

                if (changed < 0)
                {
                    return null;
                }

                Expr replacement = update.Items[changed];
                if (option is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (flag is not null || !TryFoldSourceConstant(replacement, out var constant))
                    {
                        return null;
                    }

                    flag = new TupleOptionWrite(
                        atom,
                        changed,
                        null,
                        constant
                    );
                }
                else if (option is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var payload] }
                    && tagged.All(item => !item.Key.Equals(key)))
                {
                    var scope = state.Items.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v)).Append(tail);
                    int? arity = null;
                    if (payload is Erlang.Pattern.Tuple group && replacement is Expr.Tuple rebuilt
                        && group.Items.All(p => p is Erlang.Pattern.Variable)
                        && DistinctBindings([.. scope, .. group.Items.Cast<Erlang.Pattern.Variable>()])
                        && MatchesVariables(rebuilt.Items, group.Items.Cast<Erlang.Pattern.Variable>().ToArray()))
                    {
                        arity = group.Items.Count;
                    }
                    else if (payload is not Erlang.Pattern.Variable variable || replacement is not Expr.Variable actual
                        || !DistinctBindings([.. scope, variable]) || actual.Name != variable.Name)
                    {
                        return null;
                    }

                    tagged.Add(new TupleOptionWrite(
                        key,
                        changed,
                        arity,
                        null
                    ));
                }
                else
                {
                    return null;
                }

                edges.Add(call);
            }

            bool seeded = false;
            if (flag is null || tagged.Count < 2 || !HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (edges.Contains(call))
                    {
                        return true;
                    }

                    seeded = true;

                    return call.Arguments[1] is Expr.Tuple tuple && tuple.Items.Count == width
                        || call.Arguments[1] is Expr.Literal { Value: TupleTerm literal } && literal.Items.Count == width;
                }
            ) || !seeded)
            {
                return null;
            }

            return new TupleOptionPlan(
                width,
                flag,
                tagged,
                reject,
                value
            );
        }

        private sealed record SelectedTransform(
            Expr.Match Check,
            Expr.Call Options,
            TupleTerm Seed,
            Atom Tag,
            Expr.Call Many,
            Expr.Call Single,
            Atom Absent,
            Expr.Match Select,
            Erlang.Pattern.Variable Replacement,
            Expr.Fun Fixed,
            Expr.Match Split,
            string Left,
            string Right,
            Expr.Fun Pair,
            Expr.Call Order,
            Expr.Call Partition,
            Term Start,
            string Pieces,
            Expr.Fun Sequence,
            Expr.Call Consume,
            Term Initial,
            Expr.Call Result,
            Atom Class,
            Term Reason,
            ArgumentError Specific,
            ArgumentError Fallback
        );

        // A protected region with a private tuple-state parser and three
        // unary closure alternatives. Establish the return shape before
        // folding any validation or moving an allocation across a branch.
        private SelectedTransform? ReadSelectedTransform(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable key,
                    Erlang.Pattern.Variable replacement, Erlang.Pattern.Variable options],
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Value: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var binary, Right: var callable }
                            } check,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable scope,
                                Erlang.Pattern.Variable multiple, Erlang.Pattern.Variable position]
                                },
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable argument, var initial
                            ]
                                } read
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable args, Value: Expr.Case
                                {
                                    Value: Expr.Variable range, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var none },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                    Erlang.Pattern.Variable a, Erlang.Pattern.Variable b
                                ]
                                        }], Body: Expr.List
                                        {
                                            Tail: null, Items: [Expr.Tuple
                                            {
                                                Items: [
                                    Expr.Literal { Value: Atom tag }, Expr.Tuple rebuilt
                                ]
                                            }]
                                        }
                                    }
                            ]
                                }
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable matches, Value: Expr.If
                                {
                                    Clauses: [
                                    { Guard: Expr.Variable all, Body: Expr.Call many },
                                    {
                                        Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Case
                                        {
                                            Value: Expr.Call single, Clauses: [
                                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var nil },
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Variable hit],
                                                Body: Expr.List { Tail: null, Items: [Expr.Variable element] }
                                            }
                                ]
                                        }
                                    }
                        ]
                                }
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Case selection } select,
                        Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable input, Expr.Variable list, Expr.Variable fn, var baseValue
                        ]
                                } consume]
                            } result
                    ]
                        },
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom category }, Erlang.Pattern.Literal reason, var trace
                        ]
                            }], Body: var specific
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var any, var ignored, var stack] }],
                            Body: var fallback
                        }
                    ]
                    }
                } row] || !IsUnaryEntryTest(binary, AutoImportNames.IsBinary, replacement)
                || !IsBoundFunctionTest(callable, replacement, 1) || argument.Name != options.Name
                || !TryFoldSourceConstant(initial, out var seed) || seed is not TupleTerm
                {
                    Items: [
                    Atom first, Atom { Name: ErlangBooleanAtoms.False }, Nil
                ]
                } tuple || !missing.Equals(first) || scope.Name != range.Name || !IsNilExpression(none)
                || !MatchesVariables(rebuilt.Items, a, b) || all.Name != multiple.Name
                || !MatchesVariables(
                    many.Arguments,
                    data,
                    key,
                    args
                ) || !MatchesVariables(
                    single.Arguments,
                    data,
                    key,
                    args
                )
                || !TryResolveOrdinaryCallTarget(many, out _) || !TryResolveOrdinaryCallTarget(single, out _)
                || !IsNilExpression(nil) || hit.Name != element.Name || input.Name != data.Name || list.Name != matches.Name
                || fn.Name != callback.Name || !TryFoldSourceConstant(baseValue, out var start)
                || !TryResolveOrdinaryCallTarget(consume, out _) || !TryResolveOrdinaryCallTarget(result, out _)
                || !IsEffectWildcard(trace) || !IsEffectWildcard(any) || !IsEffectWildcard(ignored) || !IsEffectWildcard(stack)
                || ReadArgumentError(row, specific) is not { } error || ReadArgumentError(row, fallback) is not { } failure
                || !localFunctions.TryGetValue((read.Function, 2), out var parser)
                || ReadTupleOptionWrites(parser) is not { Width: 3, Flag: { Slot: 1, Constant: Atom { Name: ErlangBooleanAtoms.True } } } plan
                || plan.Tagged.Any(item => item.Slot != 2 && (item.Slot != 0 || item.TupleArity != 2)))
            {
                return null;
            }

            if (selection is not
                {
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: var predicate, Right: Expr.Variable insert
                    },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Body: Expr.Variable supplied
                    },
                    { Guard: null, Patterns: [var empty], Body: Expr.Fun fixedFun },
                    {
                        Guard: var isNumber, Patterns: [Erlang.Pattern.Variable number], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: BitPattern
                                {
                                    Segments: [
                                    {
                                        Value: Erlang.Pattern.Variable left, Specification:
                                        {
                                            Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable cut
                                        }
                                    },
                                    {
                                        Value: Erlang.Pattern.Variable right, Specification:
                                        {
                                            Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null
                                        }
                                    }
                            ]
                                }, Value: Expr.Variable splitSource
                            } split,
                            Expr.Fun pair
                        ]
                        }
                    },
                    {
                        Guard: var isList, Patterns: [Erlang.Pattern.Variable indices], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable pieces, Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.Variable from, var initialPosition, Expr.Call order
                            ]
                                } partition
                            },
                            Expr.Fun sequence
                        ]
                        }
                    }
                ]
                } || !IsBoundFunctionTest(predicate, replacement, 1)
                || insert.Name != position.Name || supplied.Name != replacement.Name || !IsEmptyListPattern(empty)
                || !IsUnaryEntryTest(isNumber, AutoImportNames.IsInteger, number) || cut.Name != number.Name
                || splitSource.Name != replacement.Name || !IsUnaryEntryTest(isList, AutoImportNames.IsList, indices)
                || from.Name != replacement.Name || !MatchesVariables(order.Arguments, indices)
                || !TryFoldSourceConstant(initialPosition, out var origin)
                || !TryResolveOrdinaryCallTarget(order, out _) || !TryResolveOrdinaryCallTarget(partition, out _))
            {
                return null;
            }

            Erlang.Pattern.Variable[] bound = [
                data, key, replacement, options, scope, multiple, position, args, matches
            ];
            if (!DistinctBindings([.. bound, callback]) || !DistinctBindings([.. bound, a, b])
                || !DistinctBindings([.. bound, hit]) || !DistinctBindings([.. bound, number, left, right])
                || !DistinctBindings([.. bound, indices, pieces])
                || !Captures(fixedFun, bound, replacement)
                || !Captures(
                    pair,
                    [.. bound, number, left, right],
                    left,
                    right
                )
                || !Captures(sequence, [.. bound, indices, pieces], pieces))
            {
                return null;
            }

            return new SelectedTransform(
                check,
                read,
                tuple,
                tag,
                many,
                single,
                absent,
                select,
                replacement,
                fixedFun,
                split,
                left.Name,
                right.Name,
                pair,
                order,
                partition,
                origin,
                pieces.Name,
                sequence,
                consume,
                start,
                result,
                category,
                reason.Value,
                error,
                failure
            );

            static bool Captures(Expr.Fun closure, Erlang.Pattern.Variable[] scope, params Erlang.Pattern.Variable[] expected)
            {
                if (closure.SelfName is not null || closure.Clauses is not [{ Patterns.Count: 1, Guard: null }])
                {
                    return false;
                }

                var bindings = scope.ToDictionary(item => item.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);

                return ClosureCaptures.Capture(closure, bindings).Keys.ToHashSet(StringComparer.Ordinal)
                    .SetEquals(expected.Select(item => item.Name));
            }
        }

        private bool TryEmitSelectedTransform(FunctionDefinition function)
        {
            if (ReadSelectedTransform(function) is not { } plan)
            {
                return false;
            }

            int checkFun = Label();
            int valid = Label();
            int noScope = Label();
            int scoped = Label();
            int once = Label();
            int matched = Label();
            int ready = Label();
            int inspect = Label();
            int direct = Label();
            int constant = Label();
            int offset = Label();
            int positions = Label();
            int selected = Label();
            int handler = Label();
            int fallback = Label();
            int badSize = Label();
            int badCase = Label();
            int badValue = Label();
            const int locals = 2;
            const int token = 6;
            const int frame = token + 1;
            const int sourceSlot = 5;
            const int keySlot = 4;
            const int valueSlot = 3;
            const int positionSlot = 1;
            const int matchesSlot = 0;

            EmitBranchFrame(function.Arity, locals, 1);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.Op(IsBinary, LabelTag, checkFun);
            owner.Operand(XRegisterTag, 2);
            JumpTo(valid);
            Mark(checkFun);
            owner.Op(IsFunctionWithArity, LabelTag, badValue);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(Term.I(1));

            Mark(valid);
            owner.EmitConstant(plan.Seed, 1);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(plan.Options, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(
                0,
                2,
                positionSlot,
                outputTag: YRegisterTag
            );
            owner.Op(IsTuple, LabelTag, noScope);
            owner.EmitTypedRegister(1, LocalAtomOrTupleType);
            EmitOwnedRecordHeap(SlicePairHeapWords + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                1
            );
            JumpTo(scoped);
            Mark(noScope);
            owner.EmitConstant(Nil.Value, 1);
            Mark(scoped);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, once);
            Search(plan.Many);
            SaveOutgoingX(0, matchesSlot);
            JumpTo(ready);
            Mark(once);
            Search(plan.Single);
            owner.EmitAtomTest(0, plan.Absent.Name, matched);
            owner.EmitConstant(Nil.Value, matchesSlot, YRegisterTag);
            JumpTo(ready);
            Mark(matched);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            SaveOutgoingX(0, matchesSlot);

            // Keep the match list in its own slot. Each alternative creates
            // only its selected environment and writes the final X2 directly.
            Mark(ready);
            owner.Op(IsFunctionWithArity, LabelTag, inspect);
            owner.EmitTypedRegister(valueSlot, OtherOperandBits, registerTag: YRegisterTag);
            owner.LiteralOperand(Term.I(1));
            JumpTo(direct);
            Mark(inspect);
            owner.Op(IsAtom, LabelTag, constant);
            owner.Operand(YRegisterTag, positionSlot);
            owner.Op(ExactEqualTest, LabelTag, offset);
            owner.EmitTypedRegister(positionSlot, AtomTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            Mark(direct);
            ReloadOutgoingY(valueSlot, 2);
            JumpTo(selected);
            Mark(constant);
            owner.EmitNilTest(YRegisterTag, positionSlot, offset);
            variables.Add(plan.Replacement.Name, valueSlot);
            EmitGeneralClosure(plan.Fixed, destination: 2);
            var fixedClosure = owner.closures[^1];
            variables.Remove(plan.Replacement.Name);
            JumpTo(selected);

            Mark(offset);
            owner.Op(IsInteger, LabelTag, positions);
            owner.EmitTypedRegister(positionSlot, NonNilTypeBits, registerTag: YRegisterTag);
            owner.Op(StartBinaryMatch, LabelTag, badSize);
            owner.Operand(YRegisterTag, valueSlot);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetBinarySegment, LabelTag, badSize);
            owner.EmitMatchContext(0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(positionSlot, IntegerTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBitMatchHeader(
                0,
                badSize,
                ByteTailCommandOperands,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitByteTailOperands(2, 0);
            var order = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [plan.Left] = 0, [plan.Right] = 1 };
            EmitGeneralClosure(plan.Pair, destination: 2, captureRegisters: new Dictionary<string, int>
            {
                [plan.Left] = 1,
                [plan.Right] = 0
            });
            var pairClosure = owner.closures[^1];
            entryCaptureOrder = order;
            JumpTo(selected);

            Mark(positions);
            owner.Op(IsNonemptyList, LabelTag, badCase);
            owner.Operand(YRegisterTag, positionSlot);
            ReloadOutgoingY(positionSlot, 0);
            owner.EmitSlotKills([positionSlot]);
            var sorted = EmitBranchCall(plan.Order, at);
            owner.EmitConstant(plan.Start, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(valueSlot, 0);
            EmitBranchCall(plan.Partition, sorted);
            EmitGeneralClosure(plan.Sequence, destination: 2, captureRegisters: new Dictionary<string, int> { [plan.Pieces] = 0 });

            // Core groups the nil and cons patterns before the guarded variable.
            // The definition stack is independent of make_fun order in the code.
            int ordinal = 0;
            owner.coreDefinitionOrdinals[fixedClosure.Name] = ordinal++;
            owner.coreDefinitionOrdinals[owner.closures[^1].Name] = ordinal++;
            owner.coreDefinitionOrdinals[pairClosure.Name] = ordinal;

            Mark(selected);
            ReloadOutgoingY(matchesSlot, 1);
            owner.EmitConstant(plan.Initial, 3);
            owner.EmitSlotKills([matchesSlot]);
            ReloadOutgoingY(sourceSlot, 0);
            var consumed = EmitBranchCall(plan.Consume, at);
            EmitBranchCall(plan.Result, consumed);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(frame);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.EmitAtomTest(
                0,
                plan.Class.Name,
                fallback,
                AtomTypeBits
            );
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Reason);
            EmitArgumentError(
                plan.Specific,
                function.Arity,
                frame,
                locals
            );
            Mark(fallback);
            EmitArgumentError(
                plan.Fallback,
                function.Arity,
                frame,
                locals
            );

            Mark(badSize);
            owner.EmitLine(new(plan.Split.PreprocessorFile ?? location.File, plan.Split.SourceLine));
            owner.Op(BadMatch, YRegisterTag, valueSlot);
            Mark(badCase);
            owner.EmitLine(new(plan.Select.PreprocessorFile ?? location.File, plan.Select.SourceLine));
            owner.Op(CaseEnd, YRegisterTag, positionSlot);
            Mark(badValue);
            owner.EmitLine(new(plan.Check.PreprocessorFile ?? location.File, plan.Check.SourceLine));
            owner.instructions.WriteByte(BadMatch);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));

            return true;

            void Search(Expr.Call call)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(keySlot, 1);
                ReloadOutgoingY(sourceSlot, 0);
                EmitBranchCall(call, at);
            }
        }

        private const int ByteTailCommandOperands = 7;

        private bool TryEmitTupleOptionWrites(FunctionDefinition function)
        {
            if (ReadTupleOptionWrites(function) is not { } plan)
            {
                return false;
            }

            var (width, flag, tagged, reject, value) = plan;
            int entry = entries[(function.Name, function.Arity)];
            var choices = tagged.OrderByDescending(item => item.Key, AtomDispatchOrder)
                .Select(item => (Option: item, Target: Label())).ToArray();
            int untagged = Label();
            int done = Label();
            int invalid = Label();
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, untagged);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 2);
            EmitAtomMatrixSelection(3, invalid, choices.Reverse().Select(choice => (choice.Option.Key, choice.Target)));
            foreach (var choice in choices)
            {
                Mark(choice.Target);
                if (choice.Option.TupleArity is int size)
                {
                    owner.EmitTupleCheck(2, size, invalid);
                }

                Replace(choice.Option);
            }

            Mark(untagged);
            owner.EmitAtomTest(2, flag.Key.Name, invalid);
            Replace(flag);
            Mark(done);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            if (ReadStackFreeThrow(reject, requireCallerHandler: true) is { } raise)
            {
                EmitLiteralRejection((raise, value), location);
            }
            else
            {
                owner.EmitConstant(value, 0);
                EmitRegisterTailTarget(reject with { Module = ErlangModuleNames.Module }, 1, location);
            }

            return true;

            void Replace(TupleOptionWrite write)
            {
                int next = write.Constant is null ? 3 : 2;
                EmitOwnedRecordHeap(width + 1, next);
                var registers = new int[width];
                int last = write.Slot == width - 1 ? width - 2 : width - 1;
                for (int i = 0; i < width; i++)
                {
                    if (i != write.Slot)
                    {
                        registers[i] = i == last ? 1 : next++;
                        owner.EmitTuplePart(1, i, registers[i]);
                    }
                }

                owner.EmitTupleHeader(XRegisterTag, width, 1);
                for (int i = 0; i < width; i++)
                {
                    if (i == write.Slot && write.Constant is { } constant)
                    {
                        owner.LiteralOperand(constant);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, i == write.Slot ? 2 : registers[i]);
                    }
                }

                EmitTailLocal(entry, function.Arity, null);
            }
        }

        private sealed record PairedOptions(Atom Tag, int Width, Expr.Binary Append);

        private PairedOptions? ReadPairedOptions(IReadOnlyList<Clause> rows)
        {
            if (rows is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        AliasPattern alias]
                    }, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                    Body: Expr.Tuple { Items: [Expr.Variable kept, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }] }
                },
                {
                    Guard: var listTest, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom listKey },
                        Erlang.Pattern.Variable list]
                    }, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] }],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Variable passed, Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.Variable prefix, Right: Expr.Variable suffix
                        } append]
                    }
                },
                {
                    Guard: var intTest, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom intKey },
                        Erlang.Pattern.Variable number]
                    }, Erlang.Pattern.Tuple { Items: [var skip, Erlang.Pattern.Variable e] }],
                    Body: Expr.Tuple replace
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, AliasPattern pair], Body: Expr.Variable original }]
                || !TryReadPatternAlias(alias, out var value, out var pattern) || pattern is not Erlang.Pattern.Tuple tuple
                || tuple.Items.Count == 0 || !tuple.Items.All(IsWildcard) || !DistinctBindings(value, a, b)
                || kept.Name != a.Name || item.Name != value.Name || tail.Name != b.Name || !tag.Equals(listKey) || !tag.Equals(intKey)
                || !DistinctBindings(list, c, d) || !IsUnaryEntryTest(listTest, AutoImportNames.IsList, list)
                || c.Name != passed.Name || d.Name != suffix.Name || prefix.Name != list.Name
                || !IsWildcard(skip) || !DistinctBindings(number, e) || !IsUnaryEntryTest(intTest, AutoImportNames.IsInteger, number)
                || !MatchesVariables(replace.Items, number, e) || !TryReadPatternAlias(pair, out var acc, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items.Count: 2 } state || !state.Items.All(IsWildcard)
                || ignored.Name == acc.Name || IsWildcard(acc) || acc.Name != original.Name)
                return null;

            return new(tag, tuple.Items.Count, append);
        }

        private bool TryEmitPairedOptions(FunctionDefinition function, int failure)
        {
            if (ReadPairedOptions(function.Clauses) is not { } plan)
                return false;

            int scalar = Label();
            int integer = Label();
            int fallback = Label();
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                fallback
            );
            owner.EmitTuplePart(0, 1, 2);
            EmitTupleArityGuard(2, plan.Width, scalar);
            CheckState(scalar);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                1
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            Mark(scalar);
            CheckState(fallback);
            owner.EmitTuplePart(1, 1, 3);
            EmitProjectionTest(IsList, 2, integer);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = location;
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, plan.Append.Operator, 2);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(integer);
            EmitProjectionTest(IsInteger, 2, fallback);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 3));
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(fallback);
            EmitTupleArityGuard(1, 2, failure);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void CheckState(int wrongArity)
            {
                // A non-tuple can never match the accumulator. A tuple of a
                // different arity still participates in the next row.
                EmitProjectionTest(IsTuple, 1, failure);
                owner.Op(TestArity, LabelTag, wrongArity);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }
        }

        private bool TryEmitProjectedFoldRecord(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: 0 }
                || function.IsInlineFailure || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Arity == 2)
                return TryEmitPairedOptions(function, failure);

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound,
                            Value: Expr.Call { Arguments: [Expr.FunctionReference reference, var seed, Expr.Variable input] } call
                        },
                    var built]
                    }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [var left, var right] }
                || ReadRowPayload(left) is not
                {
                    Extra: null, Pattern: Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                } key
                || ReadEventRecord(right) is not { Alias: null, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(input.Name, out int field)
                || !DistinctBindings(
                    whole,
                    a,
                    b,
                    bound,
                    new Erlang.Pattern.Variable(input.Name)
                )
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(call, out _)
                || ReadFoldTuple(built) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable x, Expr.Variable y,
                    Expr.Variable original, Expr.Variable result, ..]
                } tuple
                || x.Name != a.Name || y.Name != b.Name || original.Name != whole.Name || bound.Name != result.Name)
                return false;

            var defaults = new List<Term>();
            foreach (var item in tuple.Items.Skip(5))
            {
                if (!TryFoldSourceConstant(item, out var value))
                    return false;

                defaults.Add(value);
            }

            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitDetailRecordTest(
                1,
                key.Width,
                key.Tag,
                failure
            );
            owner.EmitTuplePart(1, key.Index, 1);
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(0, 1, 2);
            EmitDetailRecordTest(
                2,
                row.Count,
                row.Tag,
                failure
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 3, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 0);
            owner.EmitTuplePart(2, field, 2);
            owner.EmitConstant(initial, 1);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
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
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            foreach (var value in defaults)
                owner.LiteralOperand(value);

            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
