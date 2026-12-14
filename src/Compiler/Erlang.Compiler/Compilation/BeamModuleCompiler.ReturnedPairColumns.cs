using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class ReturnedPairColumns
        {
            internal readonly HashSet<string> Scalars = new(StringComparer.Ordinal);
            internal readonly HashSet<string> Tags = new(StringComparer.Ordinal);
            internal int First;
            internal int Second;
        }

        // Accumulate column joins over the normal returns of a local call.
        // A back edge contributes no new constants. An unknown return or
        // tuple width cancels the entire fact, even in a fallback arm.
        private ReturnedPairColumns? ReadReturnedPairColumns(Expr.Call root)
        {
            var visited = new HashSet<(string, int)>();
            var columns = new ReturnedPairColumns();

            return Visit(root) && columns.First != 0 ? columns : null;

            bool Visit(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Block block:
                        return Visit(block.Body);
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        return Visit(sequence.Items[^1]);
                    case Expr.Case decision:
                        return decision.Clauses.All(row => Visit(row.Body));
                    case Expr.If conditional:
                        return conditional.Clauses.All(row => Visit(row.Body));
                    case Expr.Literal { Value: Atom scalar }:
                        columns.Scalars.Add(scalar.Name);

                        return true;
                    case Expr.Tuple { Items: [var left, var right] }:
                        if (left is Expr.Literal { Value: Atom tag })
                        {
                            columns.First |= AtomTypeBits;
                            columns.Tags.Add(tag.Name);
                        }
                        else if (IsInteger(left))
                            columns.First |= IntegerTypeBits;
                        else
                            return false;

                        if (IsInteger(right))
                            columns.Second |= IntegerTypeBits;
                        else if (right is Expr.Call
                        {
                            Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Map,
                            Arguments: [_, Expr.List { Items.Count: > 0 }]
                        })
                            columns.Second |= ConsTypeBits;
                        else
                            return false;

                        return true;
                    case Expr.Call { Module: null, DynamicRemote: false } local:
                        var key = (local.Function, local.Arguments.Count);

                        return localFunctions.TryGetValue(key, out var target) && !owner.IsDeclaredNative(key)
                            && (!visited.Add(key) || target.Clauses.All(row => Visit(row.Body)));
                    default:
                        return false;
                }
            }

            bool IsInteger(Expr e) => e switch
            {
                Expr.Literal { Value: Integer } => true,
                Expr.Call { Function: AutoImportNames.ListToInteger or AutoImportNames.BinaryToInteger, Arguments.Count: 1 or 2 } call =>
                    owner.ResolvesErlangBif(call),
                Expr.Binary { Operator: ErlangOperators.Multiply or ErlangOperators.Plus or ErlangOperators.Minus } op =>
                    IsInteger(op.Left) && IsInteger(op.Right),
                Expr.Unary { Operator: ErlangOperators.Minus or ErlangOperators.Plus } unary => IsInteger(unary.Operand),
                _ => false
            };
        }

        private bool HasForwardedRecordInput(FunctionDefinition function, int index, Expr.RecordAccess field)
        {
            var active = new HashSet<(string, int, int)>();

            return Forwarded(function, index);

            bool Forwarded(FunctionDefinition target, int position)
            {
                var key = (target.Name, target.Arity, position);
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !active.Add(key))
                    return false;

                bool result = HasDominatingRecordRead(target, position, field) || HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments[position] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard
                        || caller.Clauses is not [var row] || !HasUnshadowedInvocation(row, call))
                        return false;

                    for (int i = 0; i < row.Patterns.Count; i++)
                        if (row.Patterns[i] is Erlang.Pattern.Variable parameter && input.Name == parameter.Name)
                            return Forwarded(caller, i);

                    return false;
                }
                );
                active.Remove(key);

                return result;
            }
        }

        private bool TryEmitReturnedPairDispatch(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable record, Erlang.Pattern.Variable input,
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable extra], Body: Expr.Case
                        {
                            Value: Expr.Call read, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom scalar }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.RecordAccess { Value: Expr.Variable source } field] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable value]
                                }], Body: Expr.Call special
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable left,
                                Erlang.Pattern.Variable right]
                                }], Body: Expr.Call other
                            }]
                        }
                    }]
                || !DistinctBindings(
                    first,
                    record,
                    input,
                    state,
                    extra,
                    value
                ) || !DistinctBindings(
                    first,
                    record,
                    input,
                    state,
                    extra,
                    left,
                    right
                )
                || !MatchesVariables(read.Arguments, input) || record.Name != source.Name || !MatchesVariables(
                    special.Arguments,
                    first,
                    record,
                    value
                )
                || !MatchesVariables(
                    other.Arguments,
                    first,
                    record,
                    left,
                    right,
                    state,
                    extra
                )
                || !new[] { read, special, other }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || ReadReturnedPairColumns(read) is not { } columns || !columns.Scalars.SetEquals([scalar.Name]) || !columns.Tags.Contains(tag.Name)
                || !HasForwardedRecordInput(function, 1, field))
                return false;

            int regular = Label();
            int fallback = Label();
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(read, location);
            owner.Op(IsTuple, LabelTag, fallback);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, regular);
            owner.EmitTypedRegister(1, columns.First);
            owner.LiteralOperand(tag);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(special, 4, at);
            Mark(regular);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 5);
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(other, 4, at);
            Mark(fallback);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTuplePart(
                2,
                field.Index,
                0,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(reply.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(4);

            return true;
        }

        private bool HasForwardedPairColumns(FunctionDefinition function, Atom low, Atom high)
        {
            // Follow both coordinates together. Successful arithmetic only
            // proves an integer once nonnumeric alternatives are excluded.
            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, invoke) =>
            {
                if (invoke.Arguments is not [Expr.Variable a, Expr.Variable b, _] || caller.Clauses is not [var row]
                    || !HasUnshadowedInvocation(row, invoke))
                    return false;

                var patterns = row.Patterns.ToArray();
                int i = Array.FindIndex(patterns, p => p is Erlang.Pattern.Variable x && !IsWildcard(x) && x.Name == a.Name);
                int j = Array.FindIndex(patterns, p => p is Erlang.Pattern.Variable y && !IsWildcard(y) && y.Name == b.Name);
                if (i < 0 || j < 0 || i == j || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                    return false;

                return HasOnlyLocalCalls(
                    caller,
                    caller.Arity,
                    (outer, call) =>
                {
                    if (outer.Clauses is not [{ Body: Expr.Case { Value: Expr.Call producer, Clauses: var branches } }]
                        || producer.Arguments.Any(arg => arg is not Expr.Variable)
                        || call.Arguments[i] is not Expr.Variable first || call.Arguments[j] is not Expr.Variable second
                        || !branches.Any(branch => ReferenceEquals(branch.Body, call)
                            && branch.Patterns is [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }]
                            && left.Name == first.Name && right.Name == second.Name && DistinctBindings(left, right))
                        || ReadReturnedPairColumns(producer) is not { } columns)
                        return false;

                    var excluded = branches.TakeWhile(branch => !ReferenceEquals(branch.Body, call)).Where(branch =>
                        branch is
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom },
                            Erlang.Pattern.Variable]
                            }]
                        }).Select(branch => (Erlang.Pattern.Tuple)branch.Patterns[0]);
                    foreach (var tuple in excluded)
                        if (tuple.Items[1] is Erlang.Pattern.Variable item && (IsWildcard(item)
                            || outer.Clauses[0].Patterns.All(p => p is Erlang.Pattern.Variable input && input.Name != item.Name)))
                            columns.Tags.Remove(((Atom)((Erlang.Pattern.Literal)tuple.Items[0]).Value).Name);

                    return columns.Tags.SetEquals([low.Name, high.Name]) && columns.First == (AtomTypeBits | IntegerTypeBits)
                        && columns.Second == (IntegerTypeBits | ConsTypeBits);
                }
                );
            }
            );
        }

        private bool TryEmitProjectedPairArithmetic(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom low }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable unused],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Multiply, Left: var coefficient,
                            Right: Expr.Variable operand
                        } multiply]
                    } scale
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom high }, Erlang.Pattern.Variable b, Erlang.Pattern.Variable data],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Minus,
                            Left: Expr.RecordAccess { Value: Expr.Variable source } field, Right: Expr.Variable position
                        } subtract]
                    } bound
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, Erlang.Pattern.Variable ignored],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable end, Right: Expr.Variable start
                            } delta,
                            Right: Expr.Literal { Value: Integer offset }
                        } plus]
                    } span
                }]
                || low.Equals(high) || !DistinctBindings(a) || !IndependentVariables([unused], a) || !DistinctBindings(b, data)
                || !DistinctBindings(left, right) || !IndependentVariables([ignored], left, right) || a.Name != operand.Name || b.Name != position.Name
                || data.Name != source.Name || start.Name != left.Name || end.Name != right.Name
                || !TryFoldSourceConstant(coefficient, out var factor) || factor is not Integer
                || !new[] { scale, bound, span }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasForwardedPairColumns(function, low, high))
                return false;

            int project = Label();
            int times = Label();
            int between = Label();
            int bad = Label();
            EmitAtomMatrixSelection(
                0,
                between,
                new[] { (low, times), (high, project) }
                .OrderBy(pair => pair.Item1, Comparer<Atom>.Create(CompareAtoms)),
                AtomTypeBits | IntegerTypeBits
            );
            Mark(project);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                2,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(2, field.Index, 0);
            var at = location;
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(1, IntegerTypeBits | ConsTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(bound, at);
            Mark(times);
            at = location;
            owner.EmitArithmeticLine(multiply.SourceLine, ref at);
            EmitCheckedArithmetic(multiply.Operator, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits | ConsTypeBits);
            owner.LiteralOperand(factor);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(scale, at);
            Mark(between);
            at = location;
            owner.EmitArithmeticLine(delta.SourceLine, ref at);
            EmitCheckedArithmetic(delta.Operator, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits | ConsTypeBits);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.EmitArithmeticLine(plus.SourceLine, ref at);
            EmitCheckedArithmetic(plus.Operator, 1);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(span, at);
            Mark(bad);
            if (field.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(field.PreprocessorFile ?? location.File, field.SourceLine));

            owner.Op(BadRecord, XRegisterTag, 2);

            return true;
        }
    }
}
