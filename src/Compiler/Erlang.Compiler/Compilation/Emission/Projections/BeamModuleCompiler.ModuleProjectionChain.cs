using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ModuleTransform(
            Expr.Call Call,
            Atom Member,
            Atom Accept,
            Atom? Reject,
            Term? Expected,
            EntryCall? Exception,
            Term? Reason
        );

        private sealed record ModuleProjectionChain(
            ModuleHead Head,
            (byte Opcode, int Register)[] Tests,
            SelectedModule Selection,
            ModuleTransform[] Steps,
            Expr.Call Apply,
            Atom Member
        );

        // Each stage consumes one original input. On successful projection
        // that exact slot becomes available to retain the projected field.
        private ModuleProjectionChain? ReadModuleProjectionChain(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2
                || function.Clauses is not [var first, { Guard: { } guard } last]
                || ReadModuleHead(first) is not { } head || !HasUnconditionalParameters(last)
                || ReadModuleTypes(last, SplitModuleConditions(guard)) is not { } tests
                || !tests.Contains((IsPort, 0)) && !head.Extra.All(item => tests.Contains(item)))
            {
                return null;
            }

            var inputs = last.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (ReadSelectedModule(last.Body, inputs) is not { } selection)
            {
                return null;
            }

            var bound = inputs.Append(selection.Receiver).Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
            var projected = new List<Erlang.Pattern.Variable>();
            var steps = new List<ModuleTransform>();
            Expr body = selection.Body;
            while (body is Expr.Case choice)
            {
                int index = steps.Count + 1;
                if (index >= inputs.Length || choice is not
                    {
                        Value: Expr.Call method,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable value]
                            }],
                            Body: var next
                        }, ..,
                        { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Variable original }]
                    }
                    || IsEffectWildcard(input) || input.Name != original.Name || bound.Contains(input.Name)
                    || ReadFixedApply(method) is not (Expr.Variable target, Expr.Literal { Value: Atom member }, var parameters)
                    || target.Name != selection.Receiver.Name || !MatchesVariables(parameters, inputs[index])
                    || !BindOnce(bound, value))
                {
                    return null;
                }

                if (choice.Clauses.Count == 2)
                {
                    steps.Add(new(
                        method,
                        member,
                        accepted,
                        null,
                        null,
                        null,
                        null
                    ));
                }
                else if (choice.Clauses.Count == 3 && choice.Clauses[1] is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Literal compare]
                    }],
                    Body: Expr.Call { Arguments: [var reason] } handler
                }
                    && rejected.Name != accepted.Name && TryFoldSourceConstant(reason, out var literal)
                    && TryResolveOrdinaryCallTarget(handler, out var module, allowControlTransfer: true))
                {
                    steps.Add(new(
                        method,
                        member,
                        accepted,
                        rejected,
                        compare.Value,
                        new EntryCall(
                            handler,
                            module,
                            [],
                            []
                        ),
                        literal
                    ));
                }
                else
                {
                    return null;
                }

                projected.Add(value);
                body = next;
            }

            if (projected.Count == 0 || body is not Expr.Call apply
                || ReadFixedApply(apply) is not (Expr.Variable moduleName, Expr.Literal { Value: Atom final }, var args)
                || moduleName.Name != selection.Receiver.Name || args.Count != inputs.Length - projected.Count + 1
                || args[0] is not Expr.Variable retained || retained.Name != inputs[0].Name
                || !MatchesVariables(args.Skip(2).ToArray(), inputs.Skip(projected.Count + 1).ToArray()))
            {
                return null;
            }

            if (projected.Count == 1
                ? args[1] is not Expr.Variable single || single.Name != projected[0].Name
                : args[1] is not Expr.Tuple tuple || !MatchesVariables(tuple.Items, projected.ToArray()))
            {
                return null;
            }

            return new(
                head,
                tests,
                selection,
                steps.ToArray(),
                apply,
                final
            );
        }

        private bool TryEmitModuleProjectionChain(FunctionDefinition function)
        {
            if (ReadModuleProjectionChain(function) is not { } flow)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            EmitModuleHead(flow.Head, failure);
            EmitModuleTests(flow.Tests, failure);
            int width = function.Arity;
            int frame = width + 1;
            var accept = flow.Steps.Select(step => step.Reject is null ? 0 : Label()).ToArray();
            var reject = flow.Steps.Reverse().Select(step => step.Reject is null ? 0 : Label()).Reverse().ToArray();
            int fallback = Label();
            EmitBranchFrame(width, 1);
            var at = EmitBranchCall(flow.Selection.Query, location);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                flow.Selection.Tag,
                2
            );
            EmitRangeProjection(0, 1, 0);
            int result = flow.Steps.Length == 1 ? 1 : 2;
            for (int i = 0; i < flow.Steps.Length; i++)
            {
                var stage = flow.Steps[i];
                int slot = width - 1 - i;
                bool last = i + 1 == flow.Steps.Length;
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(stage.Member, 2);
                ReloadOutgoingY(slot, 0);
                EmitFrameInitialization(slot, slot + 1);
                at = EmitPreparedApply(
                    stage.Call,
                    1,
                    null,
                    at
                );
                if (stage.Reject is { } failed)
                {
                    owner.EmitTupleCheck(0, 2, fallback);
                    owner.EmitTuplePart(0, 0, 1);
                    if (last)
                    {
                        owner.EmitTuplePart(0, 1, 2);
                        result = 2;
                    }
                    else
                    {
                        EmitRangeProjection(0, 1, slot);
                    }

                    var alternatives = new[] { (failed, reject[i]), (stage.Accept, accept[i]) };
                    EmitAtomMatrixSelection(1, fallback, alternatives.OrderBy(item => item.Item1, AtomDispatchOrder));
                    Mark(accept[i]);
                }
                else
                {
                    owner.EmitRecordTest(
                        fallback,
                        XRegisterTag,
                        0,
                        stage.Accept,
                        2
                    );
                    if (last)
                    {
                        owner.EmitTuplePart(0, 1, result);
                    }
                    else
                    {
                        EmitRangeProjection(0, 1, slot);
                    }
                }
            }

            if (flow.Steps.Length > 1)
            {
                // In a one-tag stage X1 is dead but is not guaranteed
                // initialized. Do not expose a hole as a GC root.
                if (flow.Steps[^1].Reject is null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        result,
                        XRegisterTag,
                        1
                    );
                    result = 1;
                }

                EmitOwnedRecordHeap(flow.Steps.Length + 1, result + 1);
                owner.EmitTupleHeader(XRegisterTag, flow.Steps.Length, 1);
                for (int i = 0; i < flow.Steps.Length - 1; i++)
                {
                    owner.Operand(YRegisterTag, width - 1 - i);
                }

                owner.Operand(XRegisterTag, result);
            }
            else if (result != 1)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    result,
                    XRegisterTag,
                    1
                );
            }

            int outgoing = width - flow.Steps.Length + 1;
            ReloadOutgoingY(0, outgoing);
            for (int i = outgoing - 1; i >= 2; i--)
            {
                ReloadOutgoingY(outgoing - i, i);
            }

            owner.EmitConstant(flow.Member, outgoing + 1);
            ReloadOutgoingY(width, 0);
            EmitPreparedApply(
                flow.Apply,
                outgoing,
                frame,
                at
            );

            for (int i = flow.Steps.Length - 1; i >= 0; i--)
            {
                var stage = flow.Steps[i];
                if (stage.Exception is not { } exceptional)
                {
                    continue;
                }

                Mark(reject[i]);
                owner.Op(ExactEqualTest, LabelTag, fallback);
                if (i == flow.Steps.Length - 1)
                {
                    owner.Operand(XRegisterTag, 2);
                }
                else
                {
                    owner.Operand(YRegisterTag, width - 1 - i);
                }

                owner.LiteralOperand(stage.Expected!);
                owner.EmitConstant(stage.Reason!, 0);
                EmitPreparedFrameTail(exceptional, location, frame);
            }

            Mark(fallback);
            owner.EmitFrameReturn(frame);

            return true;
        }
    }
}
