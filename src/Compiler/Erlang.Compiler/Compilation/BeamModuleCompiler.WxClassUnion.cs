using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitWxClassIndexOverload(FunctionDefinition function)
        {
            int arity = function.Arity;
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || arity is < 2 or > 4
                || function.Clauses is not [var compound, var numeric]
                || numeric.Patterns[1] is not Pattern.Variable scalar
                || ReadWxIndexExtras(compound) is not { } compoundExtras
                || ReadWxIndexExtras(numeric) is not { } numericExtras
                || compoundExtras.Tuple != numericExtras.Tuple || compoundExtras.Mapped != numericExtras.Mapped
                || !ReadsBounds(compound.Guard, compoundExtras.Guards, compoundExtras.Mapped)
                || !ReadsBounds(numeric.Guard, [scalar.Name, .. numericExtras.Guards], numericExtras.Mapped)
                || ReadWxClassUnionObject(compound.Patterns[0]) is not { } compoundReceiver
                || ReadWxClassUnionObject(numeric.Patterns[0]) is not { } scalarReceiver
                || compound.Body is not Expr.Sequence { Items: [var compoundCheck, ..] }
                || numeric.Body is not Expr.Sequence { Items: [var scalarCheck, ..] }
                || ReadWxClassTest(compoundCheck, compoundReceiver.Type) is not { } expected
                || ReadWxClassTest(scalarCheck, scalarReceiver.Type) is not { } fallback
                || !expected.Class.Equals(fallback.Class))
            {
                return false;
            }

            int receiverType = arity;
            var union = function with { Clauses = [compound] };
            var integer = function with { Clauses = [numeric] };
            if (!TryEmitWxClassUnionCommand(union, validateOnly: true, preparedReceiver: receiverType)
                || !TryEmitWxObjectCommand(
                    integer,
                    sharedType: receiverType,
                    validateOnly: true,
                    scalarAfterUnion: true
                ))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int scalarEntry = Label();
            EmitDetailRecordTest(
                0,
                4,
                Term.A("wx_ref"),
                failure
            );
            owner.EmitTuplePart(0, 2, receiverType);
            EmitDetailRecordTest(
                1,
                4,
                Term.A("wx_ref"),
                scalarEntry
            );
            EmitExtraShape(scalarEntry);
            EmitExtras(compoundExtras.Tuple ? scalarEntry : failure);
            TryEmitWxClassUnionCommand(union, functionFailure: failure, preparedReceiver: receiverType);
            Mark(scalarEntry);
            EmitExtraShape(failure);
            EmitIntegerTest(1, failure);
            EmitExtras(failure);

            return TryEmitWxObjectCommand(
                integer,
                sharedType: receiverType,
                functionFailure: failure,
                scalarAfterUnion: true
            );

            void EmitExtraShape(int failedArity)
            {
                if (compoundExtras.Tuple)
                {
                    owner.Op(IsTuple, LabelTag, failure);
                    owner.Operand(XRegisterTag, 2);
                    owner.Op(TestArity, LabelTag, failedArity);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, compoundExtras.Guards.Length);
                }
            }

            void EmitExtras(int rejected)
            {
                for (int index = 0; index < compoundExtras.Guards.Length; index++)
                {
                    if (compoundExtras.Tuple)
                    {
                        owner.EmitTuplePart(2, index, receiverType + 1);
                        EmitIntegerTest(receiverType + 1, rejected);
                    }
                    else if (compoundExtras.Mapped)
                    {
                        owner.Op(IsList, LabelTag, rejected);
                        owner.Operand(XRegisterTag, index + 2);
                    }
                    else
                    {
                        EmitIntegerTest(index + 2, rejected);
                    }
                }
            }

            void EmitIntegerTest(int register, int rejected)
            {
                owner.Op(IsInteger, LabelTag, rejected);
                owner.Operand(XRegisterTag, register);
            }

            bool ReadsBounds(Expr? guard, string[] bounds, bool lastList) => bounds.Length == 0 ? guard is null
                : guard is not null && bounds.Distinct(StringComparer.Ordinal).Count() == bounds.Length
                    && ReadForwardGuard(guard, bounds) is { } tests
                    && FlattenForwardConjunction(tests).SequenceEqual(
                        Enumerable.Range(0, bounds.Length).Select(index => new ForwardGuard.Test(
                            lastList && index == bounds.Length - 1 ? IsList : IsInteger,
                            index
                        ))
                    );
        }

        private static (bool Tuple, bool Mapped, string[] Guards, string[] Forwarded, string[] Bound)? ReadWxIndexExtras(
            Clause clause,
            bool includeMappedTuple = false
        )
        {
            if (clause.Patterns.Count == 2)
            {
                return (false, false, [], [], []);
            }

            if (includeMappedTuple && clause.Patterns is [_, _, AliasPattern pairWithOptions, Pattern.Variable optionsTail]
                && TryReadPatternAlias(pairWithOptions, out var whole, out var fields)
                && fields is Pattern.Tuple { Items: [Pattern.Variable row, Pattern.Variable column] }
                && DistinctBindings(
                    whole,
                    row,
                    column,
                    optionsTail
                ))
            {
                return (true, true, [row.Name, column.Name, optionsTail.Name], [whole.Name], [whole.Name, row.Name, column.Name]);
            }

            if (clause.Patterns.Count == 4 && clause.Patterns[2] is Pattern.Variable first
                && clause.Patterns[3] is Pattern.Variable second && DistinctBindings(first, second))
            {
                string[] dimensions = [first.Name, second.Name];

                return (false, false, dimensions, dimensions, dimensions);
            }

            if (clause.Patterns.Count == 3 && clause.Patterns[2] is Pattern.Variable options
                && options.Name != VariableScopeNames.Wildcard)
            {
                return (false, true, [options.Name], [], []);
            }

            if (clause.Patterns.Count == 3 && clause.Patterns[2] is AliasPattern pair
                && TryReadPatternAlias(pair, out var shape, out var tuple)
                && tuple is Pattern.Tuple { Items: [Pattern.Variable width, Pattern.Variable height] }
                && DistinctBindings(shape, width, height))
            {
                return (true, false, [width.Name, height.Name], [shape.Name], [shape.Name, width.Name, height.Name]);
            }

            return null;
        }

        private bool TryEmitWxLinkedClassUnions(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not
                [
                {
                    Patterns: [var head, var left, var right, Pattern.Variable options],
                    Guard: Expr.Call { Function: "is_list", DynamicRemote: false, Arguments: [Expr.Variable guarded] } guard,
                    Body: Expr.Sequence { Items: var body }
                }] || !owner.ResolvesErlangBif(guard) || guarded.Name != options.Name
                || ReadWxClassUnionObject(head) is not { } receiver
                || ReadWxClassUnionObject(left) is not { } first
                || ReadWxClassUnionObject(right) is not { } second
                || body.Count < 9 || (body.Count - 7) % 2 != 0
                || ReadWxClassTest(body[0], receiver.Type) is not { } receiverCheck
                || body[^4] is not Expr.Match { Pattern: Pattern.Variable mapper, Value: Expr.Fun { SelfName: null } lambda }
                || body[^3] is not Expr.Match
                {
                    Pattern: Pattern.Variable mapped,
                    Value: Expr.Call
                    {
                        Module: "lists", Function: "map", DynamicRemote: false,
                        Arguments: [Expr.Variable fn, Expr.Variable source]
                    } map
                } || fn.Name != mapper.Name || source.Name != options.Name || !ReadWxOptions(lambda.Clauses, out _, out _)
                || body[^2] is not Expr.Call
                {
                    Module: "wxe_util", Function: "queue_cmd", DynamicRemote: false,
                    Arguments: [
                        Expr.Variable target, Expr.Call firstCast, Expr.Call secondCast, Expr.Variable result,
                        Expr.Case environment, Expr.Literal { Value: Integer command }
                    ]
                } queue || target.Name != receiver.Object || result.Name != mapped.Name
                || body[^1] is not Expr.Call
                {
                    Module: "wxe_util", Function: "rec", DynamicRemote: false, Arguments: [Expr.Literal { Value: Integer received }]
                } receive || !command.Equals(received))
            {
                return false;
            }

            int count = (body.Count - 7) / 2;
            if (ReadSelection(body[count + 1], firstCast, first) is not { } a
                || ReadSelection(body[^5], secondCast, second) is not { } b)
            {
                return false;
            }

            // A second binding of a probe is an exact match, including caught
            // false and any non-boolean parent_class result. It cannot be
            // replaced by a second, independent dispatch.
            var probes = new (Atom Class, Expr.Call Test, Expr.Call Check, Expr.Call Retest, Expr.Match Match)[count];
            var bindings = new List<string>
            {
                receiver.Object, receiver.Type, first.Object, first.Type, second.Object, second.Type,
                options.Name, mapper.Name, mapped.Name, a.Name, b.Name
            };
            for (int index = 0; index < count; index++)
            {
                if (ReadProtectedWxClassTest(body[index + 1], first.Type) is not { } probe
                    || body[count + index + 2] is not Expr.Match match
                    || ReadProtectedWxClassTest(match, second.Type) is not { } repeat
                    || repeat.Result != probe.Result || !repeat.Class.Equals(probe.Class)
                    || ReadWxClassedChoice(
                        a.Arms[index],
                        probe.Result,
                        probe.Class,
                        second.Type
                    ) is not { } check
                    || !check.Class.Equals(probe.Class)
                    || b.Arms[index] is not
                    {
                        Patterns: [], Guard: Expr.Variable condition, Body: Expr.Literal { Value: Atom selected }
                    } || condition.Name != probe.Result || !selected.Equals(probe.Class))
                {
                    return false;
                }

                bindings.Add(probe.Result);
                probes[index] = (probe.Class, probe.Call, check.Call, repeat.Call, match);
            }

            if (bindings.Contains(VariableScopeNames.Wildcard) || bindings.Distinct(StringComparer.Ordinal).Count() != bindings.Count
                || !UsesFreshWxEnvironment(environment, bindings)
                || ClosureCaptures.Capture(lambda, bindings.ToDictionary(name => name, _ => (Term)Nil.Value)).Count != 0)
            {
                return false;
            }

            int arity = function.Arity;
            int failure = owner.nextLabel - 2;
            for (int register = 0; register < arity - 1; register++)
            {
                EmitDetailRecordTest(
                    register,
                    4,
                    Term.A("wx_ref"),
                    failure
                );
            }

            EmitForwardGuard(new ForwardGuard.Test(IsList, arity - 1), failure);
            const int secondType = 0;
            int firstType = count + 1;
            int optionSlot = firstType + 1;
            int token = optionSlot + arity;
            int frame = token + 1;
            EmitFrameAllocation(arity, frame);
            owner.EmitSlotKills([.. Enumerable.Range(0, optionSlot), token]);
            for (int register = arity - 1; register >= 0; register--)
            {
                SaveOutgoingX(register, token - 1 - register);
            }

            BeamSourceLocation previous = location;
            owner.EmitTuplePart(0, 2, 0);
            CheckClass(
                XRegisterTag,
                0,
                receiverCheck.Class,
                receiverCheck.Call
            );
            ReadType(1, firstType);
            for (int index = 0; index < count; index++)
            {
                EmitProtectedWxClass(
                    token,
                    YRegisterTag,
                    firstType,
                    count - index,
                    probes[index].Class,
                    probes[index].Test,
                    ref previous
                );
            }

            ReadType(2, secondType);
            // The first selection contains a checked class join in each arm.
            // Every repeated protected call consumes four labels.
            int firstJoin = owner.nextLabel + 2 * count - 1;
            int secondJoin = firstJoin + 4 * count + count;
            int missing = secondJoin + 1;
            int invalidSecond = missing + 1;
            int invalidFirst = invalidSecond + 1;
            SelectClass(
                firstJoin,
                firstType,
                invalidFirst,
                validate: true
            );
            for (int index = 0; index < count; index++)
            {
                EmitProtectedWxClass(
                    token,
                    YRegisterTag,
                    secondType,
                    -1,
                    probes[index].Class,
                    probes[index].Retest,
                    ref previous
                );
                owner.Op(ExactEqualTest, LabelTag, invalidFirst + count - index);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, count - index);
            }

            SelectClass(
                secondJoin,
                token,
                invalidSecond,
                validate: false
            );
            // Move the first class into the dead options slot. Each cast
            // consumes one pair and keeps the result in a released Y slot.
            owner.EmitClosureAllocation(0, 0, 1);
            EmitWxOptionMapper(lambda, 0);
            ReloadOutgoingY(optionSlot, 1);
            owner.MoveRegister(
                YRegisterTag,
                firstType,
                YRegisterTag,
                optionSlot
            );
            EmitRangeTrim(optionSlot, arity + 1);
            previous = EmitBranchCall(map, previous);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, arity);
            previous = EmitBranchCall(firstCast, previous);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(arity - 1, 1);
            SaveOutgoingX(0, arity - 1);
            EmitRangeTrim(1, arity - 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            previous = EmitBranchCall(secondCast, previous);
            EmitWxEnvironmentCheck(1, missing);
            owner.EmitTuplePart(1, 1, arity);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(command, arity + 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(arity - 1, 0);
            previous = EmitBranchCall(queue, previous);
            owner.EmitConstant(command, 0);
            EmitRetiredBranch(receive, 0, previous);

            Mark(Label());
            owner.EmitConstant(Term.Tuple(Term.A("wx"), Term.A("unknown_env")), 0);
            owner.EmitCallLine((Expr.Call)environment.Clauses[1].Body, CallLocation(receive, previous));
            Fail();
            Reject(secondType, b.Error);
            Reject(firstType, a.Error);
            for (int index = probes.Length - 1; index >= 0; index--)
            {
                Mark(Label());
                var match = probes[index].Match;
                owner.EmitLine(match.SourceLine == 0 ? CallLocation(probes[index].Retest, previous)
                    : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;

            (string Name, IReadOnlyList<Clause> Arms, Expr.Call Error)? ReadSelection(
                Expr selection,
                Expr.Call cast,
                (string Object, string Type) input
            )
            {
                if (selection is not Expr.Match
                    {
                        Pattern: Pattern.Variable name, Value: Expr.If { Clauses: var arms }
                    } || arms.Count != count + 1
                    || arms[^1] is not
                    {
                        Patterns: [], Guard: Expr.Literal { Value: Atom { Name: "true" } },
                        Body: Expr.Call
                        {
                            Function: "error", DynamicRemote: false,
                            Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: "badarg" } }, Expr.Variable type] }]
                        } error
                    } || type.Name != input.Type || !owner.ResolvesErlangBif(error)
                    || cast is not
                    {
                        Module: "wx", Function: "typeCast", DynamicRemote: false,
                        Arguments: [Expr.Variable value, Expr.Variable selectedType]
                    } || value.Name != input.Object || selectedType.Name != name.Name)
                {
                    return null;
                }

                return (name.Name, arms, error);
            }

            void ReadType(int register, int slot)
            {
                owner.Op(GetTupleElement, YRegisterTag, token - 1 - register);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(YRegisterTag, slot);
            }

            void CheckClass(
                int tag,
                int register,
                Atom expected,
                Expr.Call call
            )
            {
                int valid = Label();
                owner.Op(ExactNotEqualTest, LabelTag, valid);
                owner.Operand(tag, register);
                owner.LiteralOperand(expected);
                owner.MoveRegister(
                    tag,
                    register,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Term.A("parent_class"), 2);
                if (tag == YRegisterTag)
                {
                    owner.EmitSlotKills([firstType]);
                }

                owner.EmitConstant(expected, 0);
                owner.EmitCallLine(call, previous);
                previous = CallLocation(call, previous);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                Mark(valid);
            }

            void SelectClass(
                int join,
                int destination,
                int invalid,
                bool validate
            )
            {
                for (int index = 0; index < probes.Length; index++)
                {
                    bool last = index + 1 == probes.Length;
                    var probe = probes[index];
                    owner.Op(ExactEqualTest, LabelTag, last ? invalid : owner.nextLabel + (validate ? 1 : 0));
                    owner.Operand(YRegisterTag, count - index);
                    owner.LiteralOperand(Term.A("true"));
                    if (validate)
                    {
                        CheckClass(
                            YRegisterTag,
                            secondType,
                            probe.Class,
                            probe.Check
                        );
                    }

                    owner.EmitConstant(probe.Class, destination, YRegisterTag);
                    if (!last)
                    {
                        JumpTo(join);
                    }

                    Mark(Label());
                }
            }

            void Reject(int slot, Expr.Call error)
            {
                Mark(Label());
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(Term.A("badarg"));
                owner.Operand(YRegisterTag, slot);
                owner.EmitCallLine(error, previous);
                previous = CallLocation(error, previous);
                Fail();
            }

            void Fail()
            {
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, "error", 1));
                owner.Operand(BeamWire.UnsignedTag, frame);
            }
        }

        private bool TryEmitWxClassUnionCommand(
            FunctionDefinition function,
            bool validateOnly = false,
            int? functionFailure = null,
            bool unaryFallback = false,
            (int Receiver, int Value)? preparedClasses = null,
            bool unaryTagValidated = false,
            int? preparedReceiver = null,
            bool checkedMappedTuple = false
        )
        {
            int arity = function.Arity;
            bool hasReceiver = arity >= 2;
            bool indexedOverload = preparedReceiver is not null || checkedMappedTuple;
            if (arity < 1 || arity > (indexedOverload ? 4 : 3) || unaryFallback && hasReceiver
                || preparedClasses is not null && arity != 2 || indexedOverload && arity < 2
                || function.Clauses is not [{ Body: Expr.Sequence sequence } clause] || sequence.Items.Count < 4)
            {
                return false;
            }

            Pattern.Variable? extra = null;
            bool mapped = false;
            var indexed = indexedOverload ? ReadWxIndexExtras(clause, includeMappedTuple: checkedMappedTuple) : null;
            if (indexedOverload && indexed is null)
            {
                return false;
            }

            if (checkedMappedTuple)
            {
                if (indexed is not { Tuple: true, Mapped: true } || clause.Patterns[^1] is not Pattern.Variable options)
                {
                    return false;
                }

                extra = options;
                mapped = true;
            }
            else if ((!indexedOverload || indexed is { Mapped: true }) && arity == 3)
            {
                if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                    || clause.Guard is not Expr.Call
                    {
                        Function: "is_integer" or "is_list", Arguments: [Expr.Variable guarded]
                    } guard || !owner.ResolvesErlangBif(guard))
                {
                    return false;
                }

                mapped = guard.Function == "is_list";
                if (clause.Patterns[mapped ? 2 : 1] is not Pattern.Variable argument || argument.Name != guarded.Name)
                {
                    return false;
                }

                extra = argument;
            }
            else if (!indexedOverload && clause.Guard is not null)
            {
                return false;
            }

            var receive = sequence.Items[^1] as Expr.Call;
            bool readsResult = receive is
            {
                Module: "wxe_util", Function: "rec", DynamicRemote: false,
                Arguments: [Expr.Literal { Value: Integer }]
            };
            int queueIndex = sequence.Items.Count - (readsResult ? 2 : 1);
            int valueRegister = mapped || indexedOverload ? 1 : arity - 1;
            if (sequence.Items[queueIndex] is not Expr.Call
                {
                    Module: "wxe_util", Function: "queue_cmd", DynamicRemote: false,
                } queue || queue.Arguments.Count != arity + 2
                || extra is not null && !readsResult
                || queue.Arguments[valueRegister] is not Expr.Call
                {
                    Module: "wx", Function: "typeCast", DynamicRemote: false,
                    Arguments: [Expr.Variable input, Expr.Variable castType]
                } cast
                || queue.Arguments[arity] is not Expr.Case environment
                || queue.Arguments[arity + 1] is not Expr.Literal { Value: Integer command }
                || readsResult && receive!.Arguments[0] is Expr.Literal { Value: Integer received } && !command.Equals(received)
                || ReadWxClassUnionObject(clause.Patterns[valueRegister]) is not { } valueObject
                || input.Name != valueObject.Object
                || !IsWxEnvironment(environment)
                || queueIndex < (mapped ? 3 : 1)
                || sequence.Items[queueIndex - (mapped ? 3 : 1)] is not Expr.Match
                {
                    Pattern: Pattern.Variable selected, Value: Expr.If
                    {
                        Clauses: [..,
                        {
                            Patterns: [], Guard: Expr.Literal { Value: Atom { Name: "true" } },
                            Body: Expr.Call
                            {
                                Function: "error", DynamicRemote: false, Arguments:
                                [Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: "badarg" } }, Expr.Variable badType] }]
                            } error
                        }]
                    } decision
                }
                || castType.Name != selected.Name || badType.Name != valueObject.Type
                || !owner.ResolvesErlangBif(error))
            {
                return false;
            }

            int prefix = hasReceiver ? 1 : 0;
            int classCount = decision.Clauses.Count - 1;
            if (classCount < 2 || extra is not null && classCount != 2
                || unaryTagValidated && (hasReceiver || classCount != 2)
                || queueIndex != prefix + classCount + (mapped ? 3 : 1))
            {
                return false;
            }

            Expr.Fun? mapper = null;
            Expr.Call? map = null;
            var bindings = new List<string> { valueObject.Object, valueObject.Type, selected.Name };
            if (indexed is { } layout)
            {
                if (!queue.Arguments.Skip(2).Take(layout.Forwarded.Length).OfType<Expr.Variable>()
                    .Select(variable => variable.Name).SequenceEqual(layout.Forwarded))
                {
                    return false;
                }

                bindings.AddRange(layout.Bound);
            }

            if (extra is not null)
            {
                bindings.Add(extra.Name);
                if (mapped)
                {
                    if (sequence.Items[queueIndex - 2] is not
                        Expr.Match { Pattern: Pattern.Variable mapperBinding, Value: Expr.Fun { SelfName: null } lambda }
                        || sequence.Items[queueIndex - 1] is not Expr.Match
                        {
                            Pattern: Pattern.Variable resultBinding,
                            Value: Expr.Call
                            {
                                Module: "lists", Function: "map", DynamicRemote: false,
                                Arguments: [Expr.Variable mapperArgument, Expr.Variable mapInput]
                            } mapCall
                        }
                        || queue.Arguments[arity - 1] is not Expr.Variable mappedArgument
                        || mapperArgument.Name != mapperBinding.Name || mapInput.Name != extra.Name
                        || mappedArgument.Name != resultBinding.Name || !ReadWxOptions(lambda.Clauses, out _, out _))
                    {
                        return false;
                    }

                    mapper = lambda;
                    map = mapCall;
                    bindings.Add(mapperBinding.Name);
                    bindings.Add(resultBinding.Name);
                }
                else if (queue.Arguments[1] is not Expr.Variable index || index.Name != extra.Name)
                {
                    return false;
                }
            }

            (Atom Class, Expr.Call Call)? receiverCheck = null;
            if (hasReceiver)
            {
                if (ReadWxClassUnionObject(clause.Patterns[0]) is not { } receiverObject
                    || queue.Arguments[0] is not Expr.Variable target || target.Name != receiverObject.Object
                    || ReadWxClassTest(sequence.Items[0], receiverObject.Type) is not { } check)
                {
                    return false;
                }

                bindings.Add(receiverObject.Object);
                bindings.Add(receiverObject.Type);
                receiverCheck = check;
            }

            var classes = new (Atom Class, Expr.Call Call)[classCount];
            for (int index = 0; index < classCount; index++)
            {
                if (ReadProtectedWxClassTest(sequence.Items[prefix + index], valueObject.Type) is not { } test
                    || decision.Clauses[index] is not
                    {
                        Patterns: [], Guard: Expr.Variable condition,
                        Body: Expr.Literal { Value: Atom selectedClass }
                    }
                    || condition.Name != test.Result || !selectedClass.Equals(test.Class))
                {
                    return false;
                }

                bindings.Add(test.Result);
                classes[index] = (test.Class, test.Call);
            }

            if (bindings.Contains(VariableScopeNames.Wildcard)
                || bindings.Distinct(StringComparer.Ordinal).Count() != bindings.Count
                || !UsesFreshWxEnvironment(environment, bindings)
                || mapper is not null && ClosureCaptures.Capture(
                    mapper,
                    bindings.ToDictionary(name => name, _ => (Term)Nil.Value)).Count != 0)
            {
                return false;
            }

            if (validateOnly)
            {
                return true;
            }

            // Each class check uses four labels. Selection uses one per class plus two error labels.
            int failure = unaryFallback ? owner.nextLabel + 5 * classCount + 2 : functionFailure ?? owner.nextLabel - 2;
            int typeSlot = classCount - 1;
            int token = classCount + arity;
            int frame = token + 1;
            int receiverSlot = token - 1;
            int valueSlot = receiverSlot - valueRegister;
            for (int register = 0; !checkedMappedTuple && !unaryTagValidated && preparedClasses is null
                && preparedReceiver is null && register < arity; register++)
            {
                if (register != 0 && register != valueRegister)
                {
                    continue;
                }

                EmitDetailRecordTest(
                    register,
                    4,
                    Term.A("wx_ref"),
                    failure
                );
            }

            if (extra is not null && !indexedOverload)
            {
                owner.Op(mapped ? IsList : IsInteger, LabelTag, failure);
                owner.Operand(XRegisterTag, mapped ? 2 : 1);
            }

            int live = preparedClasses is { } prepared ? Math.Max(prepared.Receiver, prepared.Value) + 1
                : preparedReceiver is int receiver ? receiver + 1 : arity;
            EmitFrameAllocation(live, frame);
            BeamSourceLocation previous = location;
            if (receiverCheck is { } receiverClass)
            {
                owner.instructions.WriteByte(InitYRegisters);
                owner.instructions.WriteByte(ExtendedListOperand);
                int init = preparedClasses is null ? classCount : classCount - 1;
                owner.Operand(BeamWire.UnsignedTag, init + 1);
                for (int slot = 0; slot < init; slot++)
                {
                    owner.Operand(YRegisterTag, slot);
                }

                owner.Operand(YRegisterTag, token);
                if (preparedClasses is { } classesInRegisters)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        classesInRegisters.Value,
                        YRegisterTag,
                        typeSlot
                    );
                }

                for (int register = arity - 1; register >= 0; register--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        register,
                        YRegisterTag,
                        receiverSlot - register
                    );
                }
                if (preparedClasses is null && preparedReceiver is null)
                {
                    owner.EmitTuplePart(0, 2, 0);
                }

                int receiverType = preparedClasses?.Receiver ?? preparedReceiver ?? 0;
                int checkedReceiver = Label();
                owner.Op(ExactNotEqualTest, LabelTag, checkedReceiver);
                owner.Operand(XRegisterTag, receiverType);
                owner.LiteralOperand(receiverClass.Class);
                ApplyClass(
                    XRegisterTag,
                    receiverType,
                    receiverClass.Class,
                    receiverClass.Call
                );
                Mark(checkedReceiver);
            }
            else
            {
                EmitFrameInitialization(0, typeSlot);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    valueSlot
                );
            }

            if (preparedClasses is null)
            {
                owner.Op(GetTupleElement, hasReceiver ? YRegisterTag : XRegisterTag, hasReceiver ? valueSlot : 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(YRegisterTag, typeSlot);
            }
            for (int index = 0; index < classCount; index++)
            {
                var (expected, call) = classes[index];
                EmitProtectedWxClass(
                    token,
                    YRegisterTag,
                    typeSlot,
                    typeSlot - index - 1,
                    expected,
                    call,
                    ref previous
                );
            }

            int[] nextClass = classes.SkipLast(1).Select(_ => Label()).ToArray();
            int chosen = Label();
            int missingEnvironment = Label();
            int badArgument = Label();
            for (int index = 0; index < classCount; index++)
            {
                int slot = typeSlot - index - 1;
                bool last = slot < 0;
                owner.Op(ExactEqualTest, LabelTag, last ? badArgument : nextClass[index]);
                owner.Operand(last ? XRegisterTag : YRegisterTag, last ? 0 : slot);
                owner.LiteralOperand(Term.A("true"));
                owner.EmitConstant(classes[index].Class, mapped ? token : 1, mapped ? YRegisterTag : XRegisterTag);
                if (!last)
                {
                    JumpTo(chosen);
                    Mark(nextClass[index]);
                }
            }

            Mark(chosen);
            bool relocatesDimensions = indexedOverload && arity > 2 && !mapped;
            int retained = relocatesDimensions || checkedMappedTuple ? arity - 1 : extra is null ? prefix : 2;
            int removed = frame - retained;
            int[] dimensionSlots = relocatesDimensions ? Enumerable.Range(2, arity - 2)
                .Select(register => receiverSlot - register).ToArray() : [];
            int preparedReceiverSlot = 0;
            if (mapper is not null)
            {
                owner.EmitClosureAllocation(0, 0, 1);
                EmitWxOptionMapper(mapper, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    receiverSlot - (arity - 1),
                    XRegisterTag,
                    1
                );
                int removedBeforeMap = frame - arity;
                Trim(removedBeforeMap, arity);
                owner.EmitCallLine(map!, previous);
                previous = CallLocation(map!, previous);
                owner.Op(ExternalCall, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import("lists", "map", 2));
                owner.MoveRegister(
                    YRegisterTag,
                    valueSlot - removedBeforeMap,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    YRegisterTag,
                    arity - 1,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    arity - 1
                );
                if (checkedMappedTuple)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    preparedReceiverSlot = 1;
                }

                Trim(1, retained);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
            }
            else
            {
                owner.MoveRegister(
                    YRegisterTag,
                    valueSlot,
                    XRegisterTag,
                    0
                );
                if (relocatesDimensions)
                {
                    int[] savedSlots = [receiverSlot, .. dimensionSlots];
                    var available = new Queue<int>(Enumerable.Range(removed, retained).Reverse()
                        .Where(slot => !savedSlots.Contains(slot)));
                    for (int index = dimensionSlots.Length - 1; index >= 0; index--)
                    {
                        int from = dimensionSlots[index];
                        if (from < removed)
                        {
                            int to = available.Dequeue();
                            owner.MoveRegister(
                                YRegisterTag,
                                from,
                                YRegisterTag,
                                to
                            );
                            dimensionSlots[index] = to;
                        }

                        dimensionSlots[index] -= removed;
                    }

                    preparedReceiverSlot = receiverSlot - removed;
                }
                else if (hasReceiver)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        extra is null ? receiverSlot : receiverSlot - 1,
                        YRegisterTag,
                        token
                    );
                }

                Trim(frame - retained, retained);
            }
            owner.EmitCallLine(cast, previous);
            owner.Op(ExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import("wx", "typeCast", 2));
            EmitWxEnvironmentCheck(1, missingEnvironment);
            owner.EmitTuplePart(1, 1, arity);
            if (relocatesDimensions)
            {
                for (int index = dimensionSlots.Length - 1; index >= 0; index--)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        dimensionSlots[index],
                        XRegisterTag,
                        index + 2
                    );
                }
            }

            if (mapped)
            {
                if (checkedMappedTuple)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }

                owner.MoveRegister(
                    YRegisterTag,
                    arity - 2,
                    XRegisterTag,
                    arity - 1
                );
            }

            if (hasReceiver)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    valueRegister
                );
            }

            if (extra is not null && !mapped)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
            }

            owner.EmitConstant(command, arity + 1);
            if (hasReceiver)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    preparedReceiverSlot,
                    XRegisterTag,
                    0
                );
                if (readsResult)
                {
                    Trim(retained, 0);
                }
            }

            owner.EmitCallLine(queue, CallLocation(cast, previous));
            owner.Op(readsResult ? ExternalCall : TailExternalCallWithFrame, BeamWire.UnsignedTag, arity + 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import("wxe_util", "queue_cmd", arity + 2));
            if (readsResult)
            {
                owner.EmitConstant(command, 0);
                owner.EmitCallLine(receive!, CallLocation(queue, previous));
                TailCall("wxe_util", "rec", 0);
            }
            else
            {
                owner.Operand(BeamWire.UnsignedTag, prefix);
            }

            Mark(missingEnvironment);
            owner.EmitConstant(Term.Tuple(Term.A("wx"), Term.A("unknown_env")), 0);
            if (readsResult)
            {
                owner.EmitCallLine(queue, CallLocation(receive!, previous));
            }
            TailCall(ErlangModuleNames.Module, "error", frame);
            Mark(badArgument);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(Term.A("badarg"));
            owner.Operand(YRegisterTag, typeSlot);
            owner.EmitCallLine(error, CallLocation(queue, previous));
            TailCall(ErlangModuleNames.Module, "error", frame);

            return true;

            void ApplyClass(
                int tag,
                int register,
                Atom expected,
                Expr.Call call
            )
            {
                owner.MoveRegister(
                    tag,
                    register,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Term.A("parent_class"), 2);
                owner.EmitConstant(expected, 0);
                owner.EmitCallLine(call, previous);
                previous = CallLocation(call, previous);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            }

            void Trim(int count, int remaining)
            {
                owner.Op(TrimFrame, BeamWire.UnsignedTag, count);
                owner.Operand(BeamWire.UnsignedTag, remaining);
            }

            void TailCall(string module, string name, int remaining)
            {
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(module, name, 1));
                owner.Operand(BeamWire.UnsignedTag, remaining);
            }
        }

        private void EmitProtectedWxClass(
            int token,
            int sourceTag,
            int source,
            int resultSlot,
            Atom expected,
            Expr.Call call,
            ref BeamSourceLocation previous
        )
        {
            int invoke = Label();
            int success = Label();
            int handler = Label();
            int done = Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.Op(ExactEqualTest, LabelTag, invoke);
            owner.Operand(sourceTag, source);
            owner.LiteralOperand(expected);
            owner.EmitConstant(Term.A("true"), 0);
            JumpTo(success);
            Mark(invoke);
            owner.MoveRegister(
                sourceTag,
                source,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Term.A("parent_class"), 2);
            owner.EmitConstant(expected, 0);
            owner.EmitCallLine(call, previous);
            previous = CallLocation(call, previous);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            Mark(success);
            owner.Op(TryEnd, YRegisterTag, token);
            if (resultSlot >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    resultSlot
                );
            }

            JumpTo(done);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.EmitConstant(Term.A("false"), Math.Max(0, resultSlot), resultSlot < 0 ? XRegisterTag : YRegisterTag);
            Mark(done);
        }

        private static (string Object, string Type)? ReadWxClassUnionObject(Pattern pattern) =>
            pattern is AliasPattern alias
            && (alias.Left as Pattern.Variable ?? alias.Right as Pattern.Variable) is { } binding
            && (alias.Left is Pattern.Variable ? alias.Right : alias.Left) is Pattern.Tuple
            {
                Items: [Pattern.Literal { Value: Atom { Name: "wx_ref" } },
                Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable type,
                Pattern.Variable { Name: VariableScopeNames.Wildcard }]
            }
                ? (binding.Name, type.Name)
                : null;

        private static (Atom Class, Expr.Call Call)? ReadWxClassTest(Expr expression, string type) =>
            expression is Expr.Binary
            {
                Operator: ErlangOperators.OrElse,
                Left: Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual,
                    Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom expected }
                },
                Right: Expr.Call
                {
                    DynamicRemote: true, Arguments: [Expr.Variable dispatched,
                    Expr.Literal { Value: Atom { Name: "parent_class" } },
                    Expr.List { Items: [Expr.Literal { Value: Atom passed }], Tail: null }]
                } call
            }
            && tested.Name == type && dispatched.Name == type && expected.Equals(passed)
                ? (expected, call)
                : null;

        private static (string Result, Atom Class, Expr.Call Call)? ReadProtectedWxClassTest(Expr expression, string type) =>
            expression is Expr.Match
            {
                Pattern: Pattern.Variable result, Value: Expr.Try
                {
                    Body: var body, After: null, Clauses: [], Catches: [
                        {
                            Guard: null, Patterns:
                    [Pattern.Tuple
                    {
                        Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard },
                        Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                    }],
                            Body: Expr.Literal { Value: Atom { Name: "false" } }
                        }]
                }
            }
            && ReadWxClassTest(body, type) is { } check ? (result.Name, check.Class, check.Call) : null;
    }
}
