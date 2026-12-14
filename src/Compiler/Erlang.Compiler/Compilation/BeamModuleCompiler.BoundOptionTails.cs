using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundOptionTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Patterns: [.., Erlang.Pattern.Literal { Value: Atom key }] } first,
                { Patterns: [.., Erlang.Pattern.Variable] } second])
                return false;

            (Expr.Call Call, List<Term> Arguments)? ReadBoundTail(Clause row)
            {
                if (row.Guard is not null || row.Body is not Expr.Sequence { Items: [Expr.Match, .., Expr.Call call] } block
                    || !TryResolveOrdinaryCallTarget(call, out _) || call.Arguments.Count < row.Patterns.Count
                    || call.Arguments.Count >= FirstReservedXRegister || !IndependentVariables(row.Patterns.OfType<Erlang.Pattern.Variable>())
                    || !row.Patterns.SkipLast(1).All(field => field is Erlang.Pattern.Variable))
                    return null;

                var incoming = row.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings(incoming) || !MatchesVariables(call.Arguments.Take(incoming.Length).ToArray(), incoming))
                    return null;

                var names = row.Patterns.OfType<Erlang.Pattern.Variable>().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                var values = new Dictionary<string, Term>(StringComparer.Ordinal);
                foreach (var item in block.Items.SkipLast(1))
                {
                    if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var expression }
                        || IsWildcard(binding) || !names.Add(binding.Name) || !Closed(expression, out var literal))
                        return null;

                    values.Add(binding.Name, literal);
                }

                var outgoing = new List<Term>();
                foreach (var expression in call.Arguments.Skip(incoming.Length))
                {
                    if (!Closed(expression, out var constant))
                        return null;

                    outgoing.Add(constant);
                }

                return (call, outgoing);

                bool Closed(Expr expression, out Term value)
                {
                    value = Nil.Value;

                    return LocalFunctionEntries.Walk(expression).All(item => item is Expr.Tuple or Expr.List or Expr.Variable or Expr.Literal)
                        && TryFoldSourceConstant(SubstituteHelperOperandConstants(expression, values), out value);
                }
            }

            if (ReadBoundTail(first) is not { } yes || ReadBoundTail(second) is not { } no)
                return false;

            int otherwise = Label();
            owner.EmitAtomTest(function.Arity - 1, key.Name, otherwise);
            Emit(yes);
            Mark(otherwise);
            Emit(no);

            return true;

            void Emit((Expr.Call Call, List<Term> Arguments) arm)
            {
                for (int i = arm.Arguments.Count - 1; i >= 0; i--)
                    owner.EmitConstant(arm.Arguments[i], function.Arity - 1 + i);

                EmitPreparedTail(arm.Call, location);
            }
        }

        private bool TryEmitNestedOptionRetry(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second,
                    Erlang.Pattern.Variable option], Body: Expr.Case
                    {
                        Value: Expr.Call probe, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom failure },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal expected] }]
                            }],
                            Body: Expr.Call retry
                        },
                        {
                            Guard: Expr.GuardAlternatives tests, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal repeated,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, var ignored] }]
                            }], Body: Expr.Call alternative
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable original }]
                    }
                    }]
                || !DistinctBindings(
                    first,
                    second,
                    option,
                    name
                ) || !DistinctBindings(
                    first,
                    second,
                    option,
                    other
                )
                || !IsWildcard(ignored) || !failure.Equals(repeated.Value) || original.Name != other.Name
                || !MatchesVariables(probe.Arguments, first) || !TryResolveOrdinaryCallTarget(probe, out _)
                || ReadUpdatedCall(retry, first) is not { } primary || ReadUpdatedCall(alternative, second) is not { } fallback)
                return false;

            var allowed = new SortedSet<Atom>(MapKeyOrder);
            foreach (var test in tests.Items)
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable input, Right: Expr.Literal { Value: Atom accepted }
                    } || input.Name != name.Name)
                    return false;

                allowed.Add(accepted);
            }

            if (allowed.Count < 2)
                return false;

            int more = Label();
            int accept = Label();
            int keep = Label();
            EmitFrameAllocation(function.Arity, function.Arity);
            for (int i = function.Arity - 1; i >= 0; i--)
                SaveOutgoingX(i, function.Arity - 1 - i);

            var at = EmitBranchCall(probe, location);
            EmitDetailRecordTest(
                0,
                2,
                failure,
                keep
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                keep
            );
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitAtomTest(2, tag.Name, more);
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected.Value);
            EmitUpdated(retry, primary, 2);
            Mark(more);
            EmitAtomMatrixSelection(2, keep, allowed.Select(atom => (atom, accept)));
            Mark(accept);
            EmitUpdated(alternative, fallback, 1);
            Mark(keep);
            owner.EmitFrameReturn(function.Arity);

            return true;

            Atom? ReadUpdatedCall(Expr.Call call, Erlang.Pattern.Variable list) =>
                call.Arguments is [Expr.List
                {
                    Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Variable value] }],
                    Tail: Expr.Variable tail
                }] && option.Name == value.Name && list.Name == tail.Name && TryResolveOrdinaryCallTarget(call, out _)
                    ? key : null;

            void EmitUpdated(Expr.Call call, Atom key, int slot)
            {
                EmitOwnedRecordHeap(5, 0);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(key.Name)), (YRegisterTag, 0));
                EmitRecordCons(YRegisterTag, slot);
                EmitBranchTail(call, function.Arity, at);
            }
        }
    }
}
