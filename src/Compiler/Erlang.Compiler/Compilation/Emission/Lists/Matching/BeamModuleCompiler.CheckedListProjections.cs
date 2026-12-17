using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The generator checks the outer row on the skip edge. The body match
        // has a distinct failure edge and must run before consuming the tail.
        private bool TryEmitCheckedListProjection(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasProperListResult || function.Arity != 1
                || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable pair] }
                    }],
                    Items: [Expr.Block
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                                Value: Expr.Variable input
                            } match,
                        Expr.Tuple { Items: [Expr.Variable name, Expr.Variable first, Expr.Variable second] }
                    ]
                        }
                    }]
                }
                || !DistinctBindings(
                    key,
                    pair,
                    left,
                    right
                ) || input.Name != pair.Name
                || name.Name != key.Name || first.Name != left.Name || second.Name != right.Name
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int empty = Label();
            int skip = Label();
            int bad = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(1, 2, skip);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTupleCheck(1, 2, bad);

            // Keep the checked tuple intact across the call. Its fields are
            // used together only on the success continuation.
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            owner.EmitTuplePart(
                1,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                1,
                2,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);
            EmitColumnMatchFailure(
                bad,
                match,
                XRegisterTag,
                1
            );

            return true;
        }

        // Plan constructors from the single live leaf outwards. All siblings
        // must be compile-time constants so evaluation cannot reorder effects.
        private static int PlanSingleInputConstruction(Expr value, string input, List<Term?[]> steps)
        {
            if (value is Expr.Variable source && source.Name == input)
            {
                return 0;
            }

            if (value is Expr.List { Items: [var head], Tail: null })
            {
                int inner = PlanSingleInputConstruction(head, input, steps);
                steps.Add([]);

                return inner < 0 ? -1 : inner + ConsHeapWords;
            }

            if (value is not Expr.Tuple tuple)
            {
                return -1;
            }

            int words = -1;
            var fields = new Term?[tuple.Items.Count];
            for (int index = 0; index < fields.Length; index++)
            {
                if (TryFoldSourceConstant(tuple.Items[index], out var literal))
                {
                    fields[index] = literal;
                }
                else if (words >= 0 || (words = PlanSingleInputConstruction(tuple.Items[index], input, steps)) < 0)
                {
                    return -1;
                }
            }

            steps.Add(fields);

            return words < 0 ? -1 : words + fields.Length + 1;
        }

        private bool TryEmitConstructedListQuery(FunctionDefinition function)
        {
            var steps = new List<Term?[]>();
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable table, Erlang.Pattern.Variable key],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable spec, Value: var construction },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable plan] } source]
                            } mapper
                        },
                    Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.Variable rows, Right: var nil
                            }
                        } choice
                ]
                    }
                }]
                || !DistinctBindings(
                    table,
                    key,
                    spec,
                    result
                ) || arg.Name != table.Name || plan.Name != spec.Name
                || result.Name != rows.Name || !TryFoldSourceConstant(nil, out var end) || end is not Nil
                || !ReadBooleanBranches(choice, out var yes, out var no) || !TryFoldSourceConstant(yes, out var empty)
                || no is not Expr.Tuple { Items: [var tag, Expr.Variable nonempty] } || nonempty.Name != rows.Name
                || !TryFoldSourceConstant(tag, out var label) || !TryResolveOrdinaryCallTarget(source, out _)
                || !localFunctions.TryGetValue((mapper.Function, 1), out var helper)
                || !helper.IsRecursiveListMapper || !helper.HasProperListResult)
            {
                return false;
            }

            int words = PlanSingleInputConstruction(construction, key.Name, steps);
            if (words <= 0)
            {
                return false;
            }

            EmitFrameAllocation(2, 0, words);
            foreach (var fields in steps)
            {
                if (fields.Length == 0)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    continue;
                }

                owner.EmitTupleHeader(XRegisterTag, fields.Length, 1);
                foreach (var field in fields)
                {
                    if (field is null)
                    {
                        owner.Operand(XRegisterTag, 1);
                    }
                    else
                    {
                        owner.LiteralOperand(field);
                    }
                }
            }

            EmitBranchCall(source, location);
            Call(null, mapper.Function, 1);
            int some = Label();
            owner.Op(IsNil, LabelTag, some);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.EmitConstant(empty, 0);
            owner.EmitFrameReturn(0);
            Mark(some);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
