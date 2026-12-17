using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCarrierLists(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity == 3 && TryEmitForwardedOptionMap(function)
                || function.Arity == 4 && TryEmitCarrierAccumulator(function, failure);
        }

        private bool HasForwardedOptionDomain(FunctionDefinition target, int argument, Atom tupleKey)
        {
            var seen = new HashSet<(string Name, int Arity, int Index)>();
            bool atom = false;
            bool pair = false;

            return Prove(target, argument) && atom && pair;

            bool Prove(FunctionDefinition function, int position)
            {
                if (!seen.Add((function.Name, function.Arity, position)))
                {
                    return true;
                }

                return !owner.IsDeclaredNative((function.Name, function.Arity))
                    && HasOnlyLocalCalls(
                        function,
                        function.Arity,
                        (caller, site) =>
                    {
                        if (position == 1 && ReadOptionDecoder(caller) is { } decoder)
                        {
                            if (ReferenceEquals(decoder.Dynamic.Finish, site))
                            {
                                pair = true;

                                return tupleKey.Equals(decoder.Dynamic.Key);
                            }

                            if (ReferenceEquals(decoder.Fixed.Finish, site) || ReferenceEquals(decoder.Default.Finish, site))
                            {
                                atom = true;

                                return true;
                            }
                        }

                        if (site.Arguments[position] is Expr.Literal { Value: Atom })
                        {
                            atom = true;

                            return true;
                        }

                        if (site.Arguments[position] is not Expr.Variable value || value.Name == VariableScopeNames.Wildcard)
                        {
                            return false;
                        }

                        bool found = false;
                        foreach (var clause in caller.Clauses)
                        {
                            var expressions = LocalFunctionEntries.ClauseExpressions([clause]).SelectMany(LocalFunctionEntries.Walk).ToArray();
                            if (!expressions.Any(expression => ReferenceEquals(site, expression)))
                            {
                                continue;
                            }

                            int parameter = clause.Patterns.ToList().FindIndex(
                                pattern => pattern is Erlang.Pattern.Variable item && item.Name == value.Name);
                            if (parameter < 0 || expressions.Any(expression =>
                                expression is Expr.Fun or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension)
                                || !Prove(caller, parameter))
                            {
                                return false;
                            }

                            found = true;
                        }

                        return found;
                    }
                    );
            }
        }

        private bool TryEmitForwardedOptionMap(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable version],
                    Guard: var listCheck, Body: Expr.Call { Module: null, DynamicRemote: false } map
                },
                {
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Variable module]
                    }, Erlang.Pattern.Variable config],
                    Guard: var sourceGuard, Body: Expr.Call { Module: null, DynamicRemote: false } customMap
                },
                {
                    Patterns: [Erlang.Pattern.Variable tuple, Erlang.Pattern.Literal { Value: Atom second }, Erlang.Pattern.Variable revision],
                    Guard: var tupleCheck, Body: Expr.Call transform
                },
                {
                    Patterns: [Erlang.Pattern.Variable argument, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom last }, Erlang.Pattern.Variable receiver]
                    }, Erlang.Pattern.Variable option],
                    Guard: var argumentGuard, Body: Expr.Call
                    {
                        Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method },
                            Expr.List { Tail: null, Items: var args }]
                    } invoke
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, _, _], Body: Expr.Variable unchanged } fallback]
                || !DistinctBindings(list, version) || !DistinctBindings(source, module, config)
                || !DistinctBindings(tuple, revision) || !DistinctBindings(argument, receiver, option)
                || !HasUnconditionalParameters(fallback) || IsWildcard(input) || unchanged.Name != input.Name
                || !first.Equals(last) || !key.Equals(second)
                || !IsUnaryEntryTest(listCheck, AutoImportNames.IsList, list)
                || !IsUnaryEntryTest(sourceGuard, AutoImportNames.IsList, source)
                || !IsUnaryEntryTest(tupleCheck, AutoImportNames.IsTuple, tuple)
                || !IsUnaryEntryTest(argumentGuard, AutoImportNames.IsTuple, argument)
                || !MatchesVariables(map.Arguments, list, version) || !MatchesVariables(
                    customMap.Arguments,
                    source,
                    config,
                    module
                )
                || !MatchesVariables(transform.Arguments, tuple, revision) || !TryResolveOrdinaryCallTarget(transform, out _)
                || !IsExpandedApply(invoke) || target.Name != receiver.Name || !MatchesVariables(args, argument, option)
                || !entries.ContainsKey((map.Function, 2)) || !entries.ContainsKey((customMap.Function, 3))
                || !HasForwardedOptionDomain(function, 1, first))
            {
                return false;
            }

            int customTuple = Label();
            int atom = Label();
            int plainTuple = Label();
            int done = Label();
            owner.Op(IsTuple, LabelTag, atom);
            owner.EmitTypedRegister(1, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(1, 1, 1);
            EmitProjectionTest(IsList, 0, customTuple);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(customMap, location);
            Mark(customTuple);
            EmitProjectionTest(IsTuple, 0, done);
            EmitFrameAllocation(3, 0);
            owner.EmitConstant(method, 3);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitCallLine(invoke, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 0);

            Mark(atom);
            owner.EmitAtomTest(
                1,
                key.Name,
                done,
                AtomTypeBits
            );
            EmitProjectionTest(IsList, 0, plainTuple);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitPreparedTail(map, location);
            Mark(plainTuple);
            EmitProjectionTest(IsTuple, 0, done);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitPreparedTail(transform, location);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record CarrierStep(
            Expr.Call? Read,
            Expr.Call Convert,
            Expr.Call Recur,
            Expr.RecordUpdate? Update,
            Atom? Key,
            Atom? Record,
            int RecordArity,
            int Field
        );

        private CarrierStep? ReadCarrierStep(
            Clause row,
            bool pair,
            bool carrier,
            bool mapping,
            string function
        )
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable config, Erlang.Pattern.Variable version],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable next, Expr.List { Items: [var output], Tail: Expr.Variable tail }, Expr.Variable option,
                            Expr.Variable revision]
                        } recur]
                    } body
                }
                || recur.Function != function || next.Name != rest.Name || tail.Name != acc.Name
                || option.Name != config.Name || revision.Name != version.Name)
            {
                return null;
            }

            var names = new List<Erlang.Pattern.Variable> { rest, acc, config, version };
            Atom? key = null;
            Atom? record = null;
            Expr.RecordUpdate? update = null;
            Erlang.Pattern.Variable input;
            Expr.Variable result;
            int field = 0;
            int arity = 0;
            if (carrier && head is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, AliasPattern alias] }
                && ReadEventState(alias, out var ownerName, out var fields)
                && ReadSingleFieldPattern(fields) is { } member
                && body.Items.Count >= 2
                && body.Items[^2] is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable updated,
                    Value: Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Index: var position, Value: Expr.Variable newValue }] } change
                }
                && source.Name == ownerName.Name && change.Name == member.Tag.Name && change.Arity == fields.Count
                && member.Field == position && output is Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable kept] }
                && tag.Equals(marker.Value) && kept.Name == updated.Name)
            {
                names.AddRange([ownerName, updated]);
                key = tag;
                record = member.Tag;
                update = change;
                field = position;
                arity = fields.Count;
                input = member.Variable;
                result = newValue;
            }
            else if (!carrier && pair && head is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable label, Erlang.Pattern.Variable payload] }
                && output is Expr.Tuple { Items: [Expr.Variable copied, Expr.Variable value] } && copied.Name == label.Name)
            {
                names.Add(label);
                input = payload;
                result = value;
            }
            else if (!carrier && !pair && head is Erlang.Pattern.Variable variable && output is Expr.Variable direct)
            {
                input = variable;
                result = direct;
            }
            else
            {
                return null;
            }

            names.Add(input);
            Expr.Call? read = null;
            Erlang.Pattern.Variable argument = input;
            if (mapping)
            {
                if (row.Guard is not null)
                {
                    return null;
                }
            }
            else
            {
                if (!IsUnaryEntryTest(row.Guard, AutoImportNames.IsBinary, input)
                    || body.Items[0] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable decoded, Value: Expr.Call { Function: AutoImportNames.BinaryToTerm } binary
                    }
                    || !IsUnaryEntryTest(binary, AutoImportNames.BinaryToTerm, input))
                {
                    return null;
                }

                read = binary;
                argument = decoded;
                names.Add(decoded);
            }

            if (body.Items.Count != 2 + (mapping ? 0 : 1) + (carrier ? 1 : 0)
                || body.Items[mapping ? 0 : 1] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable returned,
                    Value: Expr.Call { Module: null, DynamicRemote: false } convert
                }
                || !DistinctBindings([.. names, returned]) || result.Name != returned.Name
                || !MatchesVariables(
                    convert.Arguments,
                    argument,
                    config,
                    version
                )
                || !entries.ContainsKey((convert.Function, 3)) || mapping
                    && (!localFunctions.TryGetValue((convert.Function, 3), out var helper)
                        || !helper.IsRecursiveListMapper || !helper.HasProperListResult
                        || owner.IsDeclaredNative((convert.Function, 3))))
            {
                return null;
            }

            return new(
                read,
                convert,
                recur,
                update,
                key,
                record,
                arity,
                field
            );
        }

        private bool TryEmitCarrierAccumulator(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable result, _, _], Body: Expr.Call finish
                } empty,
                var directRow, var pairedRow, var encodedRow, var mappedRow,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable current], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable config, Erlang.Pattern.Variable version],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable next, Expr.List
                        {
                            Items: [Expr.Variable item], Tail: Expr.Variable previous
                        }, Expr.Variable option, Expr.Variable revision]
                    } keep
                }]
                || ReadClosedListPattern(nil) is not Nil || !HasUnconditionalParameters(empty with { Patterns = empty.Patterns.Skip(1).ToArray() })
                || IsWildcard(result) || !MatchesVariables(finish.Arguments, result) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !DistinctBindings(
                    current,
                    tail,
                    acc,
                    config,
                    version
                ) || keep.Function != function.Name
                || next.Name != tail.Name || item.Name != current.Name || previous.Name != acc.Name
                || option.Name != config.Name || revision.Name != version.Name
                || !entries.TryGetValue((function.Name, function.Arity), out int recurse)
                || ReadCarrierStep(
                    directRow,
                    false,
                    false,
                    false,
                    function.Name
                ) is not { } direct
                || ReadCarrierStep(
                    pairedRow,
                    true,
                    false,
                    false,
                    function.Name
                ) is not { } pair
                || ReadCarrierStep(
                    encodedRow,
                    true,
                    true,
                    false,
                    function.Name
                ) is not { } binary
                || ReadCarrierStep(
                    mappedRow,
                    true,
                    true,
                    true,
                    function.Name
                ) is not { } list
                || !Equals(binary.Key, list.Key) || !Equals(binary.Record, list.Record)
                || binary.RecordArity != list.RecordArity || binary.Field != list.Field)
            {
                return false;
            }

            int tagged = Label();
            int nested = Label();
            int sequence = Label();
            int unchanged = Label();
            int done = Label();
            EmitProjectList(
                0,
                4,
                0,
                done
            );
            EmitProjectionTest(IsBinary, 4, tagged);
            EmitStep(direct, 4, null);
            Mark(tagged);
            owner.EmitTupleCheck(4, 2, unchanged);
            owner.EmitTuplePart(4, 0, 5);
            owner.EmitTuplePart(4, 1, 6);
            EmitProjectionTest(IsBinary, 6, nested);
            EmitStep(pair, 6, 5);
            Mark(nested);
            owner.EmitAtomTest(5, binary.Key!.Name, unchanged);
            EmitDetailRecordTest(
                6,
                binary.RecordArity,
                binary.Record!,
                unchanged
            );
            owner.EmitTuplePart(6, binary.Field, 4);
            EmitProjectionTest(IsBinary, 4, sequence);
            EmitStep(binary, 4, 6);
            Mark(sequence);
            EmitStep(list, 4, 6);
            Mark(unchanged);
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 1, 1);
            EmitPreparedTail(keep, location);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(finish, location);

            return true;

            void EmitStep(CarrierStep step, int source, int? saved)
            {
                int offset = saved.HasValue ? 1 : 0;
                int slots = function.Arity + offset;
                EmitFrameAllocation(Math.Max(source, saved ?? 0) + 1, slots);
                if (saved is int extra)
                {
                    SaveOutgoingX(extra, 0);
                }

                SaveOutgoingX(0, offset);
                for (int index = function.Arity - 1; index > 0; index--)
                {
                    SaveOutgoingX(index, slots - index);
                }

                var at = location;
                if (step.Read is { } read)
                {
                    owner.MoveToX0(XRegisterTag, source);
                    at = EmitBranchCall(read, at);
                    ReloadOutgoingY(offset + 1, 2);
                    ReloadOutgoingY(offset + 2, 1);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                    owner.MoveToX0(XRegisterTag, source);
                }

                EmitBranchCall(step.Convert, at);
                int words = ConsHeapWords + (saved.HasValue ? 3 : 0) + (step.Update is null ? 0 : step.RecordArity + 1);
                EmitOwnedRecordHeap(words, 1);
                if (step.Update is not null)
                {
                    if (step.Read is null)
                    {
                        EmitTypedCarrierUpdate(
                            step.RecordArity,
                            0,
                            step.Field,
                            ProperListTypeBits,
                            false
                        );
                    }
                    else
                    {
                        EmitOwnedRecordUpdate(
                            step.RecordArity,
                            YRegisterTag,
                            0,
                            0,
                            [(step.Field, XRegisterTag, 0, null)]
                        );
                    }

                    EmitWrappingPair(step.Key!, 0);
                }
                else if (saved.HasValue)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                }

                owner.instructions.WriteByte(PutList);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, slots - 1);
                owner.Operand(XRegisterTag, 1);
                ReloadOutgoingY(offset + 1, 3);
                ReloadOutgoingY(offset + 2, 2);
                ReloadOutgoingY(offset, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, recurse), function.Arity, slots);
            }
        }
    }
}
