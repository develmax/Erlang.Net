using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSelectedPairMaps(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                                Value: Expr.Case { Value: Expr.Call test } decision
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Map { Base: null } inner },
                        Expr.Call { Arguments: [var first, Expr.Variable a, Expr.Variable b, Expr.Map { Base: null } outer] } consume]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    left,
                    right,
                    data
                ) || !MatchesVariables(test.Arguments, input)
                || !TryResolveOrdinaryCallTarget(test, out var predicate) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Tuple { Items: [Expr.Variable same, var nil] } || same.Name != input.Name || !IsNilExpression(nil)
                || no is not Expr.Tuple { Items: [var alternative, Expr.List { Tail: null } singleton] }
                || !MatchesVariables(singleton.Items, input) || !TryFoldSourceConstant(alternative, out var constant)
                || a.Name != left.Name || b.Name != right.Name || !TryFoldSourceConstant(first, out var prefix)
                || !TryResolveOrdinaryCallTarget(consume, out var target)
                || inner.Fields.Any(field => field.Exact) || ReadDirectMapFields(inner) is not { } fields
                || fields.Count != inner.Fields.Count || !fields.Values.Any(expression => expression is Expr.Variable))
            {
                return false;
            }

            var nested = new List<(Term Key, Term? Value)>();
            foreach (var (key, expression) in fields)
            {
                if (expression is Expr.Variable variable && variable.Name == input.Name)
                {
                    nested.Add((key, null));
                }
                else if (TryFoldSourceConstant(expression, out var literal))
                {
                    nested.Add((key, literal));
                }
                else
                {
                    return false;
                }
            }

            var projected = new List<(Atom Key, Term? Constant, int Register)>();
            var unique = new HashSet<Atom>();
            foreach (var field in outer.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || !unique.Add(key))
                {
                    return false;
                }
                if (field.Value is Expr.Variable variable && variable.Name == data.Name)
                {
                    projected.Add((key, null, 2));
                }
                else if (field.Value is Expr.List { Tail: null } list && MatchesVariables(list.Items, input))
                {
                    projected.Add((key, null, 3));
                }
                else if (TryFoldSourceConstant(field.Value, out var literal))
                {
                    projected.Add((key, literal, -1));
                }
                else
                {
                    return false;
                }
            }
            if (!projected.Any(field => field.Register == 2) || !projected.Any(field => field.Register == 3))
            {
                return false;
            }

            // Both branches return pairs with fresh destinations. Split their
            // elements at the merge, leaving only the original input in Y0.
            int direct = Label();
            int wrapped = Label();
            int merged = Label();
            int rejected = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(test with
            {
                Module = predicate
            }, location);
            EmitBooleanSelector(direct, wrapped, rejected);
            owner.EmitConstant(Nil.Value, 0);
            ReloadOutgoingY(0, 1);
            JumpTo(merged);
            Mark(wrapped);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.EmitConstant(constant, 1);
            Mark(merged);
            EmitMapInstruction(
                false,
                0,
                null,
                2,
                nested.Count,
                2
            );
            foreach (var (key, value) in nested)
            {
                owner.LiteralOperand(key);
                if (value is null)
                {
                    owner.Operand(YRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(value);
                }
            }

            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                3
            );
            EmitNewColumnMap(
                XRegisterTag,
                3,
                4,
                projected
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(prefix, 0);
            EmitProtectedProjectionTail(consume with
            {
                Module = target
            }, 1, at);
            EmitBinaryCaseFailure(decision, rejected, 0);

            return true;
        }
    }
}
