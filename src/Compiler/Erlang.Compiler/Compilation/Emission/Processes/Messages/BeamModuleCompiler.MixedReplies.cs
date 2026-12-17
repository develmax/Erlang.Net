using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMixedReplyDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses.Count < 3 || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input] },
                    Erlang.Pattern.Variable ignored, var empty]
                } first || !IsEmptyListPattern(empty)
                || IsWildcard(input) || !IndependentVariables([ignored], input)
                || ReadReplyBranch(
                    first.Body,
                    input,
                    ignored,
                    true
                ) is not { } tuple)
                return false;

            var branches = new Dictionary<Atom, Action>();
            foreach (var clause in function.Clauses.Skip(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom name },
                        Erlang.Pattern.Variable caller, Erlang.Pattern.Variable state]
                    }
                    || IsWildcard(state) || !IndependentVariables([caller], state)
                    || ReadReplyBranch(
                        clause.Body,
                        state,
                        caller,
                        false
                    ) is not { } emit || !branches.TryAdd(name, emit))
                    return false;
            }

            int other = Label();
            EmitProjectionTest(IsTuple, 0, other);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                failure,
                TupleTypeBits
            );
            EmitProjectionTest(IsNil, 2, failure);
            tuple();
            Mark(other);
            var arms = branches.Keys.Order(Comparer<Atom>.Create(CompareAtoms)).Select(key => (Key: key, Target: Label())).ToArray();
            EmitAtomMatrixSelection(0, failure, arms);
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Target);
                branches[arm.Key]();
            }

            return true;
        }

        private Action? ReadReplyBranch(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable ignored,
            bool projected
        )
        {
            if (!projected && body is Expr.Tuple { Items: [_, .., Expr.Variable tail] } direct && input.Name == tail.Name)
            {
                var prefix = new List<Term>();
                foreach (var value in direct.Items.SkipLast(1))
                {
                    if (!TryFoldSourceConstant(value, out var constant))
                        return null;

                    prefix.Add(constant);
                }

                return () =>
                {
                    EmitOwnedRecordHeap(direct.Items.Count + 1, 3);
                    owner.EmitTupleHeader(XRegisterTag, direct.Items.Count);
                    foreach (var item in prefix)
                        owner.LiteralOperand(item);

                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(Return);
                };
            }

            Expr.Call call;
            Term marker;
            Term? suffix = null;
            if (body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable last] },
                        Value: Expr.Call pair
                    },
                    Expr.Tuple { Items: [Expr.Literal label, Expr.Variable a, Expr.Variable b] }]
                }
                && DistinctBindings(input, first, last) && first.Name != ignored.Name && last.Name != ignored.Name
                && a.Name == first.Name && b.Name == last.Name && HasFixedTupleCallResult(pair, 2))
            {
                call = pair;
                marker = label.Value;
            }
            else
            {
                Expr? assigned = null;
                if (body is Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call produce },
                    Expr.Tuple { Items: [_, Expr.Variable result, _] } output]
                    }
                    && DistinctBindings(input, bound) && ignored.Name != bound.Name && result.Name == bound.Name)
                {
                    assigned = produce;
                    body = output;
                }

                if (body is not Expr.Tuple { Items: [Expr.Literal key, var middle, var end] }
                    || (assigned ?? middle) is not Expr.Call single || !TryFoldSourceConstant(end, out var final))
                    return null;

                suffix = final;
                marker = key.Value;
                call = single;
            }

            if (call.Arguments is not [Expr.Variable source, ..] || source.Name != input.Name || !TryResolveOrdinaryCallTarget(call, out _))
                return null;

            var args = new List<Term>();
            foreach (var arg in call.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(arg, out var value))
                    return null;

                args.Add(value);
            }

            return () =>
            {
                EmitFrameAllocation(projected ? 1 : 3, 0);
                if (projected)
                    owner.EmitTuplePart(0, 1, 0);
                else if (args.Count > 1)
                    owner.MoveToX0(XRegisterTag, 2);

                for (int i = args.Count - 1; i >= 0; i--)
                    owner.EmitConstant(args[i], i + 1);

                if (!projected && args.Count <= 1)
                    owner.MoveToX0(XRegisterTag, 2);

                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(4, 1);
                if (suffix is null)
                {
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 0);
                }

                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, suffix is null ? 1 : 0);
                if (suffix is null)
                    owner.Operand(XRegisterTag, 0);
                else
                    owner.LiteralOperand(suffix);

                owner.EmitFrameReturn(0);
            };
        }
    }
}
