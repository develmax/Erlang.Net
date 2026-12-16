using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasListStack(FunctionDefinition function, int parameter)
        {
            bool seed = false;
            var visited = new HashSet<(string, int, int)>();

            return Verify(function, parameter) && seed;

            bool Verify(FunctionDefinition target, int index)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }
                if (!visited.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    var input = call.Arguments[index];
                    while (input is Expr.List { Tail: { } tail })
                    {
                        input = tail;
                    }
                    if (input is Expr.List { Tail: null } || IsNilExpression(input))
                    {
                        seed = true;

                        return true;
                    }

                    if (input is not Expr.Variable forwarded
                        || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } entry)
                    {
                        return false;
                    }

                    int source = FindAtomParameter(entry.Patterns, forwarded.Name);

                    return source >= 0 && Verify(caller, source);
                }
                );
            }
        }

        private Action? PlanSplitAccumulator(Clause clause, bool empty, Integer marker)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer head }],
                        Tail: Erlang.Pattern.Variable rest
                    }, var state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Value: Expr.Call { Arguments: [Expr.Variable remaining, var initial] } scan
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call convert },
                        Expr.Tuple { Items: [Expr.Tuple { Items: [.., Expr.Variable result] } inner, Expr.Variable suffix] }]
                    }
                }
                || !marker.Equals(head) || !DistinctBindings(
                    rest,
                    left,
                    right,
                    value
                ) || remaining.Name != rest.Name
                || suffix.Name != right.Name || !MatchesVariables(convert.Arguments, left) || result.Name != value.Name
                || !TryResolveOrdinaryCallTarget(scan, out _) || !ProvesCursorResult(scan, [], 2)
                || !(TryResolveOrdinaryCallTarget(convert, out _)
                    || convert is { Function: AutoImportNames.ListToFloat, DynamicRemote: false } && owner.ResolvesErlangBif(convert)))
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var field in inner.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(field, out var literal))
                {
                    return null;
                }
                prefix.Add(literal);
            }

            Action setup;
            if (empty && IsEmptyListPattern(state) && AttributeLiteral.TryNormalizeConstant(initial, out var seed))
            {
                setup = () => owner.EmitConstant(seed, 1);
            }
            else if (!empty && state is Erlang.Pattern.Variable accumulator && DistinctBindings(
                rest,
                accumulator,
                left,
                right,
                value
            )
                && initial is Expr.Binary { Operator: ErlangOperators.Append, Left: var literal, Right: Expr.Variable previous }
                && previous.Name == accumulator.Name && AppendPrefix(literal) is [Expr.Literal item])
            {
                setup = () => EmitBranchCons(() => owner.LiteralOperand(item.Value), 1, 1);
            }
            else
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(4, 1, empty ? 0 : ConsHeapWords);
                EmitFrameInitialization(0, 1);
                setup();
                owner.MoveToX0(XRegisterTag, 3);
                var at = EmitBranchCall(scan, location);
                owner.EmitTuplePart(0, 0, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(convert, at);
                EmitOwnedRecordHeap(inner.Items.Count + 1 + 3, 1);
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, inner.Items.Count);
                foreach (var item in prefix)
                {
                    owner.LiteralOperand(item);
                }
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(1);
            };
        }

        private Action? PlanAccumulatorPrefix(FunctionDefinition function, Clause[] rows)
        {
            if (function.Arity != 2 || rows is not [
                { Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer marker }] }, _] },
                    _, { Guard: Expr.Binary }]
                || !HasListStack(function, 1)
                || PlanSplitAccumulator(rows[0], true, marker) is not { } empty
                || PlanSplitAccumulator(rows[1], false, marker) is not { } nonempty)
            {
                return null;
            }

            return () =>
            {
                int other = Label();
                int more = Label();
                owner.Op(ExactEqualTest, LabelTag, more);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(marker);
                owner.Op(IsNil, LabelTag, other);
                owner.EmitTypedRegister(1, ProperListTypeBits);
                empty();
                Mark(other);
                nonempty();
                Mark(more);
            };
        }
    }
}
