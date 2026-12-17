using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep the enclosing tuple intact through the call consuming its alias.
        // When both inner fields cross that call, retain the carrier and extract
        // them afterwards. A computed field instead forces early projection.
        private sealed record AliasedProjection(
            Atom Tag,
            Atom Carrier,
            Expr.Call Prefix,
            Expr.Call Finish,
            Term Head,
            Expr.Call? Length,
            Term? Last
        );

        private AliasedProjection? ReadAliasedProjection(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, AliasPattern
                    {
                        Left: Erlang.Pattern.Variable whole, Right: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom carrier }, Erlang.Pattern.Variable field,
                        Erlang.Pattern.Variable data]
                            }, ..]
                        } tuple
                    }],
                    Body: Expr.List
                    {
                        Tail: null, Items: [Expr.Call
                        {
                            Arguments: [Expr.Literal head,
                    Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.List
                                {
                                    Tail: null, Items: [
                        Expr.Literal first, Expr.Variable used, ..]
                                } list, Right: Expr.Call prefix
                            }]
                        } finish]
                    }
                }
                || !carrier.Equals(first.Value) || field.Name != used.Name || !MatchesVariables(prefix.Arguments, key, whole)
                || !TryResolveOrdinaryCallTarget(prefix, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !DistinctBindings(
                    key,
                    whole,
                    field,
                    data
                ))
            {
                return null;
            }

            if (tuple.Items.Count == 2 && list.Items is [_, _, Expr.Call { Function: AutoImportNames.Length } length]
                && owner.ResolvesErlangBif(length) && MatchesVariables(length.Arguments, data))
            {
                return new(
                    tag,
                    carrier,
                    prefix,
                    finish,
                    head.Value,
                    length,
                    null
                );
            }

            if (tuple.Items is [_, _, Erlang.Pattern.Variable item] && DistinctBindings(
                key,
                whole,
                field,
                data,
                item
            )
                && list.Items is [_, _, Expr.Variable second, Expr.Variable third, Expr.Literal last]
                && second.Name == data.Name && third.Name == item.Name)
            {
                return new(
                    tag,
                    carrier,
                    prefix,
                    finish,
                    head.Value,
                    null,
                    last.Value
                );
            }

            return null;
        }

        private bool TryEmitAliasedProjection(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not [var first, var second]
                || ReadAliasedProjection(first) is not { Length: not null } small
                || ReadAliasedProjection(second) is not { Last: not null } large)
            {
                return false;
            }

            int triple = Label();
            int pair = Label();
            owner.EmitTupleArityDispatch(failure, [(2, pair), (3, triple)], 1);
            EmitRow(large, triple);
            EmitRow(small, pair);

            return true;

            void EmitRow(AliasedProjection row, int target)
            {
                Mark(target);
                owner.EmitTuplePart(1, 0, 2);
                if (row.Last != null)
                {
                    owner.EmitTuplePart(1, 2, 3);
                }

                owner.EmitAtomTest(2, row.Tag.Name, failure);
                owner.EmitTuplePart(1, 1, 2);
                EmitDetailRecordTest(
                    2,
                    3,
                    row.Carrier,
                    failure
                );
                var at = location;
                if (row.Length is { } length)
                {
                    owner.EmitTuplePart(2, 1, 3);
                    owner.EmitTuplePart(2, 2, 2);
                    owner.EmitArithmeticLine(length.SourceLine, ref at);
                    EmitUnaryGc(length.Function, 4);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 2);
                }

                EmitFrameAllocation(4, 2);
                SaveOutgoingX(row.Length is null ? 2 : 3, 0);
                SaveOutgoingX(row.Length is null ? 3 : 2, 1);
                at = EmitBranchCall(row.Prefix, at);
                EmitOwnedRecordHeap(ConsHeapWords * (row.Last is null ? 3 : 5), 1);
                if (row.Last is { } last)
                {
                    owner.EmitTuplePart(
                        0,
                        1,
                        1,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        0,
                        2,
                        2,
                        YRegisterTag
                    );
                    EmitBranchCons(() => owner.LiteralOperand(last), 0, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                }
                else
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                }

                EmitBranchCons(() => owner.LiteralOperand(row.Carrier), 0, 1);
                EmitRangeTrim(2, 0);
                EmitSingletonResult(row.Head, row.Finish, at);
            }
        }

        private void EmitSingletonResult(Term argument, Expr.Call call, BeamSourceLocation at)
        {
            owner.EmitConstant(argument, 0);
            EmitBranchCall(call, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(0);
        }

        private bool TryEmitProjectedAliasSelection(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom selector }, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom carrier }, Erlang.Pattern.Literal { Value: Atom small },
                            Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable x], Tail: { } ignored }] }]
                        }]
                    }],
                    Body: Expr.List
                    {
                        Tail: null, Items: [Expr.Call
                        {
                            Arguments: [Expr.Literal head,
                            Expr.List { Tail: null, Items: [Expr.Variable used] }]
                        } one]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal expected, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal match, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal prefix, Erlang.Pattern.Literal { Value: Atom large },
                            Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }]
                        }]
                    }],
                    Body: Expr.List
                    {
                        Tail: null, Items: [Expr.Call
                        {
                            Arguments: [Expr.Literal other,
                            Expr.List { Tail: null, Items: [Expr.Variable left, Expr.Variable right] }]
                        } two]
                    }
                },
                { Guard: null, Patterns: [var skip, var any], Body: var fallback }]
                || !selector.Equals(expected.Value) || !tag.Equals(match.Value) || !carrier.Equals(prefix.Value)
                || CompareAtoms(small, large) >= 0 || IsWildcard(x) || !IsWildcard(ignored) || used.Name != x.Name
                || !DistinctBindings(a, b) || left.Name != a.Name || right.Name != b.Name
                || !IsWildcard(skip) || !IsWildcard(any) || !AttributeLiteral.TryNormalizeConstant(fallback, out var empty)
                || !TryResolveOrdinaryCallTarget(one, out _) || !TryResolveOrdinaryCallTarget(two, out _)
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) => caller.Clauses.Any(clause =>
                    ReadAliasedProjection(clause) is { } row && ReferenceEquals(row.Prefix, call)
                    && (row.Last is not null || tag.Equals(row.Tag)))
                ))
            {
                return false;
            }

            // All incoming aliases are tuples, and all pairs have this tag.
            // Neither fact holds for the payload or the list elements.
            int pair = Label();
            int single = Label();
            int miss = Label();
            owner.EmitAtomTest(0, selector.Name, miss);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 1, 0);
            EmitDetailRecordTest(
                0,
                3,
                carrier,
                miss
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomSelection(
                1,
                miss,
                small.Name,
                single,
                large.Name,
                pair
            );
            Mark(pair);
            for (int input = 0; input < 2; input++)
            {
                owner.EmitNonemptyList(input, miss);
                owner.Op(GetTail, XRegisterTag, input);
                owner.Operand(XRegisterTag, 1);
            }

            EmitProjectionTest(IsNil, 1, miss);
            EmitFrameAllocation(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitSingletonResult(other.Value, two, location);
            Mark(single);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(1, miss);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitProjectionTest(IsNil, 0, miss);
            EmitFrameAllocation(2, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitSingletonResult(head.Value, one, location);
            Mark(miss);
            owner.EmitConstant(empty, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
