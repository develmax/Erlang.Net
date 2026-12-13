using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DecodedOption(
            Atom? Key,
            Expr.Case Choice,
            Expr.Call Read,
            Expr.Call? Transform,
            Atom? Method,
            Atom Record,
            int Arity,
            Expr.Call Finish,
            Atom Success,
            (Atom Outer, Atom Inner)? Rejection,
            Atom Exit,
            TupleTerm ExitValue
        );

        private sealed record OptionDecoder(
            Atom Skip,
            Expr.Call Recur,
            DecodedOption Fixed,
            DecodedOption Dynamic,
            DecodedOption Default
        );

        private OptionDecoder? ReadOptionDecoder(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom skip }, var ignored] }],
                        Tail: Erlang.Pattern.Variable remaining
                    }, Erlang.Pattern.Variable version, Erlang.Pattern.Variable input],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                }, var fixedRow, var dynamicRow, var fallback]
                || !IsWildcard(ignored) || !DistinctBindings(remaining, version, input)
                || !MatchesVariables(
                    recur.Arguments,
                    remaining,
                    version,
                    input
                )
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, function.Arity))
                || ReadDecodedOption(fixedRow) is not { Key: not null, Transform: not null, Method: null } plain
                || ReadDecodedOption(dynamicRow) is not { Key: not null, Method: not null } custom || skip.Equals(custom.Key)
                || ReadDecodedOption(fallback) is not { Key: null, Transform: null, Arity: > 2 } standard)
            {
                return null;
            }

            return new(
                skip,
                recur,
                plain,
                custom,
                standard
            );
        }

        private DecodedOption? ReadDecodedOption(Clause row)
        {
            if (row is not
                {
                    Patterns: [var selector, Erlang.Pattern.Variable version, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { Function: AutoImportNames.BinaryToTerm } read },
                        Clauses: [
                        { Patterns: [Erlang.Pattern.Variable decoded] } first,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom exit }, Erlang.Pattern.Variable reason]
                            }], Body: var failure
                        }]
                    } decision
                }
                || !IsUnaryEntryTest(read, AutoImportNames.BinaryToTerm, input)
                || !TryFoldSourceConstant(failure, out var value) || value is not TupleTerm { Items.Count: 2 } error)
            {
                return null;
            }

            var parameters = new List<Erlang.Pattern.Variable> { version, input };
            Atom? key = null;
            Atom? method = null;
            Expr.Call? converter = null;
            Erlang.Pattern.Variable? alias = null;
            (Atom Outer, Atom Inner)? invalid = null;
            Clause accepted = first;
            if (selector is Erlang.Pattern.List { Items: [AliasPattern pattern], Tail: Erlang.Pattern.Variable tail }
                && (pattern.Left as Erlang.Pattern.Variable ?? pattern.Right as Erlang.Pattern.Variable) is { } binding
                && IsUnaryEntryTest(first.Guard, AutoImportNames.IsTuple, decoded)
                && first.Body is Expr.Case
                {
                    Value: Expr.Call transform,
                    Clauses: [var ok, { Guard: null, Patterns: [var rest], Body: var reject }]
                }
                && IsWildcard(rest) && ReadNestedTagResult(reject, decoded) is { } bad)
            {
                parameters.AddRange([binding, tail]);
                alias = binding;
                invalid = bad;
                converter = transform;
                accepted = ok;
                var head = pattern.Left is Erlang.Pattern.Variable ? pattern.Right : pattern.Left;
                if (head is Erlang.Pattern.Literal { Value: Atom option } && row.Guard is null
                    && TryResolveOrdinaryCallTarget(transform, out _) && MatchesVariables(transform.Arguments, decoded, version))
                {
                    key = option;
                }
                else if (head is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable module] }
                    && IsUnaryEntryTest(row.Guard, AutoImportNames.IsAtom, module)
                    && IsExpandedApply(transform) && transform.Arguments is [Expr.Variable receiver,
                        Expr.Literal { Value: Atom name }, Expr.List { Tail: null, Items: var arguments }]
                    && receiver.Name == module.Name && MatchesVariables(arguments, decoded, version))
                {
                    parameters.Add(module);
                    method = name;
                    key = tag;
                }
                else
                {
                    return null;
                }
            }
            else if (selector is Erlang.Pattern.Variable ignored && row.Guard is null)
            {
                parameters.Add(ignored);
            }
            else
            {
                return null;
            }

            if (accepted is not
                {
                    Guard: { } condition, Patterns: [Erlang.Pattern.Variable record],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom success }, Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable data, var argument, Expr.Variable versionArgument]
                        } call]
                    }
                }
                || !DistinctBindings([.. parameters, reason]) || !DistinctBindings([.. parameters, decoded])
                || converter is not null && !DistinctBindings([.. parameters, decoded, record])
                || owner.ReadRecordTest(condition) is not (Expr.Variable checkedValue, var recordTag, int arity)
                || checkedValue.Name != record.Name || data.Name != record.Name || versionArgument.Name != version.Name
                || !entries.ContainsKey((call.Function, 3))
                || !(alias is null ? argument is Expr.Literal { Value: Atom }
                    : argument is Expr.Variable forwarded && forwarded.Name == alias.Name))
            {
                return null;
            }

            return new(
                key,
                decision,
                read,
                converter,
                method,
                recordTag,
                arity,
                call,
                success,
                invalid,
                exit,
                error
            );
        }

        private bool TryEmitDecodedOptions(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 2)
            {
                return TryEmitPrivateRecordProjection(function, failure);
            }

            if (function.Arity != 3 || ReadOptionDecoder(function) is not { } decoder)
            {
                return function.Arity == 3 && TryEmitNestedCarrier(function, failure);
            }

            int again = Label();
            int custom = Label();
            int customEnd = Label();
            int customBad = Label();
            int customExit = Label();
            int plain = Label();
            int plainEnd = Label();
            int plainBad = Label();
            int plainExit = Label();
            int normal = Label();
            int normalEnd = Label();
            int tagged = Label();
            int caught = Label();
            int customFailure = Label();
            int plainFailure = Label();
            int normalFailure = Label();
            EmitProjectList(
                0,
                3,
                0,
                normal
            );
            EmitProjectionTest(IsTuple, 3, plain);
            owner.Op(TestArity, LabelTag, normal);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(3, 0, 4);
            EmitLiteralBranches(
                4,
                normal,
                (decoder.Skip, again),
                (decoder.Dynamic.Key!, custom)
            );
            Mark(again);
            EmitPreparedTail(decoder.Recur, location);
            Mark(custom);
            owner.EmitTuplePart(3, 1, 0);
            EmitProjectionTest(IsAtom, 0, normal);
            EmitTransform(
                decoder.Dynamic,
                customEnd,
                customBad,
                customExit,
                customFailure
            );

            Mark(plain);
            owner.EmitAtomTest(3, decoder.Fixed.Key!.Name, normal);
            EmitTransform(
                decoder.Fixed,
                plainEnd,
                plainBad,
                plainExit,
                plainFailure
            );

            Mark(normal);
            var plan = decoder.Default;
            var at = EmitRead(plan, normalEnd);
            owner.EmitTupleArityDispatch(normalFailure, [(2, caught), (plan.Arity, tagged)]);
            Mark(tagged);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Record.Name, normalFailure);
            EmitSuccess(plan, at);
            Mark(caught);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Exit.Name, normalFailure);
            owner.EmitConstant(plan.ExitValue, 0);
            owner.EmitFrameReturn(2);

            Mark(customFailure);
            owner.EmitLine(CaseSourceLocation(decoder.Dynamic.Choice) ?? CallLocation(decoder.Dynamic.Read, location));
            owner.Op(CaseEnd, YRegisterTag, 3);
            Mark(plainFailure);
            owner.EmitLine(CaseSourceLocation(decoder.Fixed.Choice) ?? CallLocation(decoder.Fixed.Read, location));
            owner.Op(CaseEnd, YRegisterTag, 1);
            EmitBooleanCaseFailure(normalFailure, CaseSourceLocation(plan.Choice));

            return true;

            BeamSourceLocation EmitRead(DecodedOption branch, int end)
            {
                int slot = branch.Method is null ? 1 : 3;
                EmitFrameAllocation(slot == 1 ? 3 : 4, slot + 1);
                if (slot == 3)
                {
                    SaveOutgoingX(0, 0);
                    SaveOutgoingX(3, 1);
                }

                SaveOutgoingX(1, slot - 1);
                owner.Op(CatchEnter, YRegisterTag, slot);
                owner.Operand(LabelTag, end);
                owner.MoveToX0(XRegisterTag, 2);
                var point = EmitBranchCall(branch.Read, location);
                Mark(end);
                owner.Op(CatchEnd, YRegisterTag, slot);

                return point;
            }

            void EmitSuccess(DecodedOption branch, BeamSourceLocation previous)
            {
                if (branch.Method is not null)
                {
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(2, 2);
                    EmitRangeTrim(4, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 2);
                    owner.EmitConstant(branch.Key ?? ((Expr.Literal)branch.Finish.Arguments[1]).Value, 1);
                    EmitRangeTrim(2, 0);
                }

                EmitBranchCall(branch.Finish, previous);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(branch.Success, 0);
                owner.EmitFrameReturn(0);
            }

            void EmitTransform(
                DecodedOption branch,
                int end,
                int bad,
                int exit,
                int failed
            )
            {
                int slot = branch.Method is null ? 1 : 3;
                var previous = EmitRead(branch, end);
                SaveOutgoingX(0, slot);
                owner.Op(IsTuple, LabelTag, exit);
                owner.Operand(YRegisterTag, slot);
                var transform = branch.Transform!;
                if (branch.Method is null)
                {
                    ReloadOutgoingY(0, 1);
                    ReloadOutgoingY(1, 0);
                    previous = EmitBranchCall(transform, previous);
                }
                else
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(2, 1);
                    owner.EmitConstant(branch.Method, 3);
                    EmitFrameInitialization(0, 1);
                    ReloadOutgoingY(3, 0);
                    owner.EmitCallLine(transform, previous);
                    owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
                    previous = CallLocation(transform, previous);
                }

                EmitDetailRecordTest(
                    0,
                    branch.Arity,
                    branch.Record,
                    bad
                );
                EmitSuccess(branch, previous);

                Mark(bad);
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(branch.Rejection!.Value.Inner);
                owner.Operand(YRegisterTag, slot);
                EmitWrappingPair(branch.Rejection.Value.Outer, 0);
                owner.EmitFrameReturn(slot + 1);
                Mark(exit);
                owner.EmitRecordTest(
                    failed,
                    YRegisterTag,
                    slot,
                    branch.Exit,
                    2
                );
                owner.EmitConstant(branch.ExitValue, 0);
                owner.EmitFrameReturn(slot + 1);
            }
        }

        private sealed record NestedCarrier(
            Atom Tag,
            int Arity,
            int Field,
            Expr.Match Binding,
            Atom NestedTag,
            int NestedArity,
            int NestedField,
            Atom Marker,
            Expr.Call Transform
        );

        private static (Atom Tag, int Field, Erlang.Pattern.Variable Variable)? ReadSingleFieldPattern(IReadOnlyList<Pattern> items)
        {
            if (items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..])
            {
                return null;
            }

            var fields = Enumerable.Range(1, items.Count - 1).Where(index => !IsWildcard(items[index])).ToArray();

            return fields is [int field] && items[field] is Erlang.Pattern.Variable variable ? (tag, field, variable) : null;
        }

        private NestedCarrier? ReadNestedCarrier(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable option, Erlang.Pattern.Variable version],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Tuple record, Value: Expr.Variable source } binding, Expr.Case
                        {
                            Value: Expr.Variable selector,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable changed, Value: Expr.Tuple
                                        {
                                            Items: [Expr.Literal result, Expr.Call
                                            {
                                                Module: null, DynamicRemote: false,
                                                Arguments: [Expr.Variable argument, var nil, Expr.Variable config, Expr.Variable revision]
                                            } call]
                                        }
                                    },
                                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable old, Fields: [{ Index: var index, Value: Expr.Variable value }]
                                        } inner
                                    },
                                            Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable original, Fields: [{ Index: var position, Value: Expr.Variable next }]
                                    } outer]
                                }
                            },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Variable retained }]
                        }]
                    }
                }]
                || !IsWildcard(ignored) || !ReadEventState(alias, out var root, out var fields)
                || ReadSingleFieldPattern(fields) is not { } first || ReadSingleFieldPattern(record.Items) is not { } second
                || !DistinctBindings(
                    root,
                    option,
                    version,
                    first.Variable,
                    second.Variable,
                    payload,
                    changed,
                    updated
                )
                || first.Tag.Name != outer.Name || first.Field != position || fields.Count != outer.Arity
                || second.Tag.Name != inner.Name || second.Field != index || record.Items.Count != inner.Arity
                || source.Name != first.Variable.Name || old.Name != first.Variable.Name
                || selector.Name != second.Variable.Name || !key.Equals(result.Value) || argument.Name != payload.Name
                || !IsNilExpression(nil) || config.Name != option.Name || revision.Name != version.Name
                || value.Name != changed.Name || next.Name != updated.Name
                || original.Name != root.Name || retained.Name != root.Name || !entries.ContainsKey((call.Function, 4)))
            {
                return null;
            }

            return new(
                first.Tag,
                fields.Count,
                first.Field,
                binding,
                second.Tag,
                record.Items.Count,
                second.Field,
                key,
                call
            );
        }

        private bool TryEmitPrivateRecordProjection(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable config, Erlang.Pattern.Variable data],
                    Guard: var guard, Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable options, Expr.Literal mode, Expr.Variable input]
                        } call,
                        Clauses: [var first, { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable returned }]
                    }
                }]
                || !IsUnaryEntryTest(guard, AutoImportNames.IsBinary, data)
                || !DistinctBindings(config, data, error) || options.Name != config.Name || input.Name != data.Name
                || error.Name != returned.Name || ReadProjectedStatus(first, config, data) is not { } plan
                || !ReturnsProjectedStatus(plan) || !entries.ContainsKey((call.Function, 3))
                || !localFunctions.TryGetValue((call.Function, 3), out var target) || owner.IsDeclaredNative((target.Name, 3))
                || ReadOptionDecoder(target) is not { } decoder)
            {
                return false;
            }

            foreach (var branch in new[] { decoder.Fixed, decoder.Dynamic, decoder.Default })
            {
                if (!branch.Success.Equals(plan.Success) || branch.ExitValue.Items[0].Equals(plan.Success)
                    || branch.Rejection is { } rejected && rejected.Outer.Equals(plan.Success)
                    || !localFunctions.TryGetValue((branch.Finish.Function, 3), out var finish)
                    || owner.IsDeclaredNative((finish.Name, 3)) || ReadNestedCarrier(finish) is not { } updated
                    || updated.Arity != plan.First.Arity || updated.Tag.Name != plan.First.Name)
                {
                    return false;
                }
            }

            int other = Label();
            int bad = Label();
            EmitProjectionTest(IsBinary, 1, failure);
            EmitFrameAllocation(2, 0);
            owner.EmitOrderedTailMoves([(2, 1)], [(1, mode.Value)]);
            EmitBranchCall(call, location);
            EmitDetailRecordTest(
                0,
                2,
                plan.Success,
                other,
                TupleTypeBits
            );
            EmitProjectedValue(
                plan,
                bad,
                true,
                proven: true
            );
            owner.EmitFrameReturn(0);
            Mark(other);
            owner.EmitFrameReturn(0);
            EmitProjectionFailure(plan, bad);

            return true;
        }

        private void EmitTypedCarrierUpdate(
            int arity,
            int slot,
            int field,
            int type,
            bool copy
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(copy ? "copy" : "reuse"));
            owner.Operand(BeamWire.UnsignedTag, arity);
            owner.EmitTypedRegister(slot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, field + 1);
            owner.EmitTypedRegister(0, type);
        }

        private bool TryEmitNestedCarrier(FunctionDefinition function, int failure)
        {
            if (ReadNestedCarrier(function) is not { } plan)
            {
                return false;
            }

            bool proven = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
                ReadOptionDecoder(caller) is { } source
                && new[] { source.Fixed, source.Dynamic, source.Default }.Any(branch =>
                    ReferenceEquals(branch.Finish, call) && branch.Record.Equals(plan.Tag) && branch.Arity == plan.Arity)
            );
            int other = Label();
            int bad = Label();
            if (!proven)
            {
                EmitDetailRecordTest(
                    0,
                    plan.Arity,
                    plan.Tag,
                    failure
                );
            }

            owner.EmitTuplePart(0, plan.Field, 3);
            EmitDetailRecordTest(
                3,
                plan.NestedArity,
                plan.NestedTag,
                bad
            );
            owner.EmitTuplePart(3, plan.NestedField, 4);
            EmitDetailRecordTest(
                4,
                2,
                plan.Marker,
                other
            );
            EmitFrameAllocation(5, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(4, 1, 0);
            owner.EmitOrderedTailMoves([(3, 2), (2, 1)], [(1, Nil.Value)]);
            EmitBranchCall(plan.Transform, location);
            EmitOwnedRecordHeap(plan.Arity + 1 + plan.NestedArity + 1 + 3, 1);
            EmitWrappingPair(plan.Marker, 0);
            EmitTypedCarrierUpdate(
                plan.NestedArity,
                0,
                plan.NestedField,
                TupleTypeBits,
                true
            );
            EmitTypedCarrierUpdate(
                plan.Arity,
                1,
                plan.Field,
                TupleTypeBits,
                false
            );
            owner.EmitFrameReturn(2);
            Mark(other);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            owner.EmitLine(new(plan.Binding.PreprocessorFile ?? location.File, plan.Binding.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 3);

            return true;
        }
    }
}
