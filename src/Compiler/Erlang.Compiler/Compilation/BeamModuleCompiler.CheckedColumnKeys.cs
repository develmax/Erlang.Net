using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedColumnKeys(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case { Value: Expr.Variable source, Clauses: [_, _, .., var fallback] } decision
                }]
                || input.Name != source.Name || fallback is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal outer, Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable marker, Erlang.Pattern.Variable context, Erlang.Pattern.Variable value] },
                                Value: Expr.Variable actual
                            } match,
                        Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable checkedValue, var seed] } validate,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom status }],
                                    Body: Expr.Variable result
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: var fail }
                            ]
                            }
                    ]
                        }]
                    }
                }
                || !DistinctBindings(
                    input,
                    original,
                    context,
                    value
                ) || !IndependentVariables(
                    [],
                    input,
                    original,
                    marker,
                    context,
                    value,
                    any
                )
                || original.Name != actual.Name || checkedValue.Name != value.Name || result.Name != value.Name
                || !TryFoldSourceConstant(seed, out var initial) || !HasOrdinaryClosedTryTarget(validate)
                || !localFunctions[(validate.Function, 2)].Clauses.All(row => row.Body is Expr.Literal { Value: Atom }
                    || row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } self
                        && self.Function == validate.Function)
                || ReadSplitFailure(fail, context, value) is not { } reject || !NeverReturns(reject.Target, []))
            {
                return false;
            }

            Atom? common = null;
            Dictionary<Term, Atom> values = [];
            foreach (var arm in decision.Clauses.SkipLast(1))
            {
                if (arm is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable ignored, var closed] }],
                        Body: Expr.Literal { Value: Atom answer }
                    }
                    || common is not null && tag.Name != common.Name || ignored.Name == input.Name
                    || ReadClosedListPattern(closed) is not Cons list || !values.TryAdd(list, answer))
                {
                    return false;
                }

                common = tag;
            }

            // Dispatch visits larger heads first and nil last. Share the
            // return block at the last occurrence of each constant result.
            var branches = new Dictionary<Term, PrefixDispatch>();
            var labels = new Dictionary<Atom, int>();
            foreach (var group in values.GroupBy(row => row.Value))
            {
                var keys = group.Select(row => row.Key)
                    .OrderByDescending(k => k, Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true))).ToArray();
                Atom answer = group.Key;
                if (keys.Length < 2)
                {
                    branches.Add(keys[0], new PrefixDispatch(0, _ => owner.EmitLiteralReturn(answer)));
                    continue;
                }

                if (keys.Length == 2 && IsPrefix(keys[1], keys[0]))
                {
                    foreach (var key in keys)
                    {
                        branches.Add(key, new PrefixDispatch(0, _ => owner.EmitLiteralReturn(answer)) { Result = answer });
                    }

                    continue;
                }

                Func<int> target = () => labels[answer];
                labels.Add(answer, 0);
                foreach (var key in keys.SkipLast(1))
                {
                    branches.Add(key, new PrefixDispatch(0, _ => owner.Op(Jump, LabelTag, target())));
                }

                branches.Add(keys[^1], new PrefixDispatch(0, _ =>
                {
                    Mark(target());
                    owner.EmitLiteralReturn(answer);
                }));
            }

            int other = 0;
            if (PlanPrefixDispatch(
                branches,
                2,
                () => other,
                root: false,
                tail: 1
            ) is not { } plan)
            {
                return false;
            }

            foreach (var answer in labels.Keys.ToArray())
            {
                labels[answer] = Label();
            }

            other = Label();
            int failed = Label();
            int wrong = Label();
            EmitProjectionTest(IsTaggedTuple, 0, other);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.LiteralOperand(common!);
            owner.EmitTuplePart(0, 2, 1);
            plan.Emit(1);
            Mark(other);
            owner.EmitTupleCheck(0, 3, wrong);
            EmitFrameAllocation(1, 2);
            for (int field = 1; field <= 2; field++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, 2 - field);
            }

            owner.EmitConstant(initial, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(validate, location);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(status);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(outer.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(failed);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(reject.Reason);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(reject.Target, 2, location);
            Mark(wrong);
            owner.EmitLine(match.SourceLine == 0 ? location : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            static bool IsPrefix(Term left, Term right)
            {
                while (left is Cons a && right is Cons b && a.Head.Equals(b.Head))
                {
                    left = a.Tail;
                    right = b.Tail;
                }

                return left is Nil;
            }
        }
    }
}
