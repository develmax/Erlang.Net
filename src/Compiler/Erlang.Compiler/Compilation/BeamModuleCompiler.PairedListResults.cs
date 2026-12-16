using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairedListResult(
            Expr.Call Split,
            Term Argument,
            Expr.Call Convert,
            Term Tag,
            Expr.Call Reject,
            Term Reason,
            Expr.Match? Checked,
            Term? Start,
            Term? End
        );

        private bool ReadConstantPair(
            Expr.Call call,
            Erlang.Pattern.Variable input,
            out Term? start,
            out Term? end
        )
        {
            start = end = null;
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            if (call.Arguments is [Expr.Variable source, var a, var b] && source.Name == input.Name
                && TryFoldSourceConstant(a, out var first) && TryFoldSourceConstant(b, out var second))
            {
                start = first;
                end = second;

                return true;
            }

            return MatchesVariables(call.Arguments, input);
        }

        private PairedListResult? ReadPairedListResult(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [var tuple], Body: var body }])
            {
                return null;
            }

            Expr.Match? test = null;
            Erlang.Pattern.Variable[] original = [];
            if (tuple is Erlang.Pattern.Variable inputName && !IsWildcard(inputName)
                && body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: var shape, Value: Expr.Variable source } check, var resultBody
                ]
                } && inputName.Name == source.Name)
            {
                original = [inputName];
                tuple = shape;
                test = check;
                body = resultBody;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable text, var literal] } split,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: null
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call convert }, var product
                                ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable fallback],
                        Body: Expr.Call
                        {
                            Arguments: [
                                    Expr.Variable context, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable input] }
                                ]
                        } reject
                    }
                        ]
                }
                || !ReadListFields(tuple, out var fields) || text.Name != fields[2].Name || !BindActionCall(ref split)
                || !TryFoldSourceConstant(literal, out var delimiter) || !DistinctBindings([.. original, .. fields, first, second, value])
                || !ReadConstantPair(
                    convert,
                    second,
                    out var start,
                    out var end
                )
                || (product is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : product)
                    is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable retained, Expr.Variable result] }
                || retained.Name != first.Name || result.Name != value.Name || !IndependentVariables(fields, [.. original, fallback])
                || !HasOrdinaryClosedTryTarget(reject) || context.Name != fields[1].Name || input.Name != fields[2].Name)
            {
                return null;
            }

            return new PairedListResult(
                split,
                delimiter,
                convert,
                tag.Value,
                reject,
                reason.Value,
                test,
                start,
                end
            );
        }

        private bool TryEmitPairedListResult(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || ReadPairedListResult(function) is not { } plan)
            {
                return false;
            }

            int bad = Label();
            int mismatch = plan.Checked is null ? failure : Label();
            owner.EmitTupleCheck(0, 3, mismatch);
            EmitFrameAllocation(1, 3);
            EmitFrameInitialization(0, 1);
            for (int i = 1; i <= 2; i++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, i);
                owner.Operand(YRegisterTag, 3 - i);
            }

            owner.EmitConstant(plan.Argument, 1);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(plan.Split, location);
            owner.EmitNonemptyList(0, bad);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            EmitProjectList(
                0,
                1,
                0,
                bad
            );
            EmitProjectionTest(IsNil, 0, bad);
            if (plan.Start is { } start)
            {
                owner.EmitConstant(plan.End!, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(start, 1);
            }

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            if (plan.Start is null)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            EmitBranchCall(plan.Convert, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(bad);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(plan.Reason);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(plan.Reject, 3, at);
            if (plan.Checked is { } match)
            {
                Mark(mismatch);
                owner.EmitLine(match.SourceLine == 0 ? location : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private bool TryEmitPairedListConsumer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable retained],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal expected, Erlang.Pattern.Variable key, Erlang.Pattern.Variable result]
                            }, Value: Expr.Call read
                        },
                        Expr.Case { Value: Expr.Variable selected } choose
                    ]
                    }
                }]
                || !DistinctBindings(
                    input,
                    retained,
                    key,
                    result
                ) || !HasOrdinaryClosedTryTarget(read)
                || !MatchesVariables(read.Arguments, input) || selected.Name != key.Name || choose.Clauses.Count < 2
                || ReadPairedListResult(localFunctions[(read.Function, 1)]) is not { } plan
                || !NeverReturns(plan.Reject, []) || !plan.Tag.Equals(expected.Value))
            {
                return false;
            }

            SortedDictionary<long, Term> rows = [];
            Term[]? product = null;
            foreach (var arm in choose.Clauses)
            {
                if (arm.Guard is not null || arm.Patterns is not [var closed]
                    || ReadClosedListPattern(closed) is not Cons { Head: Integer first } text
                    || TermOrderLowerBound(first) is not long head || !rows.TryAdd(head, text.Tail)
                    || (arm.Body is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : arm.Body)
                        is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value, Expr.Variable context, ..] } tuple
                    || value.Name != result.Name || context.Name != retained.Name)
                {
                    return false;
                }

                List<Term> literals = [tag.Value];
                foreach (var field in tuple.Items.Skip(3))
                {
                    if (!TryFoldSourceConstant(field, out var term))
                    {
                        return false;
                    }

                    literals.Add(term);
                }

                if (product is not null && !product.SequenceEqual(literals))
                {
                    return false;
                }

                product ??= literals.ToArray();
            }

            var alternatives = rows.Reverse().Select(item => (item.Key, item.Value, Entry: Label())).ToArray();
            int construct = Label();
            int bad = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(read, location);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, bad);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitLiteralBranches(2, bad, alternatives.Select(a => ((Term)Term.I(a.Key), a.Entry)).ToArray());
            foreach (var (_, tail, entry) in alternatives)
            {
                Mark(entry);
                if (tail is Nil)
                {
                    EmitProjectionTest(IsNil, 3, bad);
                }
                else
                {
                    EmitProjectionTest(ExactEqualTest, 3, bad);
                    owner.LiteralOperand(tail);
                }

                if (entry != alternatives[^1].Entry)
                {
                    owner.Op(Jump, LabelTag, construct);
                }
            }

            Mark(construct);
            EmitOwnedRecordHeap(product!.Length + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, product.Length + 2);
            owner.LiteralOperand(product[0]);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            foreach (var literal in product.Skip(1))
            {
                owner.LiteralOperand(literal);
            }

            owner.EmitFrameReturn(1);
            Mark(bad);
            owner.EmitLine(CaseSourceLocation(choose) ?? location);
            owner.Op(CaseEnd, XRegisterTag, 1);

            return true;
        }
    }
}
