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

    private sealed partial class GeneralEmitter
    {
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
