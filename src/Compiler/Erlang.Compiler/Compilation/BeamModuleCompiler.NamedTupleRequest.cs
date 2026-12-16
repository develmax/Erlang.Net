using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNamedTupleRequest(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.Call read },
                    Expr.Match { Pattern: Erlang.Pattern.Variable request, Value: Expr.Tuple tuple },
                    Expr.Call send]
                    }
                } row]
                || !IndependentVariables(row.Patterns, target, request) || !DistinctBindings(target, request)
                || !MatchesVariables(send.Arguments, target, request) || !TryResolveOrdinaryCallTarget(send, out _))
                return false;

            var arguments = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (ReadEntryCall(read, arguments.Select(arg => arg.Name).ToArray()) is not { } plan)
                return false;

            int guarded = -1;
            if (row.Guard is not null)
            {
                guarded = Array.FindIndex(arguments, arg => !IsWildcard(arg) && IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, arg));
                if (guarded < 0)
                    return false;
            }

            // Keep original arguments until the producer call. Singleton
            // substitution is restricted to the tuple constructed afterwards.
            var used = tuple.Items.OfType<Expr.Variable>().Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            var known = new Dictionary<string, Term>(StringComparer.Ordinal);
            for (int index = arguments.Length - 1; index >= 0; index--)
            {
                var argument = arguments[index];
                if (IsWildcard(argument) || !used.Contains(argument.Name))
                    continue;

                if (ReadClosedArgumentAtom(function, index) is { } atom)
                    known.Add(argument.Name, atom);
                else
                    saved.Add(argument.Name, saved.Count);
            }

            if (known.Count == 0 && guarded < 0)
                return false;

            var literalTuple = tuple with
            {
                Items = tuple.Items.Select(item => item is Expr.Variable v
                && known.TryGetValue(v.Name, out var atom) ? new Expr.Literal(atom) : item).ToArray()
            };
            if (!TryReadBoundTupleOperands(
                literalTuple,
                target.Name,
                saved,
                out var operands,
                requireResult: false
            ))
                return false;

            if (guarded >= 0)
                EmitProjectionTest(IsList, guarded, failure);

            EmitFrameAllocation(function.Arity, saved.Count);
            for (int index = arguments.Length - 1; index >= 0; index--)
                if (saved.TryGetValue(arguments[index].Name, out int slot))
                    SaveOutgoingX(index, slot);

            EmitEntryCall(plan);
            EmitTupleWithX0(operands, destination: 1);
            EmitProtectedProjectionTail(send, saved.Count, CallLocation(read, location));

            return true;
        }
    }
}
