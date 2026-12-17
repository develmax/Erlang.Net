using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ModuleHead(
            int Arity,
            int Width,
            int Field,
            Atom Tag,
            Expr.Call Call,
            Atom Method,
            (byte Opcode, int Register)[] Extra
        );

        private static IEnumerable<Expr> SplitModuleConditions(Expr guard) =>
            guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both
                ? SplitModuleConditions(both.Left).Concat(SplitModuleConditions(both.Right)) : [guard];

        private (byte Opcode, int Register)[]? ReadModuleTypes(Clause clause, IEnumerable<Expr> conditions)
        {
            var tests = new List<(byte, int)>();
            foreach (var item in conditions)
            {
                if (ReadEntryTypeGuard(clause, item) is not { } test)
                {
                    return null;
                }

                tests.Add(test);
            }

            return tests.ToArray();
        }

        private ModuleHead? ReadModuleHead(Clause first)
        {
            int width = first.Patterns.Count;
            if (width + 2 > FirstReservedXRegister || first is not
                {
                    Patterns: [AliasPattern alias, ..], Guard: { } guard, Body: Expr.Call apply
                }
                || !TryReadPatternAlias(alias, out var source, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !ReadOnlyField(tuple, out int index, out var tag)
                || tuple.Items[index] is not Erlang.Pattern.Variable receiver
                || first.Patterns.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || ReadFixedApply(apply) is not (Expr.Variable module, Expr.Literal { Value: Atom member }, var args)
                || module.Name != receiver.Name)
            {
                return null;
            }

            Erlang.Pattern.Variable[] inputs = [source, .. first.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()];
            if (!DistinctBindings([.. inputs, receiver]) || !MatchesVariables(args, inputs)
                || SplitModuleConditions(guard).ToArray() is not [var test, .. var rest]
                || !IsDirectStateBif(test, AutoImportNames.IsAtom, receiver.Name)
                || ReadModuleTypes(first, rest) is not { } extra)
            {
                return null;
            }

            return new(
                width,
                tuple.Items.Count,
                index,
                tag,
                apply,
                member,
                extra
            );
        }

        private void EmitModuleTests(IEnumerable<(byte Opcode, int Register)> tests, int failure)
        {
            foreach (var (opcode, register) in tests)
            {
                owner.Op(opcode, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
            }
        }

        private void EmitModuleHead(ModuleHead head, int failure)
        {
            int next = Label();
            owner.EmitRecordTest(
                next,
                XRegisterTag,
                0,
                head.Tag,
                head.Width
            );
            owner.EmitTuplePart(0, head.Field, head.Arity);
            owner.Op(IsAtom, LabelTag, next);
            owner.Operand(XRegisterTag, head.Arity);
            EmitModuleTests(head.Extra, failure);
            EmitFrameAllocation(head.Arity + 1, 0);
            owner.EmitConstant(head.Method, head.Arity + 1);
            EmitPreparedApply(
                head.Call,
                head.Arity,
                0,
                location
            );
            Mark(next);
        }

        private BeamSourceLocation EmitPreparedApply(
            Expr.Call call,
            int width,
            int? tailFrame,
            BeamSourceLocation previous
        )
        {
            owner.EmitCallLine(call, previous);
            owner.Op(tailFrame.HasValue ? TailDynamicApply : DynamicApply, BeamWire.UnsignedTag, width);
            if (tailFrame is int size)
            {
                owner.Operand(BeamWire.UnsignedTag, size);
            }

            return CallLocation(call, previous);
        }

        private sealed record SelectedModule(
            Expr.Call Query,
            Atom Tag,
            Erlang.Pattern.Variable Receiver,
            Expr Body
        );

        // The second arm returns the original result, so a failed tag test
        // can return immediately without copying the result to the stack.
        private SelectedModule? ReadSelectedModule(Expr expression, Erlang.Pattern.Variable[] inputs, params Erlang.Pattern.Variable[] extra)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call query,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable receiver]
                        }], Body: var body
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable identity }]
                }
                || !MatchesVariables(query.Arguments, inputs[0]) || !TryResolveOrdinaryCallTarget(query, out var target)
                || !DistinctBindings([.. inputs, .. extra, receiver]) || !DistinctBindings([.. inputs, .. extra, original])
                || identity.Name != original.Name)
            {
                return null;
            }

            return new(
                query with { Module = target },
                tag,
                receiver,
                body
            );
        }

        private sealed record ModuleRelay(
            SelectedModule Selection,
            Expr.Call Apply,
            Atom Method,
            Term?[] Constants,
            EntryCall[]? Transform
        );

        private ModuleRelay? ReadModuleRelay(SelectedModule plan, Erlang.Pattern.Variable[] inputs)
        {
            if (plan.Body is not Expr.Call apply
                || ReadFixedApply(apply) is not (Expr.Variable module, Expr.Literal { Value: Atom method }, var args)
                || module.Name != plan.Receiver.Name || args.Count != inputs.Length || args.Count < 2
                || args.Count + 2 > FirstReservedXRegister)
            {
                return null;
            }

            var constants = new Term?[args.Count];
            EntryCall[]? transform = null;
            for (int i = 0; i < args.Count; i++)
            {
                if (args[i] is Expr.Variable value && value.Name == inputs[i].Name)
                {
                    continue;
                }

                if (i == 1 && ReadProjectionChain(args[i], inputs[i].Name) is { } chain)
                {
                    transform = chain;
                }
                else if (i >= 2 && transform is null && TryFoldSourceConstant(args[i], out var literal))
                {
                    constants[i] = literal;
                }
                else
                {
                    return null;
                }
            }

            return new(
                plan,
                apply,
                method,
                constants,
                transform
            );
        }

        private void EmitModuleRelay(ModuleRelay relay)
        {
            int failure = Label();
            int width = relay.Constants.Length;
            int temporary = relay.Transform is null ? 0 : 1;
            int frame = temporary + relay.Constants.Count(value => value is null);
            EmitFrameAllocation(width, frame);
            EmitFrameInitialization(0, temporary);
            int slot = temporary;
            for (int i = width - 1; i >= 0; i--)
            {
                if (relay.Constants[i] is null)
                {
                    SaveOutgoingX(i, slot++);
                }
            }

            var at = EmitBranchCall(relay.Selection.Query, location);
            if (temporary > 0)
            {
                SaveOutgoingX(0, 0);
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                relay.Selection.Tag,
                2
            );
            int receiver = 0;
            if (relay.Transform is { } chain)
            {
                // Keep the tagged pair instead of its field across the
                // transformation. Recycle the final read of the second input.
                int argument = frame - 2;
                ReloadOutgoingY(argument, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    argument
                );
                EmitRangeTrim(1, frame - 1);
                at = EmitProjectionChain(chain, at);
                EmitSavedRecordField(argument - 1, 1, 1);
                receiver = 1;
            }
            else
            {
                owner.EmitTuplePart(0, 1, 0);
            }

            slot = 0;
            for (int i = width - 1; i >= 2; i--)
            {
                if (relay.Constants[i] is { } constant)
                {
                    owner.EmitConstant(constant, i);
                }
                else
                {
                    ReloadOutgoingY(slot++, i);
                }
            }

            owner.MoveRegister(
                XRegisterTag,
                receiver,
                XRegisterTag,
                width
            );
            if (relay.Transform is null)
            {
                ReloadOutgoingY(slot, 1);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }

            owner.EmitConstant(relay.Method, width + 1);
            ReloadOutgoingY(frame - temporary - 1, 0);
            EmitPreparedApply(
                relay.Apply,
                width,
                frame - temporary,
                at
            );
            Mark(failure);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitModuleReceiverSelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Clauses.Count is not (1 or 2))
            {
                return false;
            }

            ModuleHead? head = null;
            if (function.Clauses.Count == 2 && (head = ReadModuleHead(function.Clauses[0])) is null)
            {
                return false;
            }

            var last = function.Clauses[^1];
            if (!HasUnconditionalParameters(last))
            {
                return false;
            }

            var inputs = last.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs) || ReadModuleTypes(last,
                    last.Guard is null ? [] : SplitModuleConditions(last.Guard)) is not { } guards)
            {
                return false;
            }

            // A failure after checking the tuple can skip the fallback only
            // when that row is disjoint or repeats every extra type test.
            int failure = owner.nextLabel - 2;
            bool disjoint = guards.Contains((IsPort, 0));
            if (head is not null && !disjoint && !head.Extra.All(test => guards.Contains(test)))
            {
                return false;
            }

            EntryCall? direct = null;
            ModuleRelay? relay = null;
            if (last.Body is Expr.Call tail && head is not null && HasOrdinaryClosedTryTarget(tail))
            {
                if (ReadEntryCall(tail, inputs.Select(input => input.Name).ToArray()) is not { } plan)
                {
                    return false;
                }

                direct = plan;
            }
            else if (ReadSelectedModule(last.Body, inputs) is { } selected && ReadModuleRelay(selected, inputs) is { } target)
            {
                relay = target;
            }
            else
            {
                return false;
            }

            if (head is not null)
            {
                EmitModuleHead(head, failure);
            }

            EmitModuleTests(guards, failure);
            if (direct is not null)
            {
                EmitRegisterTailCall(direct);
            }
            else
            {
                EmitModuleRelay(relay!);
            }

            return true;
        }
    }
}
