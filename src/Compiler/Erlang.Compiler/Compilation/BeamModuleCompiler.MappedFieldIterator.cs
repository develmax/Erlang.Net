using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record MappedField(
        Pattern.Variable Item,
        Pattern.Variable Table,
        Expr.Case Outer,
        Expr.Case Inner,
        Expr.Map Update,
        Erlang.Pattern.Variable[] Bound,
        Atom Key,
        ComprehensionQualifier.Generator Generator
    );

    private static MappedField? ReadMappedField(Expr.ListComprehension query)
    {
        if (query is not
            {
                Items: [Expr.Case
                {
                    Value: Expr.Variable input, Clauses: [
                    {
                        Guard: null, Patterns: [MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Pattern.Variable number }] }],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable source, Clauses: [
                            {
                                Guard: null, Patterns: [MapPattern
                                {
                                    Fields: [
                                        {
                                            Key: Expr.Variable key,
                                            Value: Pattern.List { Items: [Pattern.Variable value], Tail: Pattern.Variable rest }
                                        }]
                                }],
                                Body: Expr.Map
                                {
                                    Base: Expr.Variable original, Fields: [
                                        {
                                            Exact: true,
                                            Key: Expr.Literal changed, Value: Expr.Variable replacement
                                        }]
                                } update
                            },
                            { Guard: null, Patterns: [MapPattern { Fields.Count: 0 }], Body: Expr.Variable absent }]
                        } inner
                    },
                    { Guard: null, Patterns: [MapPattern { Fields.Count: 0 }], Body: Expr.Variable keep }]
                } outer],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable item,
                    Source: Expr.Variable, GeneratorLine: > 0
                } generator]
            }
            || item.Name != input.Name || item.Name != keep.Name || item.Name != absent.Name || item.Name != original.Name
            || !field.Equals(changed.Value) || key.Name != number.Name || replacement.Name != value.Name)
        {
            return null;
        }

        var table = new Pattern.Variable(source.Name);
        if (!DistinctBindings(
            item,
            table,
            number,
            value
        ) || rest.Name != VariableScopeNames.Wildcard
            && !DistinctBindings(
                item,
                table,
                number,
                value,
                rest
            ))
        {
            return null;
        }

        return new(
            item,
            table,
            outer,
            inner,
            update,
            rest.Name == VariableScopeNames.Wildcard ? [item, number, value] : [item, number, value, rest],
            field,
            generator
        );
    }

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractMappedField(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || function.IsInlineFailure
            || function.Clauses is not [
            {
                Body: Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Pattern.Variable result,
                        Value: Expr.Call fetch
                    }, Expr.Case
                    {
                        Clauses: [_,
                        {
                            Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable rows] }], Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call acquire },
                        Expr.Tuple { Items: [_, Expr.ListComprehension query] }]
                            }
                        }, _]
                    }]
                }
            } clause]
            || ReadMappedField(query) is not { } plan || plan.Table.Name != saved.Name
            || plan.Generator.Source is not Expr.Variable collection || collection.Name != rows.Name
            || !HasUnconditionalParameters(clause) || !DistinctBindings([.. clause.Patterns.Cast<Pattern.Variable>(), result, rows, saved, .. plan.Bound])
            || LocalFunctionEntries.Walk(clause.Body).Count(expr => expr is Expr.Fun or Expr.ListComprehension
                or Expr.MapComprehension or Expr.BinaryComprehension) != 1
            || fetch.DynamicRemote || acquire.DynamicRemote)
        {
            return null;
        }

        string helperName = MappingName(function.Name, function.Arity);
        if (!declared.Add((helperName, 2)))
        {
            return null;
        }

        var at = new BeamSourceLocation(plan.Generator.GeneratorFile ?? location.File, plan.Generator.GeneratorLine);
        var helper = BuildRecursiveMapping(
            helperName,
            plan.Item,
            plan.Outer,
            [saved]
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = true,
            RecursiveGenerator = query
        };
        Expr.Call invoke = new(null, helperName, [collection, new Expr.Variable(saved.Name)])
        {
            SourceLine = at.Line,
            PreprocessorFile = at.File
        };
        recursiveDefinitionOrder.Add((function.Name, function.Arity), [(helperName, 2)]);
        var body = BeamTargetedInlining.Rewrite(clause.Body, expr => expr,
            rewriteScope: expr => ReferenceEquals(expr, query) ? invoke : null);

        return (function with { Clauses = [clause with { Body = body }] }, [(helper, at)]);
    }

    private sealed record NestedRowLoop(string? Projection, BeamSourceLocation ProjectionLocation, bool SplitCons);

    private readonly Dictionary<string, NestedRowLoop> nestedRowLoops = new(StringComparer.Ordinal);

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractNestedMapRows(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || function.IsInlineFailure
            || function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
        {
            return null;
        }

        Expr result = clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body;
        if (result is not Expr.ListComprehension
            {
                Items: [Expr.Tuple { Items: [Expr.Variable projectedKey, Expr.Variable projectedRows] }],
                Qualifiers: [
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable rows] } pair,
                    Source: Expr.Call { Module: "maps", Function: "to_list", DynamicRemote: false, Arguments: [Expr.Variable] } source
                } outer,
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable mapped,
                    Source: Expr.List
                    {
                        Tail: null, Items: [Expr.ListComprehension
                        {
                            Items: [var element],
                            Qualifiers: [ComprehensionQualifier.Generator
                            {
                                Strict: false, Source: Expr.Variable input
                            } inner]
                        } projection]
                    }
                }]
            } query || !DistinctBindings(key, rows, mapped)
            || input.Name != rows.Name || projectedKey.Name != key.Name || projectedRows.Name != mapped.Name
            || LocalFunctionEntries.Walk(clause.Body).Count(expr => expr is Expr.Fun or Expr.ListComprehension
                or Expr.MapComprehension or Expr.BinaryComprehension) != 2)
        {
            return null;
        }

        bool split = inner.Pattern is Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }
            && DistinctBindings(head, tail)
            && element is Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }
            && first.Name == head.Name && second.Name == tail.Name;
        if (!split && !(inner.Pattern is AliasPattern
            {
                Left: Pattern.Tuple
                {
                    Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                }, Right: Pattern.Variable alias
            } && alias.Name != VariableScopeNames.Wildcard && element is Expr.Variable whole && whole.Name == alias.Name))
        {
            return null;
        }

        // The singleton generator always binds once. Its sole element must
        // be evaluated before the tail recursion, including a bad_generator.
        // Core names the inner expression first, SSA lifts its caller first.
        string project = MappingName(
            function.Name,
            function.Arity,
            0,
            1
        );
        string collect = MappingName(
            function.Name,
            function.Arity,
            1,
            0
        );
        if (declared.Contains((project, 1)) || declared.Contains((collect, 1)))
        {
            return null;
        }

        var innerAt = new BeamSourceLocation(inner.GeneratorFile ?? location.File, inner.GeneratorLine);
        var outerAt = new BeamSourceLocation(outer.GeneratorFile ?? location.File, outer.GeneratorLine);
        var invoke = new Expr.Call(null, project, [input]) { PreprocessorFile = innerAt.File, SourceLine = innerAt.Line };
        var transform = BuildRecursiveMapping(
            project,
            inner.Pattern,
            element,
            []
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = true,
            RecursiveGenerator = projection
        };
        var traverse = BuildRecursiveMapping(
            collect,
            pair,
            new Expr.Tuple([projectedKey, invoke]),
            [],
            properInput: true
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = true,
            RecursiveGenerator = query
        };

        declared.Add((project, 1));
        declared.Add((collect, 1));
        nestedRowLoops.Add(project, new(null, innerAt, split));
        nestedRowLoops.Add(collect, new(project, innerAt, split));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), [(project, 1), (collect, 1)]);
        var call = new Expr.Call(null, collect, [source]) { PreprocessorFile = outerAt.File, SourceLine = outerAt.Line };
        Expr body = clause.Body is Expr.Sequence prefix
            ? prefix with { Items = [.. prefix.Items.SkipLast(1), call] }
            : call;

        return (function with { Clauses = [clause with { Body = body }] }, [(transform, innerAt), (traverse, outerAt)]);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedRowLoop(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.Arity != 1
                || !owner.nestedRowLoops.TryGetValue(function.Name, out var plan)
                || !entries.TryGetValue((function.Name, 1), out int planned))
            {
                return false;
            }

            // Earlier helpers may consume a different number of labels
            // from the layout probe. Resolve the actual recursive entry.
            int entry = owner.LocalCallTarget(function.Name, 1, planned);
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            if (plan.Projection is { } project)
            {
                // maps:to_list/1 guarantees a proper list of pairs. Only its
                // values are untrusted. Save the key across both recursive calls.
                EmitFrameAllocation(1, 2);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitLine(plan.ProjectionLocation);
                Call(null, project, 1);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitLine(location);
                owner.EmitFieldCall(1, entry);
                EmitPair(0, 1);
                Mark(empty);
                owner.instructions.WriteByte(Return);

                return true;
            }

            int skip = Label();
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            if (plan.SplitCons)
            {
                owner.EmitNonemptyList(1, skip);
                EmitFrameAllocation(2, 2);
                owner.EmitListParts(
                    1,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                owner.EmitFieldCall(1, entry);
                EmitPair(1, 0);
            }
            else
            {
                EmitProjectionTest(IsTuple, 1, skip);
                owner.Op(TestArity, LabelTag, skip);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitFieldCall(1, entry);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(skip);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            owner.EmitMappingEnd(empty, Label());

            return true;

            void EmitPair(int first, int second)
            {
                const int PairHeapWords = 3;
                EmitOwnedRecordHeap(ConsHeapWords + PairHeapWords, 1);
                owner.EmitTagMatchTuple(1, (YRegisterTag, first), (YRegisterTag, second));
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(2);
            }
        }

        private bool TryEmitMappedFieldHelper(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.Arity != 2 || function.RecursiveGenerator is not { } query
                || ReadMappedField(query) is not { } plan || function.Clauses[0].Body is not Expr.List { Tail: Expr.Call loop }
                || loop.Function != function.Name || loop.Arguments.Count != 2 || loop.Arguments[1] is not Expr.Variable capture
                || capture.Name != plan.Table.Name)
            {
                return false;
            }

            int keep = Label();
            int join = Label();
            int empty = Label();
            int invalid = Label();
            int badTable = Label();
            int badItem = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitProjectionTest(IsMap, 2, badItem);
            EmitFrameAllocation(3, 1);
            EmitFrameInitialization(0, 1);
            Lookup(2, () => owner.LiteralOperand(plan.Key));
            EmitProjectionTest(IsMap, 1, badTable);
            Lookup(1, () => owner.Operand(XRegisterTag, 3));
            owner.EmitNonemptyList(3, keep);
            owner.Op(GetHead, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 3);
            var at = location;
            owner.EmitArithmeticLine(plan.Update.FailureSourceLine, ref at);
            owner.Op(PutMapExact, LabelTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(plan.Key);
            owner.Operand(XRegisterTag, 3);
            SaveOutgoingX(2, 0);
            JumpTo(join);
            Mark(keep);
            SaveOutgoingX(2, 0);
            Mark(join);
            owner.EmitLine(location);
            Call(null, loop.Function, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            owner.EmitMappingEnd(empty, invalid);
            Mark(badTable);
            owner.EmitLine(CaseSourceLocation(plan.Inner) ?? location);
            owner.Op(CaseEnd, XRegisterTag, 1);
            Mark(badItem);
            owner.EmitLine(CaseSourceLocation(plan.Outer) ?? location);
            owner.Op(CaseEnd, XRegisterTag, 2);

            return true;

            void Lookup(int source, Action key)
            {
                owner.Op(GetMapElements, LabelTag, keep);
                owner.EmitTypedRegister(source, MapTypeBits);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                key();
                owner.Operand(XRegisterTag, 3);
            }
        }

        private bool TryEmitOptionalListPair(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not [
                    {
                        Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y], Guard: { } guard,
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable a, Expr.Variable b, Expr.Literal constant]
                                } fetch
                            },
                    Expr.Case
                            {
                                Value: Expr.Variable test, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var empty] }], Body: Expr.Variable same },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal label, Erlang.Pattern.Variable items] }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable table,
                                            Value: Expr.Call { Arguments: [Expr.Literal key] } read
                                        },
                                Expr.Tuple { Items: [Expr.Literal outer, Expr.Call map] }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable other }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    x,
                    y,
                    result,
                    items,
                    table
                ) || !DistinctBindings(
                    x,
                    y,
                    result,
                    error
                )
                || !IsEmptyListPattern(empty) || a.Name != x.Name || b.Name != y.Name || test.Name != result.Name
                || same.Name != result.Name || !tag.Equals(label.Value) || !tag.Equals(outer.Value) || other.Name != error.Name
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !HasOrdinaryClosedTryTarget(map) || !MatchesVariables(map.Arguments, items, table)
                || FoldConjuncts(guard).ToArray() is not [var left, var right, Expr.Unary
                {
                    Operator: ErlangOperators.Not, Operand: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var one, Right: var two }
                }]
                || left is not Expr.Binary { Operator: ErlangOperators.OrElse, Left: var lx, Right: var rx }
                || right is not Expr.Binary { Operator: ErlangOperators.OrElse, Left: var ly, Right: var ry }
                || !IsUnaryEntryTest(lx, AutoImportNames.IsList, x) || !IsUnaryEntryTest(ly, AutoImportNames.IsList, y)
                || rx is not Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable first, Right: Expr.Literal { Value: Atom marker } }
                || first.Name != x.Name || !Test(ry, y, marker) || !Test(one, y, marker) || !Test(two, x, marker))
            {
                return false;
            }

            for (int i = 0; i < 2; i++)
            {
                int scalar = Label();
                int valid = Label();
                EmitProjectionTest(IsList, i, scalar);
                JumpTo(valid);
                Mark(scalar);
                owner.EmitAtomTest(i, marker.Name, failure);
                if (i != 0)
                {
                    owner.Op(ExactNotEqualTest, LabelTag, failure);
                    owner.EmitTypedRegister(0, AtomTypeBits | ProperListTypeBits);
                    owner.LiteralOperand(marker);
                }

                Mark(valid);
            }

            int done = Label();
            EmitFrameAllocation(2, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(constant.Value, 2);
            var at = EmitBranchCall(fetch, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                done
            );
            SaveRequestField(0, 1, 0);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(read, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(map, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(done);
            owner.EmitFrameReturn(1);

            return true;

            static bool Test(Expr expression, Erlang.Pattern.Variable argument, Atom expected) =>
                expression is Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable input, Right: Expr.Literal value }
                && input.Name == argument.Name && expected.Equals(value.Value);
        }
    }
}
