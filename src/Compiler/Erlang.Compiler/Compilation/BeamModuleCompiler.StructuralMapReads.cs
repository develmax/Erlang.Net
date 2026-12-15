using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasStructuralMapArgument(FunctionDefinition function, int argument) =>
            owner.HasMapEntryFact((function.Name, function.Arity), argument)
            || ProvesStructuralValue(function, argument, new MapShape());

        // A map alias in a successful head pattern is stronger than a
        // bare parameter. Propagate it only across closed, unshadowed calls.
        private bool HasMatchedMapInput(FunctionDefinition target, int column) =>
            HasStructuralMapArgument(target, column)
            || HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, call) =>
                call.Arguments[column] is Expr.Variable input
                && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                    && row.Patterns.Any(pattern => BindsMap(pattern, input.Name)))
            );

        private static bool BindsMap(Pattern pattern, string name)
        {
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape))
            {
                if (binding.Name == name && shape is MapPattern)
                {
                    return true;
                }

                pattern = shape;
            }

            return pattern switch
            {
                MapPattern map => map.Fields.Any(field => BindsMap(field.Value, name)),
                Pattern.Tuple tuple => tuple.Items.Any(item => BindsMap(item, name)),
                _ => false
            };
        }

        // A chain of tuple constructors with the dynamic value in the
        // final position needs just one heap check and one result register.
        private static List<Term[]>? ReadTupleSpine(Expr result, string input)
        {
            var frames = new List<Term[]>();
            while (true)
            {
                if (result is Expr.RecordConstruction record)
                {
                    result = RecordExpressions.Create(record);
                }

                if (result is not Expr.Tuple { Items: [.., var tail] } tuple)
                {
                    return frames.Count != 0 && result is Expr.Variable last && last.Name == input ? frames : null;
                }

                if (ReadConstantArguments(tuple.Items.SkipLast(1)) is not { } constants)
                {
                    return null;
                }

                frames.Add(constants);
                result = tail;
            }
        }

        private void EmitTupleSpine(
            List<Term[]> frames,
            int input,
            int live,
            int frame
        )
        {
            EmitOwnedRecordHeap(frames.Sum(row => row.Length + 2), live);
            for (int index = frames.Count - 1; index >= 0; index--)
            {
                Term[] row = frames[index];
                owner.EmitTupleHeader(XRegisterTag, row.Length + 1);
                foreach (Term constant in row)
                {
                    owner.LiteralOperand(constant);
                }

                owner.Operand(XRegisterTag, input);
                input = 0;
            }

            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitNestedMapContinuation(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable root, AliasPattern alias, .., Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call call },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable changed, Value: Expr.Map
                            {
                                Base: Expr.Variable child, Fields: [
                                    { Exact: false, Key: Expr.Literal { Value: Atom key }, Value: Expr.Variable data }]
                            } inner
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Map
                            {
                                Base: Expr.Variable original, Fields: [
                                    {
                                        Exact: false, Key: Expr.Literal { Value: Atom outerKey }, Value: Expr.Map
                                        {
                                            Base: Expr.Variable source, Fields: [
                                            { Exact: true, Key: Expr.Literal { Value: Atom updatedKey }, Value: Expr.Variable replacement },
                                            { Exact: false, Key: Expr.Literal { Value: Atom additionalKey }, Value: Expr.Variable added }
                                        ]
                                        } middle
                                    }
                                ]
                            }
                        },
                            Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Less, Left: Expr.Variable tested,
                                    Right: Expr.Literal { Value: Integer limit }
                                }, Body: var below
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var above }
                            ]
                        }
                        ]
                    }
                } row]
                || !TryReadPatternAlias(alias, out var map, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Pattern.Variable part }] }
                || field.Equals(additionalKey) || !field.Equals(updatedKey)
                || child.Name != part.Name || data.Name != value.Name || original.Name != root.Name
                || source.Name != map.Name || replacement.Name != changed.Name || added.Name != extra.Name
                || tested.Name != value.Name || !HasOrdinaryClosedTryTarget(call)
                || call.Arguments.Count + 3 != function.Arity
                || ReadTupleSpine(below, value.Name) is not { } rejected
                || ReadTupleSpine(above, result.Name) is not { } accepted)
            {
                return false;
            }

            var parameters = row.Patterns.Skip(2).SkipLast(1).OfType<Pattern.Variable>().ToArray();
            if (!MatchesVariables(call.Arguments, parameters)
                || !DistinctBindings([root, map, part, .. parameters, extra, value, changed, result])
                || !HasMatchedMapInput(function, 0) || !HasMatchedMapInput(function, 1))
            {
                return false;
            }

            int success = Label();
            int invalid = Label();
            int projection = function.Arity;
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (field, XRegisterTag, projection)
            );
            const int frame = 4;
            EmitFrameAllocation(projection + 1, frame);
            SaveOutgoingX(projection, 0);
            SaveOutgoingX(function.Arity - 1, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.EmitOrderedTailMoves(parameters.Select((_, index) => (index, index + 2)).ToList(), []);
            owner.EmitCallLine(call, location);
            Call(null, call.Function, call.Arguments.Count);

            // The extracted child need not be a map. Check it after the
            // call, before either result branch, and keep the original
            // value for badmap. Distinct keys permit grouping associations
            // ahead of the exact write without hiding a missing key.
            owner.Op(IsMap, LabelTag, invalid);
            owner.Operand(YRegisterTag, 0);
            Put(
                key,
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                1,
                1
            );
            Put(
                additionalKey,
                YRegisterTag,
                2,
                YRegisterTag,
                1,
                2,
                2
            );
            owner.EmitLine(new(middle.FailureSourceFile ?? location.File, middle.FailureSourceLine));
            Put(
                field,
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                3,
                1,
                true
            );
            Put(
                outerKey,
                YRegisterTag,
                3,
                XRegisterTag,
                1,
                2,
                1
            );

            owner.Op(IsLess, LabelTag, success);
            if (localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(clause =>
                (clause.Body is Expr.Sequence { Items: [.., var last] } ? last : clause.Body)
                    is Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus or ErlangOperators.Multiply }))
            {
                owner.EmitTypedRegister(0, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.LiteralOperand(limit);
            EmitTupleSpine(
                rejected,
                0,
                1,
                frame
            );
            Mark(success);
            EmitTupleSpine(
                accepted,
                1,
                2,
                frame
            );
            Mark(invalid);
            EmitBadMapTuple(0, YRegisterTag);
            owner.EmitLine(new(inner.FailureSourceFile ?? location.File, inner.FailureSourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, frame);

            return true;

            void Put(
                Atom name,
                int sourceTag,
                int basis,
                int tag,
                int operand,
                int live,
                int destination,
                bool exact = false
            )
            {
                EmitMapInstruction(
                    exact,
                    0,
                    basis,
                    live,
                    1,
                    destination,
                    sourceTag: sourceTag
                );
                owner.LiteralOperand(name);
                owner.Operand(tag, operand);
            }
        }

        private void EmitStructuralMapRead(int key, int map, int destination)
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            owner.Operand(XRegisterTag, key);
            owner.EmitTypedRegister(map, MapTypeBits);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitRecordConsMapUpdate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable head, var alias],
                        Body: Expr.RecordUpdate
                        {
                            Value: Expr.Variable original, Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                                    Arguments: [Expr.Variable index, Expr.List
                                    {
                                        Items: [Expr.Variable item], Tail: Expr.Call
                                        {
                                            DynamicRemote: false, IsCoreMapDefault: true,
                                            Arguments: [Expr.Variable lookup, Expr.Variable input, var fallback]
                                        }
                                    }, Expr.Variable table]
                                }
                            } changed]
                        } update
                    }]
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(
                    key,
                    head,
                    record.State,
                    field
                ) || record.Field != changed.Index
                || original.Name != record.State.Name || index.Name != key.Name || item.Name != head.Name
                || table.Name != field.Name || input.Name != field.Name || lookup.Name != key.Name
                || !TryFoldSourceConstant(fallback, out var missing))
            {
                return false;
            }

            // A checked record does not establish the type of its field.
            // A missing key selects the default, a non-map raises badmap.
            if (!HasProvenRecordInput(
                function,
                2,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    Term.A(update.Name),
                    update.Arity
                );
            }

            int invalid = Label();
            owner.EmitTuplePart(2, record.Field, 3);
            EmitProjectionTest(IsMap, 3, invalid);
            EmitKnownMapDefault(
                XRegisterTag,
                3,
                4,
                () => owner.Operand(XRegisterTag, 0),
                missing
            );
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 4, 1);
            EmitMapInstruction(
                false,
                0,
                3,
                4,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);

            // The exact key is either new or holds a cons with its former
            // value as tail. The map has changed even for improper tails.
            EmitOwnedRecordHeap(update.Arity + 1, 3);
            EmitSingleRecordWrite(
                update.Arity,
                record.Field,
                XRegisterTag,
                2,
                XRegisterTag,
                0,
                RecordCopyHint,
                () => owner.EmitTypedRegister(0, MapTypeBits)
            );
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitDefaultMapError(XRegisterTag, 3, null);

            return true;
        }

        private bool TryEmitMappedConsUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable head, Erlang.Pattern.Variable table],
                        Body: Expr.Map
                        {
                            Base: Expr.Variable basis, Fields: [
                                {
                                    Exact: var exact, Key: Expr.Variable field,
                                    Value: Expr.List { Items: [Expr.Variable item], Tail: Expr.Call { DynamicRemote: false } lookup }
                                }]
                        }
                    }]
                || !DistinctBindings(key, head, table) || basis.Name != table.Name || field.Name != key.Name
                || item.Name != head.Name || !ReadsMapGet(lookup) || !MatchesVariables(lookup.Arguments, key, table)
                || !HasStructuralMapArgument(function, 2))
            {
                return false;
            }

            // A successful lookup proves the exact key is present, even
            // when the value is not a list. Build an ordinary cons cell.
            owner.EmitCallLine(lookup, location);
            EmitStructuralMapRead(0, 2, 3);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitMapInstruction(
                exact,
                0,
                2,
                3,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCapturedKeyMapper(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator] }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable table],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { Arguments: [Expr.Call { DynamicRemote: false } lookup] } invoke],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } loop
                    }
                }, ..]
                || !DistinctBindings(key, tail, table) || loop.Function != function.Name
                || !MatchesVariables(loop.Arguments, tail, table) || !ReadsMapGet(lookup)
                || !MatchesVariables(lookup.Arguments, key, table) || !BindActionCall(ref invoke)
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || !HasStructuralMapArgument(function, 1))
            {
                return false;
            }

            // Keep the projection before the first frame. Neither the
            // lookup nor list destructuring needs a saved register.
            int empty = Label();
            EmitProjectList(
                0,
                2,
                0,
                empty
            );
            owner.EmitCallLine(lookup, location);
            EmitStructuralMapRead(2, 1, 2);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(invoke, CallLocation(lookup, location));
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, 2);
            if (function.Clauses[^1].Body is Expr.Call failure && CallLocation(failure, location) == location)
            {
                owner.EmitMappingEnd(empty, Label());
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            return true;
        }
    }
}
