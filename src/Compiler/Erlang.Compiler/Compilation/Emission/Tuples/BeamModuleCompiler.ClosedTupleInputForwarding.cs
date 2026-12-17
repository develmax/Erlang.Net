using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_types:jts_records/4 keeps small sets of record alternatives.
        // tuple_to_list/1 only returns a proven cons for a single tuple type
        // whose lower bound on the arity is positive.
        private bool ConvertsNonemptyTuple(FunctionDefinition function)
        {
            const int tupleSetLimit = 12;
            var records = new HashSet<(int, Atom)>();
            bool general = false;
            if (!HasOnlyLocalCalls(function, 1, Check))
            {
                return false;
            }

            return general || records.Count == 1 || records.Count > tupleSetLimit;

            bool Check(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments is not [Expr.Variable argument])
                {
                    return false;
                }

                foreach (Clause row in caller.Clauses)
                {
                    if (!ContainsDirectUse(row.Body, call))
                    {
                        continue;
                    }

                    foreach (var pattern in row.Patterns)
                    {
                        if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var variable, out var shape)
                            || IsWildcard(variable) || variable.Name != argument.Name
                            || shape is not Pattern.Tuple { Items.Count: > 0 } tuple)
                        {
                            continue;
                        }

                        if (HasTupleTag(tuple, out var tag))
                        {
                            records.Add((tuple.Items.Count, tag));
                        }
                        else
                        {
                            general = true;
                        }

                        return true;
                    }

                    return false;
                }

                return false;
            }
        }

        private bool TryEmitTupleListOmission(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Pattern.List { Items: [Pattern.Variable head, Pattern.Variable skipped], Tail: Pattern.Variable rest },
                                Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.TupleToList, Arguments: [Expr.Variable source] } unpack
                            } match,
                            Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.ListToTuple, Arguments: [
                                Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable suffix }
                            ]
                            } pack
                        ]
                        }
                    }]
                || !DistinctBindings(input, head, rest) || !IsWildcard(skipped) && !DistinctBindings(
                    input,
                    head,
                    rest,
                    skipped
                )
                || source.Name != input.Name || first.Name != head.Name || suffix.Name != rest.Name
                || !owner.ResolvesErlangBif(unpack) || !owner.ResolvesErlangBif(pack))
            {
                return false;
            }

            bool cons = ConvertsNonemptyTuple(function);
            int failure = Label();
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(unpack with { Module = ErlangModuleNames.Module }, location);
            if (!cons)
            {
                EmitProjectionTest(IsNonemptyList, 0, failure);
            }

            EmitProductCellRead(0, 1, 2);
            EmitProjectionTest(IsNonemptyList, 2, failure);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            owner.Op(GetTail, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(pack with { Module = ErlangModuleNames.Module }, 0, at);

            Mark(failure);
            owner.EmitLine(match.SourceLine == 0 ? at : new BeamSourceLocation(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitClosedTupleInputForwarding(FunctionDefinition function)
        {
            if (TryEmitTupleListOmission(function) || TryEmitPrivateTupleChoice(function))
            {
                return true;
            }

            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Patterns: [Pattern.Variable input, Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] }],
                    Guard: Expr.Call
                    {
                        Function: AutoImportNames.IsTuple, DynamicRemote: false,
                        Arguments: [Expr.Variable tested]
                    } guard,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments:
                                [
                                    Expr.Call
                                {
                                    Function: AutoImportNames.TupleToList, DynamicRemote: false,
                                    Arguments: [Expr.Variable source]
                                } convert,
                                    Expr.Variable forwardedFirst,
                                    Expr.Variable forwardedSecond
                                ]
                    } target
                },
                {
                    Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Guard: null, Body: Expr.Call { Arguments: [Expr.Literal reason] } fallback
                }
                ]
                || !DistinctBindings(input, first, second) || input.Name != tested.Name || input.Name != source.Name
                || first.Name != forwardedFirst.Name || second.Name != forwardedSecond.Name
                || !owner.ResolvesErlangBif(guard) || !owner.ResolvesErlangBif(convert)
                || !entries.TryGetValue((target.Function, 3), out int entry)
                || ReadStackFreeThrow(fallback, requireCallerHandler: true) is not { } raised
                || !HasClosedPairInput(function))
            {
                return false;
            }

            int failure = Label();
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(arity: 2, size: 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitCallLine(convert, location);
            Call(ErlangModuleNames.Module, convert.Function, 1);
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTailLocal(entry, 3, 1);

            Mark(failure);
            owner.EmitConstant(reason.Value, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            owner.EmitCallLine(raised, location);
            EmitRegisterTailTarget(raised, raised.Arguments.Count);

            return true;
        }

        private bool TryEmitPrivateTupleChoice(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Tuple input, ..] parameters,
                        Body: Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }], Body: var result },
                            { Guard: null, Patterns: [var fallback], Body: Expr.Call { Arguments: [Expr.Tuple output, ..] } tail }
                    ]
                        }
                    }]
                || !IsWildcard(fallback) || !AttributeLiteral.TryNormalizeConstant(result, out Term answer)
                || !IndependentVariables(input.Items.Concat(parameters.Skip(1)))
                || !MatchesVariables(tail.Arguments.Skip(1).ToArray(), parameters.Skip(1).Cast<Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(tail, out string? module) || module == ErlangModuleNames.Module)
            {
                return false;
            }

            var fields = input.Items.Cast<Pattern.Variable>().ToArray();
            int index = Array.FindIndex(fields, field => !IsWildcard(field) && field.Name == selected.Name);
            if (index < 0 || output.Items.Count == 0 || ReadPrivateTupleFields(function, fields.Length, index) is not { } values)
            {
                return false;
            }

            var items = new List<Term?>();
            foreach (Expr item in output.Items)
            {
                if (item is Expr.Variable variable)
                {
                    int source = Array.FindIndex(fields, field => !IsWildcard(field) && field.Name == variable.Name);
                    if (source < 0 || source != index && values[source] is null)
                    {
                        return false;
                    }

                    items.Add(values[source]);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term literal))
                {
                    items.Add(literal);
                }
                else
                {
                    return false;
                }
            }

            if (!items.Contains(null))
            {
                return false;
            }

            // The discriminator is the only nonconstant field still live at the choice.
            int other = Label();
            owner.EmitTuplePart(0, index, 0);
            owner.EmitAtomTest(
                0,
                key.Name,
                other,
                AtomTypeBits
            );
            owner.EmitConstant(answer, 0);
            owner.instructions.WriteByte(Return);

            Mark(other);
            owner.Op(TestHeap, BeamWire.UnsignedTag, items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.EmitTupleHeader(XRegisterTag, items.Count, 0);
            foreach (var value in items)
            {
                if (value is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(value);
                }
            }

            EmitPreparedTail(tail with { Module = module }, location);

            return true;
        }

        private Term?[]? ReadPrivateTupleFields(FunctionDefinition target, int arity, int selected)
        {
            Term?[]? common = null;
            foreach (var caller in localFunctions.Values)
            {
                foreach (Clause row in caller.Clauses)
                {
                    // Only track direct uses after a dominating definition. A closure
                    // can shadow a variable, and an escaped callee admits unknown inputs.
                    var expressions = LocalFunctionEntries.ClauseExpressions([row]).SelectMany(LocalFunctionEntries.Walk).ToArray();
                    if (expressions.OfType<Expr.FunctionReference>().Any(reference =>
                        reference.Name == target.Name && reference.Arity == target.Arity))
                    {
                        return null;
                    }

                    var calls = expressions.OfType<Expr.Call>().Where(call => !call.DynamicRemote && call.Module is null
                        && call.Function == target.Name && call.Arguments.Count == target.Arity).ToArray();
                    if (calls.Length == 0)
                    {
                        continue;
                    }

                    if (row.Body is not Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Tuple tuple }, ..]
                        } sequence
                        || IsWildcard(binding) || tuple.Items.Count != arity
                        || tuple.Items[selected] is not Expr.Variable discriminator
                        || row.Guard is not Expr.Call
                        {
                            Function: AutoImportNames.IsAtom,
                            Arguments: [Expr.Variable checkedValue]
                        } test
                        || checkedValue.Name != discriminator.Name || test.DynamicRemote || !owner.ResolvesErlangBif(test)
                        || expressions.Any(item => item is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension)
                        || calls.Any(call => call.Arguments[0] is not Expr.Variable actual || actual.Name != binding.Name
                            || !sequence.Items.Skip(1).SelectMany(LocalFunctionEntries.Walk).Any(item => ReferenceEquals(item, call))))
                    {
                        return null;
                    }

                    var values = new Term?[arity];
                    for (int index = 0; index < arity; index++)
                    {
                        if (index != selected && AttributeLiteral.TryNormalizeConstant(tuple.Items[index], out Term value)
                            && (common is null || value.Equals(common[index])))
                        {
                            values[index] = value;
                        }
                    }

                    common = values;
                }
            }

            return common;
        }

        private bool HasClosedPairInput(FunctionDefinition function, Func<Expr, bool>? acceptsPair = null)
        {
            var signature = (function.Name, function.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature))
            {
                return false;
            }

            // Every statically accessible entrance to the private function
            // must supply a two-tuple. Never drop a check for a fun reference.
            bool found = false;
            foreach (var expression in localFunctions.Values.SelectMany(definition => LocalFunctionEntries.ClauseExpressions(definition.Clauses))
                .SelectMany(LocalFunctionEntries.Walk))
            {
                if (expression is Expr.FunctionReference reference && reference.Name == signature.Name && reference.Arity == signature.Arity)
                {
                    return false;
                }

                if (expression is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } call
                    || call.Function != signature.Name)
                {
                    continue;
                }

                if (call.Arguments[1] is not (Expr.Tuple { Items.Count: 2 } or Expr.Literal { Value: TupleTerm { Items.Count: 2 } })
                    || acceptsPair is not null && !acceptsPair(call.Arguments[1]))
                {
                    return false;
                }

                found = true;
            }

            return found;
        }
    }
}
