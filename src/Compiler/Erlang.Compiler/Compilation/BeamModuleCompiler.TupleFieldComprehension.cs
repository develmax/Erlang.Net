using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record TupleFieldComprehension(
        Expr.Variable Source,
        Atom? Tag,
        int Arity,
        int Field,
        ComprehensionQualifier.Generator Generator
    );

    private static TupleFieldComprehension? ReadTupleFieldComprehension(Expr expression)
    {
        if (expression is not Expr.ListComprehension
            {
                Items: [Expr.Variable selected],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Tuple tuple, Source: Expr.Variable source
                } generator]
            }
            || selected.Name == VariableScopeNames.Wildcard)
        {
            return null;
        }

        Atom? tag = tuple.Items.FirstOrDefault() is Pattern.Literal { Value: Atom atom } ? atom : null;
        var bindings = new HashSet<string>(StringComparer.Ordinal);
        int field = -1;
        for (int index = tag is null ? 0 : 1; index < tuple.Items.Count; index++)
        {
            if (tuple.Items[index] is not Pattern.Variable variable
                || variable.Name != VariableScopeNames.Wildcard && !bindings.Add(variable.Name))
            {
                return null;
            }

            if (variable.Name == selected.Name)
            {
                field = index;
            }
        }

        return field < 0 ? null : new(
            source,
            tag,
            tuple.Items.Count,
            field,
            generator
        );
    }

    private sealed record CaughtListProjection(
        Expr.Variable Source,
        ComprehensionQualifier.Generator Generator,
        Expr.Call Read,
        Expr.Call Member,
        Term Key,
        bool Negate
    );

    private CaughtListProjection? ReadCaughtListProjection(Expr expression)
    {
        // A singleton expression generator evaluates the expression exactly
        // once per outer row. Its result cannot produce a bad_generator.
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || expression is not Expr.ListComprehension
            {
                Items: [Expr.Tuple { Items: [Expr.Variable original, Expr.Variable result] }],
                Qualifiers: [
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable source
                } generator,
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable value,
                    Source: Expr.List
                    {
                        Tail: null, Items: [Expr.Catch
                        {
                            Operand: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable argument] } read
                        }]
                    }
                },
                    ComprehensionQualifier.Filter
                {
                    Expression: Expr.Call
                    {
                        Function: "is_list", DynamicRemote: false, Arguments: [Expr.Variable guarded]
                    } test
                },
                    ComprehensionQualifier.Filter { Expression: var predicate }
                ]
            } || !ResolvesErlangBif(test) || guarded.Name != value.Name
            || item.Name == VariableScopeNames.Wildcard || value.Name == VariableScopeNames.Wildcard
            || item.Name == value.Name || source.Name == item.Name || source.Name == value.Name
            || original.Name != item.Name || result.Name != value.Name || argument.Name != item.Name)
        {
            return null;
        }

        bool negate = predicate is Expr.Unary { Operator: ErlangOperators.Not };
        if ((negate ? ((Expr.Unary)predicate).Operand : predicate) is not Expr.Call
            {
                Module: "lists", Function: "member", DynamicRemote: false, Arguments: [var key, Expr.Variable input]
            } member || input.Name != value.Name || !AttributeLiteral.TryNormalizeConstant(key, out Term literal))
        {
            return null;
        }

        return new(
            source,
            generator,
            read,
            member,
            literal,
            negate
        );
    }

    private (Expr Body, FunctionDefinition Helper, BeamSourceLocation Location)? ExtractListComprehensionHelper(
        FunctionDefinition function,
        Clause clause,
        BeamSourceLocation location,
        HashSet<(string, int)> declared
    )
    {
        var expressions = LocalFunctionEntries.Walk(clause.Body);
        if (expressions.Count(expression => expression is Expr.ListComprehension) != 1
            || expressions.Any(expression => expression is Expr.Fun or Expr.Receive or Expr.Try { After: not null }
                or Expr.BinaryComprehension or Expr.MapComprehension))
        {
            return null;
        }

        string name = MappingName(function.Name, function.Arity);
        if (declared.Contains((name, 1)))
        {
            return null;
        }

        FunctionDefinition? helper = null;
        BeamSourceLocation helperLocation = location;
        Expr body = Rewrite(clause.Body);
        if (helper is null)
        {
            return null;
        }

        declared.Add((name, 1));

        return (body, helper, helperLocation);

        Expr Rewrite(Expr expression)
        {
            if (expression is Expr.ListComprehension comprehension)
            {
                var projection = ReadTupleFieldComprehension(expression);
                var mapper = projection is null ? ReadClosedListMapper(expression) : null;
                var caught = mapper is null && projection is null ? ReadCaughtListProjection(expression) : null;
                if (caught is not null && !declared.Contains((caught.Read.Function, 1)))
                {
                    return expression;
                }

                if (projection is null && caught is null
                    && (mapper is null || !CanExtractClosedListMapper(
                        expression,
                        mapper,
                        clause,
                        declared
                    )))
                {
                    return expression;
                }

                var generator = projection?.Generator ?? caught?.Generator ?? mapper!.Generator;
                var source = projection?.Source ?? caught?.Source ?? mapper!.Source;
                int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
                    : comprehension.PreprocessorLine != 0 ? comprehension.PreprocessorLine
                    : comprehension.Source?.Line ?? location.Line;
                helperLocation = new(generator.GeneratorFile ?? comprehension.PreprocessorFile ?? location.File, line);
                helper = new(name, 1, [new([new Pattern.Variable(source.Name)], null, expression)])
                {
                    IsClosedListMapper = mapper is not null || caught is not null,
                    HasNilTerminatedMapperResult = true
                };

                return new Expr.Call(null, name, [source])
                {
                    SourceLine = line,
                    PreprocessorFile = helperLocation.File
                };
            }

            return expression switch
            {
                Expr.Block block => block with { Body = Rewrite(block.Body) },
                Expr.Match { Pattern: not Pattern.Variable { Name: VariableScopeNames.Wildcard } } match =>
                    match with { Value = Rewrite(match.Value) },
                Expr.Sequence sequence => sequence with
                {
                    Items = sequence.Items.Select((item, index) =>
                        index == sequence.Items.Count - 1 || item is Expr.Match ? Rewrite(item) : item).ToArray()
                },
                Expr.Case decision => decision with { Value = Rewrite(decision.Value) },
                _ => expression
            };
        }
    }

    private static TupleFieldComprehension? ReadTupleFieldComprehensionHelper(FunctionDefinition function) =>
        function.Clauses is [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }]
        && ReadTupleFieldComprehension(body) is { } flow && flow.Source.Name == input.Name ? flow : null;

    private sealed partial class GeneralEmitter
    {
        // For a relaxed generator the failed match consumes the element too.
        // Keep the list cursor in X0 on both edges. Only the selected field
        // crosses the recursive call when the result is a constructor.
        private bool TryEmitProjectedGenerator(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Arity is not (1 or 2) || function.HasProvenRecursiveTupleInput
                || function.Clauses is not [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable tail }, ..],
                    Body: Expr.List { Items: [var item], Tail: Expr.Call { Module: null, DynamicRemote: false } next }
                } first,
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var ignored], Tail: Pattern.Variable skipTail }, ..],
                    Body: Expr.Call { Module: null, DynamicRemote: false } skip
                },
                { Guard: null, Patterns: [var nil, ..], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Body: Expr.Call failure }]
                || !IsWildcard(ignored) || !IsEmptyListPattern(nil) || !IsRecursiveListGeneratorFailure(failure)
                || !HasUnconditionalParameters(first with { Patterns = first.Patterns.Skip(1).ToArray() })
                || !MatchesVariables(next.Arguments, [tail, .. first.Patterns.Skip(1).Cast<Pattern.Variable>()])
                || next.Function != function.Name || skip.Function != function.Name
                || !HasUnconditionalParameters(function.Clauses[1] with { Patterns = function.Clauses[1].Patterns.Skip(1).ToArray() })
                || !MatchesVariables(skip.Arguments, [skipTail, .. function.Clauses[1].Patterns.Skip(1).Cast<Pattern.Variable>()]))
            {
                return false;
            }

            int arity = function.Arity;
            var capture = first.Patterns.ElementAtOrDefault(1) as Pattern.Variable;
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            Atom? tag = tuple.Items.FirstOrDefault() is Pattern.Literal { Value: Atom atom } ? atom : null;
            for (int i = tag is null ? 0 : 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Pattern.Variable variable || !IsWildcard(variable)
                    && (!fields.TryAdd(variable.Name, i) || variable.Name == capture?.Name || variable.Name == tail.Name))
                {
                    return false;
                }
            }

            int entry = owner.nextLabel - 1;
            if (first.Guard is null && item is Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable context, Expr.Variable argument]
                } call
                && capture?.Name == context.Name && fields.TryGetValue(argument.Name, out int position)
                && entries.ContainsKey((call.Function, 2)))
            {
                var (reject, empty) = ReadHead();
                EmitFrameAllocation(arity + 1, arity);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                owner.EmitTuplePart(arity, position, 1);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(call, location);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(0, 1);
                TrimConsumedInput(1);
                Call(null, next.Function, arity);
                Finish(null, reject, empty);

                return true;
            }

            Term? prefix = null;
            if (item is Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable projected] })
            {
                item = projected;
                prefix = literal.Value;
            }

            if (item is not Expr.Variable result || !fields.TryGetValue(result.Name, out int selected)
                || first.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual,
                    Left: Expr.Variable tested, Right: var other
                } guard
                || !fields.TryGetValue(tested.Name, out int compare)
                || !(other is Expr.Literal || other is Expr.Variable parameter && parameter.Name == capture?.Name))
            {
                return false;
            }

            var (miss, done) = ReadHead();
            int saved = arity;
            if (compare != selected)
            {
                saved++;
                owner.EmitTuplePart(arity, selected, saved);
            }

            owner.EmitTuplePart(arity, compare, arity);
            owner.Op(guard.Operator == ErlangOperators.ExactEqual ? ExactEqualTest : ExactNotEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, arity);
            if (other is Expr.Literal constant)
            {
                owner.LiteralOperand(constant.Value);
            }
            else if (CapturedPid(function, next, skip))
            {
                owner.EmitTypedRegister(1, PidTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            EmitFrameAllocation(saved + 1, 1);
            SaveOutgoingX(saved, 0);
            Call(null, next.Function, arity);
            Finish(prefix, miss, done);

            return true;

            (int Reject, int Empty) ReadHead()
            {
                int reject = Label();
                int empty = Label();
                owner.EmitNonemptyList(0, empty);
                owner.Op(GetList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, arity);
                owner.Operand(XRegisterTag, 0);
                if (tag is null)
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        arity,
                        tuple.Items.Count,
                        reject
                    );
                }
                else
                {
                    owner.EmitRecordTest(
                        reject,
                        XRegisterTag,
                        arity,
                        tag,
                        tuple.Items.Count
                    );
                }

                return (reject, empty);
            }

            void Finish(Term? wrapper, int reject, int empty)
            {
                EmitOwnedRecordHeap(wrapper is null ? 2 : 5, 1);
                if (wrapper is not null)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(wrapper);
                    owner.Operand(YRegisterTag, 0);
                }

                EmitBranchCons(() => owner.Operand(wrapper is null ? YRegisterTag : XRegisterTag, wrapper is null ? 0 : 1), 0, 0);
                owner.EmitFrameReturn(1);
                Mark(reject);
                EmitRecursiveListMappingRejection(function, entry, arity);
                EmitRecursiveListMappingEnd(function, empty);
            }
        }

        private bool CapturedPid(FunctionDefinition function, Expr.Call next, Expr.Call skip)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(call, next) || ReferenceEquals(call, skip))
                {
                    return true;
                }

                if (caller.Clauses is not [
                    {
                        Patterns: [Pattern.Variable input], Guard: Expr.Call guard,
                        Body: Expr.Sequence { Items: [_, Expr.Case { Value: Expr.Call selector }] }
                    }]
                    || !ReferenceEquals(selector, call) || call.Arguments[1] is not Expr.Variable value
                    || value.Name != input.Name || !MatchesDispatchGuard(guard, IsPid, input.Name))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) && seeded;
        }

        private bool TryEmitTupleFieldComprehension(FunctionDefinition function)
        {
            if (ReadTupleFieldComprehensionHelper(function) is not { } flow)
            {
                return false;
            }

            int entry = owner.nextLabel - 1;
            int skip = Label();
            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            if (flow.Tag is { } tag)
            {
                owner.EmitRecordTest(
                    skip,
                    XRegisterTag,
                    1,
                    tag,
                    flow.Arity
                );
            }
            else
            {
                owner.EmitTupleCheck(1, flow.Arity, skip);
            }

            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitFieldCall(1, entry);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitSavedRecordField(0, flow.Field, 1);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(skip);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            owner.EmitMappingEnd(empty, invalid);

            return true;
        }
    }
}
