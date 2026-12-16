using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundLambdaAppend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable context],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable callback,
                                Value: Expr.Fun { SelfName: null, Clauses: [{ Patterns: [Erlang.Pattern.Variable input] } clause] } lambda
                            },
                        .., Expr.Binary { Operator: ErlangOperators.Append } append]
                        } group
                    }]
                || !DistinctBindings(callback, context) || !DistinctBindings(context, input)
                || !HasClosureInputs(lambda, [context], context))
                return false;

            var names = new HashSet<string>(StringComparer.Ordinal) { callback.Name, context.Name };
            var calls = new List<Expr.Apply>();
            var links = new List<Expr.Binary>();
            Expr tail = append;
            foreach (var expr in group.Items.Skip(1).SkipLast(1))
            {
                if (expr is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Apply
                        {
                            Function: Expr.Variable use, Arguments: [Expr.Literal]
                        } apply
                    }
                    || use.Name != callback.Name || !BindOnce(names, result))
                    return false;

                if (tail is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable variable } link
                    && variable.Name == result.Name)
                {
                    links.Add(link);
                    tail = link.Right;
                }
                else if (tail is not Expr.Variable last || last.Name != result.Name)
                    return false;

                calls.Add(apply);
            }

            int frame = calls.Count - 1;
            if (frame < 1 || links.Count != frame || frame >= FirstReservedXRegister)
                return false;

            int ordinal = lambda.CoreOrdinal ?? 0;
            string name = owner.ReadSsaClosureName(function, lambda, ordinal) ?? AnonymousClosureName(function, ordinal);
            if (entries.ContainsKey((name, 2)))
                return false;

            var lifted = new FunctionDefinition(name, 2, [clause with { Patterns = [input, context] }]);
            BeamSourceLocation source = lambda.DeclarationLine == 0 ? location : new(lambda.DeclarationFile, lambda.DeclarationLine);
            var planner = owner.CreateLayoutProbe();
            using var scratch = planner.instructions;
            var probe = new GeneralEmitter(
                planner,
                entries,
                localFunctions,
                source,
                0
            );
            if (!probe.TryEmitClosedPayloadCase(lifted))
                return false;

            // Only ordinary applications escape the binding. Pass the captured value last.
            // Its final use releases the slot needed for the penultimate result.
            int capture = frame - 1;
            var references = new List<int>();
            var at = location;
            EmitFrameAllocation(1, frame);
            if (capture > 0)
                EmitFrameInitialization(0, capture);

            SaveOutgoingX(0, capture);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitDirectMapApply(calls[0], references, ref at);
            for (int i = 1; i < calls.Count; i++)
            {
                if (i == frame)
                    ReloadOutgoingY(capture, 1);

                SaveOutgoingX(0, i - 1);
                if (i < frame)
                    ReloadOutgoingY(capture, 1);

                EmitDirectMapApply(calls[i], references, ref at);
            }

            for (int i = frame - 1; i >= 0; i--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(i, 0);
                if (i > 0)
                    ClearDetailSlots(i);

                owner.EmitArithmeticLine(links[i].SourceLine, ref at);
                if (i > 0)
                    EmitAppend();
                else
                    EmitAppendTail(frame);
            }

            int boundary = owner.closures.Count;
            if (!owner.directLambdaBodies.TryGetValue(boundary, out var definitions))
            {
                definitions = [];
                owner.directLambdaBodies.Add(boundary, definitions);
            }

            definitions.Add(() =>
            {
                owner.StartFunction(
                    name,
                    lifted.Arity,
                    source,
                    exported: false
                );
                foreach (int reference in references)
                    owner.deferredLabelOperands.Add((reference, owner.nextLabel - 1));

                new GeneralEmitter(
                    owner,
                    entries,
                    localFunctions,
                    source,
                    0
                ).Function(lifted);
            });

            return true;
        }
    }
}
