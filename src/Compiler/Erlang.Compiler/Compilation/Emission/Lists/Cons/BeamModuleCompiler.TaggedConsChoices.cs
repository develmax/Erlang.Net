using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedConsCall(Expr.Call Invoke, Atom Tag);

        private TaggedConsCall? ReadTaggedConsCall(Expr body, string item, string tail) =>
            body is Expr.Call
            {
                Arguments: [Expr.List
                {
                    Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }],
                    Tail: Expr.Variable rest
                }]
            } call && item == value.Name && tail == rest.Name && TryResolveOrdinaryCallTarget(call, out _)
                ? new(call, tag) : null;

        private void EmitTaggedConsArgument(Atom tag, int item, int tail)
        {
            EmitWrappingPair(tag, item);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), tail, 0);
        }

        // An aliased literal arm can share the catch-all edge only when it
        // constructs the same argument from the unmodified incoming fields.
        private bool TryEmitAliasedConsTail(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal empty, Erlang.Pattern.Variable list],
                    Body: Expr.Call plain
                },
                    ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable rest], Body: var body
                }]
                || function.Clauses.Count < 3 || IsWildcard(list) || !MatchesVariables(plain.Arguments, list)
                || !TryResolveOrdinaryCallTarget(plain, out _) || !DistinctBindings(key, rest)
                || ReadTaggedConsCall(body, key.Name, rest.Name) is not { Invoke.Module: null } final
                || !entries.ContainsKey((final.Invoke.Function, 1)))
            {
                return false;
            }

            foreach (var clause in function.Clauses.Skip(1).SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable tail]
                    }
                    || !TryReadPatternAlias(alias, out var name, out var pattern) || pattern is not Erlang.Pattern.Literal
                    || !DistinctBindings(name, tail)
                    || ReadTaggedConsCall(clause.Body, name.Name, tail.Name) is not { Invoke.Module: null } special
                    || special.Invoke.Function != final.Invoke.Function || !special.Tag.Equals(final.Tag))
                {
                    return false;
                }
            }

            int other = Label();
            EmitColumnComparison(0, empty.Value, other);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(plain, location);
            Mark(other);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            EmitTaggedConsArgument(final.Tag, 0, 1);
            EmitPreparedTail(final.Invoke, location);

            return true;
        }

        private void EmitProjectedPairCallResult(int? saved, Term? literal)
        {
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            if (saved is int slot)
            {
                owner.Operand(YRegisterTag, slot);
            }
            else
            {
                owner.LiteralOperand(literal!);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(saved.HasValue ? 1 : 0);
        }

        // Matching the selector against its own binding cannot fail. Allocate
        // separately per exit: the only saved field is a nonliteral tuple head.
        private bool TryEmitProjectedConsChoice(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity >= FirstReservedXRegister || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var inputs, Body: Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal absent],
                                Body: Expr.Tuple { Items: [Expr.Variable saved, Expr.Call direct] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable repeated],
                                Body: Expr.Tuple
                                {
                                    Items: [var constant, Expr.Call
                                    {
                                        Arguments: [
                                    Expr.List { Tail: Expr.Variable suffix }]
                                    } constructed]
                                }
                            }]
                        }
                    }]
                || !IndependentVariables(inputs) || inputs.Any(IsWildcard)
                || !IsWildcard(repeated) && selector.Name != repeated.Name
                || !TryFoldSourceConstant(constant, out var fixedValue)
                || !TryResolveOrdinaryCallTarget(direct, out _) || direct.Arguments.Count >= FirstReservedXRegister
                || ReadTaggedConsCall(constructed, selector.Name, suffix.Name) is not { } option)
            {
                return false;
            }

            var names = inputs.Cast<Erlang.Pattern.Variable>().Select(input => input.Name).ToArray();
            int value = Array.IndexOf(names, selector.Name);
            int keep = Array.IndexOf(names, saved.Name);
            int tail = Array.IndexOf(names, suffix.Name);
            if (value < 0 || keep < 0 || tail <= 0)
            {
                return false;
            }

            int live = keep + 1;
            var seen = new HashSet<int>();
            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < direct.Arguments.Count; i++)
            {
                if (direct.Arguments[i] is not Expr.Variable arg || Array.IndexOf(names, arg.Name) is not (>= 0 and var source)
                    || !seen.Add(source))
                {
                    return false;
                }

                live = Math.Max(live, source + 1);
                if (source != i)
                {
                    moves.Add((i, source));
                }
            }

            int present = Label();
            EmitColumnComparison(value, absent.Value, present);
            EmitFrameAllocation(live, 1);
            SaveOutgoingX(keep, 0);
            owner.EmitOrderedTailMoves(moves, []);
            EmitBranchCall(direct, location);
            EmitProjectedPairCallResult(0, null);

            Mark(present);
            EmitFrameAllocation(Math.Max(value, tail) + 1, 0, 3 + ConsHeapWords);
            EmitTaggedConsArgument(option.Tag, value, tail);
            EmitBranchCall(constructed, location);
            EmitProjectedPairCallResult(null, fixedValue);

            return true;
        }
    }
}
