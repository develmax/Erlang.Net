using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedProjectionCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call { Arguments.Count: 0 } load },
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var first },
                    Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: var second }, ..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } closure },
                    Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call { Module: null, DynamicRemote: false } convert },
                    Expr.Call { Arguments: [var constant, Expr.Tuple { Items: [var left, var right] }] } send,
                    var result]
                        } body
                    }]
                || !DistinctBindings(
                    source,
                    saved,
                    next,
                    binding,
                    mapped
                )
                || !TryResolveOrdinaryCallTarget(load, out _) || !TryResolveOrdinaryCallTarget(send, out _)
                || !(owner.layoutProbeSource ?? owner).filteredTupleClosureTargets.ContainsKey((convert.Function, convert.Arguments.Count))
                || !TryFoldSourceConstant(constant, out var identifier) || !TryFoldSourceConstant(result, out var terminal)
                || ReadProjectionChain(first, source.Name) is not { } preserve
                || ReadProjectionChain(second, source.Name) is not { } stream
                || ReadProjectionChain(left, saved.Name) is not { } projectLeft
                || ReadProjectionChain(right, mapped.Name) is not { } projectRight)
                return false;

            var names = new HashSet<string>(StringComparer.Ordinal) { source.Name, saved.Name, next.Name, binding.Name, mapped.Name };
            var chains = new List<EntryCall[]> { stream };
            var incoming = next;
            foreach (var step in body.Items.Skip(3).SkipLast(4))
            {
                if (step is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var rhs }
                    || IsWildcard(output) || !names.Add(output.Name) || ReadProjectionChain(rhs, incoming.Name) is not { } calls)
                    return false;

                incoming = output;
                chains.Add(calls);
            }

            if (!MatchesVariables(convert.Arguments, incoming, binding)
                || ClosureCaptures.Capture(closure, names.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal)).Count != 0)
                return false;

            // A single stack root holds the unused input, then each left
            // projection. The closure is built only after the stream succeeds.
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(load, location);
            SaveOutgoingX(0, 0);
            at = EmitProjectionChain(preserve, at);
            Exchange();
            foreach (var chain in chains)
                at = EmitProjectionChain(chain, at);

            owner.EmitClosureAllocation(0, 1, 1);
            EmitOrderedCapture(closure, 1);
            at = EmitBranchCall(convert, at);
            Exchange();
            at = EmitProjectionChain(projectLeft, at);
            Exchange();
            at = EmitProjectionChain(projectRight, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (XRegisterTag, 0));
            EmitRangeTrim(1, 0);
            owner.EmitConstant(identifier, 0);
            EmitBranchCall(send, at);
            owner.EmitConstant(terminal, 0);
            owner.EmitFrameReturn(0);

            return true;

            void Exchange()
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
