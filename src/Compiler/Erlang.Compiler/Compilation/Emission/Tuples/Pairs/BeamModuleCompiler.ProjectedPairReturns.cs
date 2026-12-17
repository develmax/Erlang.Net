using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedPairArm(
            Atom Tag,
            int Width,
            Erlang.Pattern.Variable Item,
            Erlang.Pattern.Variable? Alias,
            Expr Body
        )
        {
            internal bool Preserves(Expr value) => Width == 2 && value is Expr.Variable reference
                && Alias is not null && reference.Name == Alias.Name;

            internal bool Projects => Body is Expr.Tuple { Items: [Expr.Literal kind, Expr.Variable payload] }
                && kind.Value.Equals(Tag) && payload.Name == Item.Name && !IsWildcard(Item);

            internal bool Identity => Preserves(Body) || Width == 2 && Projects;
        }

        private static ProjectedPairArm? ReadProjectedPairArm(Clause row, params Erlang.Pattern.Variable[] visible)
        {
            if (row is not { Guard: null, Patterns: [var pattern] })
            {
                return null;
            }

            Erlang.Pattern.Variable? alias = null;
            if (pattern is AliasPattern compound)
            {
                if (!TryReadPatternAlias(compound, out var name, out var shape) || IsWildcard(name))
                {
                    return null;
                }

                pattern = shape;
                alias = name;
                visible = [.. visible, name];
            }

            if (pattern is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field, ..
                ]
                } tuple
                || !IndependentVariables(tuple.Items.Skip(1), visible))
            {
                return null;
            }

            return new ProjectedPairArm(
                tag,
                tuple.Items.Count,
                field,
                alias,
                row.Body
            );
        }

        // Every successful source clause must either retain its checked
        // pair, or project a larger tuple to a new pair of the same tag.
        private bool ReturnsProjectedPairs(Expr.Call producer, Atom first, Atom second)
        {
            if (!HasOrdinaryClosedTryTarget(producer) || first.Equals(second)
                || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            var target = localFunctions[(producer.Function, producer.Arguments.Count)];
            foreach (var row in target.Clauses)
            {
                if (row.Body is not Expr.Case { Value: Expr.Call initial, Clauses.Count: > 0 } choice
                    || !IndependentVariables(row.Patterns) || !MatchesVariables(initial.Arguments, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                foreach (var branch in choice.Clauses)
                {
                    if (ReadProjectedPairArm(branch, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()) is not { } arm
                        || !arm.Tag.Equals(first) && !arm.Tag.Equals(second) || !(arm.Identity || arm.Projects))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private sealed record WrappedPairConversion(
            Atom Tag,
            Term Parameter,
            Expr.Call Start,
            Expr.Call[] Following
        );

        private WrappedPairConversion? ReadWrappedPairConversion(Expr result, Erlang.Pattern.Variable input)
        {
            if (IsWildcard(input) || result is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var expression] })
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            while (expression is Expr.Call { Arguments: [var child] } unary)
            {
                if (!BindActionCall(ref unary))
                {
                    return null;
                }

                calls.Add(unary);
                expression = child;
            }

            if (expression is not Expr.Call { Arguments: [var option, Expr.List { Tail: null, Items: [Expr.Variable field] }] } start
                || field.Name != input.Name || !TryFoldSourceConstant(option, out var parameter) || !BindActionCall(ref start))
            {
                return null;
            }

            calls.Reverse();

            return new WrappedPairConversion(
                tag,
                parameter,
                start,
                calls.ToArray()
            );
        }

        private void EmitWrappedPairConversion(WrappedPairConversion plan, int slots)
        {
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                1
            );
            if (slots > 0)
            {
                EmitRangeTrim(slots, 0);
            }

            owner.EmitConstant(plan.Parameter, 0);
            var at = EmitBranchCall(plan.Start, default);
            foreach (var step in plan.Following)
            {
                at = EmitBranchCall(step, at);
            }

            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(plan.Tag, 0);
            owner.EmitFrameReturn(0);
        }

        private bool TryEmitProjectedPairReturns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: var guard,
                    Body: Expr.Case { Value: Expr.Call read, Clauses: [var a, var b] } choice
                } entry]
                || IsWildcard(input) || !MatchesVariables(read.Arguments, input) || !BindActionCall(ref read)
                || ReadProjectedPairArm(a, input) is not { } left || ReadProjectedPairArm(b, input) is not { Width: 2 } right
                || left.Tag.Equals(right.Tag))
            {
                return false;
            }

            var precondition = ReadEntryTypeGuard(entry, guard);
            if (guard is not null && precondition is null)
            {
                return false;
            }

            if (left.Width == 2 && left.Body is Expr.Sequence { Items: [Expr.Call notify, var kept] }
                && left.Preserves(kept) && right.Identity && MatchesVariables(notify.Arguments, left.Item)
                && !IsWildcard(left.Item) && ReturnsProjectedPairs(read, left.Tag, right.Tag))
            {
                if (IsDirectStateBif(notify, AutoImportNames.Unlink, left.Item.Name))
                {
                    notify = notify with
                    {
                        Module = ErlangModuleNames.Module
                    };
                }
                else if (!BindActionCall(ref notify))
                {
                    return false;
                }

                int unchanged = Label();
                Enter(1);
                owner.EmitTuplePart(0, 0, 1);
                SaveOutgoingX(0, 0);
                owner.EmitAtomTest(1, left.Tag.Name, unchanged);
                owner.EmitTuplePart(0, 1, 0);
                EmitBranchCall(notify, CallLocation(read, location));
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(unchanged);
                owner.EmitFrameReturn(1);

                return true;
            }

            var convert = ReadWrappedPairConversion(right.Body, right.Item);
            if (!(left.Identity || left.Width > 2 && left.Projects)
                || !right.Identity && (convert is null || left.Width != 2))
            {
                return false;
            }

            int invalid = Label();
            int keep = Label();
            int rewrite = left.Width > 2 || convert is not null ? Label() : keep;
            Enter(0);
            if (left.Width > 2)
            {
                owner.EmitTupleArityDispatch(invalid, [(2, keep), (left.Width, rewrite)]);
                Mark(rewrite);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, left.Tag.Name, invalid);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitMatchedPair(left.Tag, 0);
                owner.EmitFrameReturn(0);
                Mark(keep);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, right.Tag.Name, invalid);
                owner.EmitFrameReturn(0);
            }
            else
            {
                owner.EmitTupleCheck(0, 2, invalid);
                owner.EmitTuplePart(0, 0, 1);
                EmitLiteralBranches(
                    1,
                    invalid,
                    (left.Tag, keep),
                    (right.Tag, rewrite)
                );
                Mark(keep);
                owner.EmitFrameReturn(0);
                if (convert is not null)
                {
                    Mark(rewrite);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitWrappedPairConversion(convert, 0);
                }
            }

            Mark(invalid);
            var source = CaseSourceLocation(choice);
            EmitCaseEnd(convert is null && source == CallLocation(read, location) ? null : source);

            return true;

            void Enter(int slots)
            {
                if (precondition is { } type)
                {
                    EmitProjectionTest(type.Opcode, 0, failure);
                }

                EmitFrameAllocation(1, slots);
                if (slots > 0)
                {
                    EmitFrameInitialization(0, slots);
                }

                EmitBranchCall(read, location);
            }
        }
    }
}
