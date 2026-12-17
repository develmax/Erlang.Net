using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSingletonFieldChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable input],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var first, Right: var second },
                            Body: Expr.Case
                            {
                                Value: Expr.Variable tested, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } row],
                                    Body: Expr.Tuple { Items: [Expr.Literal projectedTag, Expr.Call project] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable any],
                                    Body: Expr.Tuple { Items: [Expr.Literal wholeTag, Expr.Call whole] }
                                }
                            ]
                            }
                        },
                        {
                            Guard: var fallback, Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Tuple fields, Value: Expr.Variable source } match,
                                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var product },
                                Expr.Tuple { Items: [Expr.Literal wrapped, Expr.Variable returned] }
                            ]
                            }
                        }
                    ]
                    }
                }]
                || !DistinctBindings(key, input) || !IndependentVariables(
                    [],
                    key,
                    input,
                    any
                )
                || tested.Name != input.Name || source.Name != input.Name || !IsDefaultGuard(fallback)
                || ReadConstantComparison(first, key.Name) is not { } a || ReadConstantComparison(second, key.Name) is not { } b
                || row.Items.Count != fields.Items.Count || ReadSingleFieldPattern(fields.Items) is not { } field
                || field.Tag.Name != tag.Name || !DistinctBindings(
                    key,
                    input,
                    field.Variable,
                    result
                ) || returned.Name != result.Name
                || row.Items[field.Field] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: null }
                || row.Items.Skip(1).Where((_, i) => i + 1 != field.Field).Any(x => !IsWildcard(x))
                || !DistinctBindings(key, input, element)
                || !ReadConstantPair(
                    project,
                    element,
                    out var left,
                    out var right
                ) || left is null
                || !ReadConstantPair(
                    whole,
                    input,
                    out var low,
                    out var high
                ) || low is null
                || (product is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : product)
                    is not Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable eventKey, Expr.Variable value, ..] } built
                || eventKey.Name != key.Name || value.Name != field.Variable.Name)
            {
                return false;
            }

            List<Term> literals = [];
            foreach (var extra in built.Items.Skip(3))
            {
                if (!TryFoldSourceConstant(extra, out var literal))
                {
                    return false;
                }

                literals.Add(literal);
            }

            int extract = Label();
            int unwrapped = Label();
            int other = Label();
            int invalid = Label();
            EmitProjectionTest(ExactNotEqualTest, 0, extract);
            owner.LiteralOperand(a);
            EmitProjectionTest(ExactEqualTest, 0, other);
            owner.LiteralOperand(b);
            Mark(extract);
            TestTag(unwrapped);
            owner.EmitTuplePart(1, field.Field, 0);
            EmitProjectList(
                0,
                2,
                0,
                unwrapped
            );
            EmitProjectionTest(IsNil, 0, unwrapped);
            EmitFrameAllocation(3, 0);
            owner.EmitConstant(left, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(right!, 2);
            var at = EmitBranchCall(project, location);
            Pack(projectedTag.Value);
            Mark(unwrapped);
            EmitFrameAllocation(2, 0);
            owner.EmitConstant(high!, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(low, 1);
            EmitBranchCall(whole, at);
            Pack(wholeTag.Value);
            Mark(other);
            TestTag(invalid);
            EmitOwnedRecordHeap(built.Items.Count + 4, 2);
            owner.EmitTuplePart(1, field.Field, 1);
            owner.EmitTupleHeader(XRegisterTag, built.Items.Count);
            owner.LiteralOperand(inner.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            foreach (var literal in literals)
            {
                owner.LiteralOperand(literal);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(wrapped.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitLine(match.SourceLine == 0 ? location : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;

            void TestTag(int fail)
            {
                EmitProjectionTest(IsTaggedTuple, 1, fail);
                owner.Operand(BeamWire.UnsignedTag, fields.Items.Count);
                owner.LiteralOperand(tag);
            }

            void Pack(Term marker)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }
        }
    }
}
