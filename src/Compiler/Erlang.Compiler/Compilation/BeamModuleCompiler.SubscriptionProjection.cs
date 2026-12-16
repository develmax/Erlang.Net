using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractTaggedReverseProjection(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || function.Arity != 3)
        {
            return null;
        }

        var expressions = LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk).ToArray();
        if (expressions.OfType<Expr.ListComprehension>().ToArray() is not [
            Expr.ListComprehension
            {
                Items: [Expr.Variable selected], Qualifiers: [
                    ComprehensionQualifier.Generator
                {
                    Strict: false,
                    Source: Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                        DynamicRemote: false, Arguments: [Expr.Variable]
                    } reverse,
                    Pattern: Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable item] }
                } generator,
                    ComprehensionQualifier.Filter
                {
                    Expression: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom tag }
                    }
                }
                ]
            } comprehension
        ] || key.Name != tested.Name || item.Name != selected.Name || !DistinctBindings(key, item)
            || expressions.OfType<Expr.Fun>().ToArray() is not [Expr.Fun { SelfName: null } callback]
            || expressions.Any(expr => expr is Expr.MapComprehension or Expr.BinaryComprehension)
            || function.Clauses.Any(clause => clause.Guard is not null)
            || function.Clauses.Count(clause => clause.Body is Expr.Sequence { Items: [Expr.Match match, ..] }
                && ReferenceEquals(match.Value, comprehension)) != 1)
        {
            return null;
        }

        int index = Array.FindIndex(
            function.Clauses.ToArray(),
            clause => LocalFunctionEntries.Walk(clause.Body)
            .Any(expr => ReferenceEquals(expr, comprehension))
        );
        int sibling = Array.FindIndex(function.Clauses.ToArray(), clause => LocalFunctionEntries.Walk(clause.Body)
            .Any(expr => ReferenceEquals(expr, callback)));
        if (index < 0 || sibling <= index || !function.Clauses[sibling].Patterns.Any(pattern => pattern is AliasPattern))
        {
            return null;
        }

        string name = MappingName(
            function.Name,
            function.Arity,
            0,
            0
        );
        if (declared.Contains((name, 1)) || declared.Contains((AnonymousClosureName(function, 1), 2)))
        {
            return null;
        }

        // Comparing a variable with an atom via == and =:= admits exactly the
        // same terms. A mismatch in a relaxed generator skips that element.
        var pattern = new Pattern.Tuple([new Pattern.Literal(tag), item]);
        var helper = BuildRecursiveMapping(
            name,
            pattern,
            selected,
            [],
            properInput: true
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = true
        };
        int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
            : comprehension.PreprocessorLine != 0 ? comprehension.PreprocessorLine : comprehension.Source?.Line ?? location.Line;
        var at = new BeamSourceLocation(generator.GeneratorFile ?? comprehension.PreprocessorFile ?? location.File, line);
        var invoke = new Expr.Call(null, name, [reverse]) { SourceLine = line, PreprocessorFile = at.File };
        var closure = callback with { CoreOrdinal = 1 };
        var parent = function with
        {
            Clauses = function.Clauses.Select(clause => clause with
            {
                Body = BeamTargetedInlining.Rewrite(
                    clause.Body,
                    node => node,
                    rewriteScope: node => ReferenceEquals(node, comprehension) ? invoke : ReferenceEquals(node, callback) ? closure : null
                )
            }).ToArray()
        };

        declared.Add((name, 1));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), [(AnonymousClosureName(function, 1), null), (name, 1)]);
        hasMixedRecursiveDefinitions = true;

        return (parent, [(helper, at)]);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectionSubscription(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom initial }, var ignored, Erlang.Pattern.Variable a],
                    Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Literal value, Expr.Variable unchanged] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom fetch }, var unused, AliasPattern first],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable files,
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Call
                                {
                                    Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Reverse,
                                    Arguments: [Expr.Variable source]
                                } reverse
                            ]
                            } project
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal response, Expr.Variable result, Expr.RecordUpdate
                            {
                                Value: Expr.Variable target, Fields: [{ Value: var reset } clear]
                            } update]
                        }
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal { Value: Atom subscribe },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable recipient, var other] }, AliasPattern second
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Literal category, Expr.Variable observed] } monitor,
                        Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.ForEach, DynamicRemote: false,
                            Arguments: [
                                Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable item],
                                    Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable destination, Right: Expr.Variable message
                                    }
                                }]
                            } send,
                                Expr.Call
                            {
                                Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Reverse,
                                Arguments: [Expr.RecordAccess { Value: Expr.Variable read } access]
                            } prior
                            ]
                        } consume,
                        Expr.Tuple
                        {
                            Items: [Expr.Literal reply, Expr.Literal answer, Expr.RecordUpdate
                            {
                                Value: Expr.Variable state, Fields: [
                                { Value: Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable tail } } extend,
                                { Value: var cleared } forget
                            ]
                            } save]
                        }
                    ]
                    }
                },
                { Guard: null, Patterns: [_, _, Erlang.Pattern.Variable b], Body: var fallback } last
            ] || !HasUnconditionalParameters(last) || a.Name != unchanged.Name || IsWildcard(a) || IsWildcard(b)
                || !FreshCommandBindings(ignored, a) || initial.Equals(fetch) || initial.Equals(subscribe) || fetch.Equals(subscribe)
                || !TryReadPatternAlias(first, out var record, out var recordShape) || recordShape is not Erlang.Pattern.Tuple recordTuple
                || !ReadOnlyField(recordTuple, out int field, out var recordTag) || recordTuple.Items[field] is not Erlang.Pattern.Variable stored
                || !DistinctBindings(record, stored, files) || !FreshCommandBindings(
                    unused,
                    record,
                    stored,
                    files
                )
                || target.Name != record.Name || source.Name != stored.Name || result.Name != files.Name || !IsNilExpression(reset)
                || update.Name != recordTag.Name || update.Arity != recordTuple.Items.Count || clear.Index != field
                || !entries.ContainsKey((project.Function, 1))
                || !TryReadPatternAlias(second, out var carrier, out var carrierShape) || carrierShape is not Erlang.Pattern.Tuple carrierTuple
                || !ReadOnlyField(carrierTuple, out int list, out var name) || carrierTuple.Items[list] is not Erlang.Pattern.Variable items
                || !DistinctBindings(carrier, items, recipient) || !FreshCommandBindings(
                    recipient,
                    other,
                    carrier,
                    items
                )
                || observed.Name != recipient.Name || current.Name != recipient.Name || destination.Name != recipient.Name
                || IsWildcard(item) || item.Name != message.Name || item.Name == destination.Name || tail.Name != items.Name
                || read.Name != carrier.Name || state.Name != carrier.Name || access.Name != name.Name || save.Name != name.Name
                || access.Arity != carrierTuple.Items.Count || save.Arity != access.Arity || extend.Index != list
                || !IsNilExpression(cleared) || forget.Index <= list || !TryResolveOrdinaryCallTarget(monitor, out var module))
            {
                return false;
            }

            if (fallback is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: Expr.Literal constant },
                Expr.Tuple { Items: [Expr.Literal alt, Expr.Variable body, Expr.Variable resultState] }
            ]
                } && !IsWildcard(variable) && !last.Patterns.OfType<Erlang.Pattern.Variable>().Any(p => p.Name == variable.Name)
                && variable.Name == body.Name && resultState.Name == b.Name)
            {
                fallback = new Expr.Tuple([alt, constant, resultState]);
            }
            if (fallback is not Expr.Tuple { Items: [Expr.Literal defaultTag, Expr.Literal defaultResult, Expr.Variable final] }
                || final.Name != b.Name || TermOrder.Compare(defaultTag.Value, tag.Value, exact: true) != 0
                || TermOrder.Compare(defaultResult.Value, value.Value, exact: true) != 0)
            {
                return false;
            }

            int add = Label();
            int get = Label();
            int end = Label();
            EmitAtomMatrixSelection(0, end, new[] { (fetch, get), (subscribe, add) }.OrderBy(pair => pair.Item1, AtomDispatchOrder));
            Mark(add);
            EmitTupleArityGuard(1, 2, end);
            owner.EmitRecordTest(
                end,
                XRegisterTag,
                2,
                name,
                access.Arity
            );
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 2);
            EmitRangeProjection(1, 0, 1);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(category.Value, 0);
            var previous = EmitBranchCall(monitor with { Module = module }, location);
            owner.EmitClosureAllocation(1, 0, 1);
            var saved = variables;
            variables = new(StringComparer.Ordinal) { [recipient.Name] = 1 };
            EmitGeneralClosure(send, heapChecked: true, destinationTag: YRegisterTag);
            variables = saved;
            EmitSavedRecordField(2, access.Index, 0);
            previous = EmitBranchCall(prior, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            EmitBranchCall(consume, previous);
            EmitOwnedRecordHeap(ConsHeapWords + save.Arity + 1 + 4, 0);
            EmitSavedRecordField(1, list, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, save.Arity);
            owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, extend.Index + 1);
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.Operand(BeamWire.UnsignedTag, forget.Index + 1);
            owner.LiteralOperand(Nil.Value);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(reply.Value);
            owner.LiteralOperand(answer.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            Mark(get);
            owner.EmitRecordTest(
                end,
                XRegisterTag,
                2,
                recordTag,
                update.Arity
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(2, field, 0);
            previous = EmitBranchCall(reverse, owner.lastEmittedLine);
            EmitBranchCall(project, previous);
            EmitOwnedRecordHeap(update.Arity + 1 + 4, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                1,
                [(field, 0, 0, Nil.Value)]
            );
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(response.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(end);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.LiteralOperand(value.Value);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
