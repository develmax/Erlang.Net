using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReturningPairChoice(
            Expr.Case Decision,
            Expr.Call Query,
            Atom Success,
            Erlang.Pattern.Variable Bound,
            Expr Body,
            Atom Other
        );

        private static ReturningPairChoice? ReadReturningPairChoice(Expr expression, HashSet<string> bound)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call query,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable value]
                        }], Body: var body
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable reason]
                        }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable same] }
                    }]
                } choice
                || accepted.Name == rejected.Name || rejected.Name != tag.Name || reason.Name != same.Name
                || IsWildcard(reason) || bound.Contains(reason.Name) || !BindOnce(bound, value))
            {
                return null;
            }

            return new(
                choice,
                query,
                accepted,
                value,
                body,
                rejected
            );
        }

        private void EmitReturningPairChoice(
            ReturningPairChoice plan,
            int success,
            int other,
            int failure
        )
        {
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            var table = new[] { (plan.Success, success), (plan.Other, other) };
            EmitAtomMatrixSelection(1, failure, table.OrderBy(branch => branch.Item1, AtomDispatchOrder));
        }

        private bool TryEmitRetainedBinarySelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses.Count < 4
                || function.Clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var fallback }
                || !DistinctBindings(input)
                || ReadReturningPairChoice(fallback, new(StringComparer.Ordinal) { input.Name }) is not { } choice
                || choice.Query.Arguments is not [var conversion, var argument]
                || ReadProjectionChain(conversion, input.Name) is not { } chain
                || !TryFoldSourceConstant(argument, out var constant)
                || !TryResolveOrdinaryCallTarget(choice.Query, out var target)
                || choice.Body is not Expr.Tuple
                {
                    Items: [Expr.Literal outer, Expr.List
                    {
                        Tail: null, Items: [
                    Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable selected] }]
                    }]
                }
                || choice.Bound.Name != selected.Name)
            {
                return false;
            }

            var leaves = new List<UnaryBinaryLeaf>();
            Term? empty = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Guard is not null || ReadBinaryLiteral(row.Patterns[0]) is not { } bytes
                    || !TryFoldSourceConstant(row.Body, out var result))
                {
                    return false;
                }

                if (bytes.Length != 0)
                {
                    leaves.Add(new(bytes, result));
                }
                else if (empty is null)
                {
                    empty = result;
                }
                else
                {
                    return false;
                }
            }

            if (leaves.Count < 3 || leaves.Count >= FirstUnsqueezedClauseCount
                || ReadUnaryBinaryNode(leaves.ToArray(), 0) is not { } node)
            {
                return false;
            }

            int trie = empty is null ? 0 : Label();
            int restore = owner.nextLabel + node.LabelCount;
            StartRetainedMatch(restore + 1);
            if (empty is not null)
            {
                EmitBitMatchHeader(
                    1,
                    trie,
                    2,
                    0,
                    null
                );
                owner.EmitLiteralReturn(empty);
                Mark(trie);
            }

            EmitUnaryBinaryNode(node, 1, restore);
            Mark(Label());
            int direct = Label();
            int success = Label();
            int alternate = Label();
            int failed = Label();
            var at = Fallback(true, location);
            Mark(direct);
            at = Fallback(false, at);
            Mark(success);
            EmitOwnedRecordHeap(3 + ConsHeapWords + 3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(inner.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(outer.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(alternate);
            owner.EmitFrameReturn(0);
            Mark(failed);
            var fault = CaseSourceLocation(choice.Decision);
            EmitCaseEnd(fault == at ? null : fault);

            return true;

            BeamSourceLocation Fallback(bool opened, BeamSourceLocation previous)
            {
                EmitFrameAllocation(opened ? 2 : 1, 0);
                if (opened)
                {
                    RestoreRetainedMatch();
                }

                var current = EmitProjectionChain(chain, previous);
                owner.EmitConstant(constant, 1);
                current = EmitBranchCall(choice.Query with { Module = target }, current);
                EmitReturningPairChoice(
                    choice,
                    success,
                    alternate,
                    failed
                );

                return current;
            }
        }
    }
}
