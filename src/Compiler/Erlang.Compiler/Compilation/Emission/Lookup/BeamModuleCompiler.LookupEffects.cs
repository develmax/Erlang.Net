using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LookupContext(
            Erlang.Pattern.Variable[] Inputs,
            Erlang.Pattern.Variable[] Fields,
            Expr.Call Read,
            Expr.Sequence Sequence,
            Erlang.Pattern.Variable[] Bound
        );

        private LookupContext? ReadLookupContext(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: { Count: > 0 } patterns, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: { Count: > 0 } fields }, Value: Expr.Call
                            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg] } call
                        }, ..]
                    } sequence
                }]
                || !IndependentVariables(patterns.Concat(fields))
                || !localFunctions.TryGetValue((call.Function, 1), out var factory) || owner.IsDeclaredNative((call.Function, 1))
                || factory.Clauses.Any(row => row.Body is not (Expr.Tuple or Expr.Sequence { Items: [.., Expr.Tuple] }))
                || !ReturnsTuple(
                    call,
                    fields.Count,
                    [],
                    exact: true
                ) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            var inputs = patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var parts = fields.Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] scope = [.. inputs, .. parts];
            if (inputs[0].Name != arg.Name || !DistinctBindings(scope) || scope.Length >= FirstReservedXRegister)
            {
                return null;
            }

            return new(
                inputs,
                parts,
                call,
                sequence,
                scope
            );
        }

        private void EmitTupleLookupInputs(LookupContext context, int locals)
        {
            int frame = locals + context.Inputs.Length - 1;
            EmitFrameAllocation(context.Inputs.Length, frame);
            EmitFrameInitialization(0, locals);
            for (int index = 1; index < context.Inputs.Length; index++)
            {
                SaveOutgoingX(index, frame - index);
            }
        }

        private void EmitTupleLookupClosure(Expr.Fun closure, LookupContext context, IReadOnlySet<string> retained)
        {
            // Function parameters precede the tuple binders. The latter are let-bound
            // from the innermost projection back to the outermost projection.
            var order = context.Inputs.Skip(1).Concat(context.Fields.Reverse()).ToArray();
            var previous = entryCaptureOrder;
            entryCaptureOrder = order.Select((v, index) => (v.Name, index)).ToDictionary(x => x.Name, x => x.index);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            int nextSlot = retained.Count;
            int nextRegister = 1;
            owner.EmitClosureAllocation(order.Length, 1, 1);
            for (int i = 1; i < context.Inputs.Length; i++)
            {
                variables.Add(context.Inputs[i].Name, nextSlot + context.Inputs.Length - i - 1);
            }
            for (int i = 0; i < context.Fields.Length; i++)
            {
                string name = context.Fields[i].Name;
                if (retained.Contains(name))
                {
                    variables.Add(name, --nextSlot);
                    SaveRequestField(0, i, nextSlot);
                }
                else
                {
                    int target = i == context.Fields.Length - 1 ? 0 : nextRegister++;
                    registers.Add(name, target);
                    owner.EmitTuplePart(0, i, target);
                }
            }

            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            foreach (var variable in order)
            {
                variables.Remove(variable.Name);
            }
            entryCaptureOrder = previous;
        }

        private sealed record LookupTransaction(
            Expr.Call Run,
            Expr.Fun Closure,
            Expr.Case Decision,
            Atom Abort,
            Atom Error
        );

        private LookupTransaction? ReadLookupTransaction(LookupContext source, params Erlang.Pattern.Variable[] additional)
        {
            if (source.Sequence.Items[^1] is not Expr.Case
                {
                    Value: Expr.Call
                    { Arguments: [Expr.Fun { SelfName: null } closure] } run, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom abort }, Erlang.Pattern.Variable reason] }],
                        Guard: null, Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Variable payload] }
                    }, ..]
                } decision
                || payload.Name != reason.Name || !DistinctBindings([.. source.Bound, .. additional, reason])
                || !TryResolveOrdinaryCallTarget(run, out _))
            {
                return null;
            }

            return new(
                run,
                closure,
                decision,
                abort,
                error
            );
        }

        private bool IsContextCapture(LookupContext context, LookupTransaction transaction) =>
            HasClosureInputs(transaction.Closure, context.Bound, [.. context.Inputs.Skip(1), .. context.Fields]);

        private void EmitLookupTag(Atom tag, int payload)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, payload);
        }

        private void EmitLookupCompletion(
            LookupTransaction action,
            BeamSourceLocation previous,
            Term fallback,
            int slots
        )
        {
            if (slots != 0)
            {
                owner.EmitSlotKills(Enumerable.Range(0, slots).ToArray());
            }

            int success = Label();
            EmitBranchCall(action.Run, previous);
            owner.EmitCatchTagTest(0, action.Abort.Name, success);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitLookupTag(action.Error, 0);
            owner.EmitFrameReturn(slots);
            Mark(success);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitLookupEffect(FunctionDefinition function)
        {
            if (ReadLookupContext(function) is not { } context || context.Sequence.Items[^1] is not Expr.Case
                { Clauses: [_, { Guard: null, Patterns: [var any], Body: var other }] }
                || !IsWildcard(any) || !AttributeLiteral.TryNormalizeConstant(other, out var fallback))
            {
                return false;
            }

            int slots = context.Inputs.Length - 1;
            if (context.Sequence.Items.Count == 2 && ReadLookupTransaction(context) is { } simple
                && IsContextCapture(context, simple))
            {
                EmitTupleLookupInputs(context, 0);
                var at = EmitBranchCall(context.Read, location);
                EmitTupleLookupClosure(simple.Closure, context, new HashSet<string>());
                EmitLookupCompletion(
                    simple,
                    at,
                    fallback,
                    slots
                );

                return true;
            }

            if (context.Sequence.Items is not [_, .., Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable bound,
                    Value: Expr.RecordConstruction { Wildcard: null } construction
                }, _]
                || RecordExpressions.Create(construction).Items is not [Expr.Literal recordTag,
                    Expr.Tuple { Items: [Expr.Variable identity, ..] } key, ..] fields
                || !MatchesVariables(key.Items.Skip(1).ToArray(), context.Fields))
            {
                return false;
            }

            Expr.RecordAccess? first = null;
            var sources = new List<Erlang.Pattern.Variable>();
            if (context.Sequence.Items.Count == 3)
            {
                sources.AddRange(context.Inputs.Skip(1));
            }
            else
            {
                if (slots != 1)
                {
                    return false;
                }

                foreach (var expression in context.Sequence.Items.Skip(1).SkipLast(2))
                {
                    if (expression is not Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable item, Value: Expr.RecordAccess
                            { Value: Expr.Variable input } access
                        }
                        || input.Name != context.Inputs[1].Name || access.Index != sources.Count + 1
                        || access.Index >= access.Arity || first is not null && (first.Name != access.Name || first.Arity != access.Arity))
                    {
                        return false;
                    }

                    first ??= access;
                    sources.Add(item);
                }
            }

            Erlang.Pattern.Variable[] additional = first is null ? new[] { bound } : [.. sources, bound];
            if (sources.Count == 0 || sources.Count + context.Fields.Length >= FirstReservedXRegister
                || sources[0].Name != identity.Name || !MatchesVariables(fields.Skip(2).ToArray(), sources.Skip(1).ToArray())
                || ReadLookupTransaction(context, additional) is not { } action
                || !HasClosureInputs(action.Closure, [.. context.Bound, .. additional], bound))
            {
                return false;
            }

            EmitTupleLookupInputs(context, 0);
            var previous = EmitBranchCall(context.Read, location);
            int invalid = 0;
            int start = 1;
            if (first is not null)
            {
                invalid = Label();
                owner.EmitRecordTest(
                    invalid,
                    YRegisterTag,
                    0,
                    Term.A(first.Name),
                    first.Arity
                );
            }

            owner.EmitClosureAllocation(key.Items.Count + fields.Count + 3, 1, 1);
            if (first is not null)
            {
                for (int i = 0; i < sources.Count; i++)
                {
                    owner.EmitTuplePart(
                        0,
                        i + 1,
                        start++,
                        YRegisterTag
                    );
                }
            }

            for (int i = 0; i < context.Fields.Length; i++)
            {
                owner.EmitTuplePart(0, i, i == context.Fields.Length - 1 ? 0 : i + start);
            }
            owner.EmitTupleHeader(XRegisterTag, key.Items.Count);
            Field(0);
            for (int i = 0; i < context.Fields.Length; i++)
            {
                owner.Operand(XRegisterTag, i == context.Fields.Length - 1 ? 0 : i + start);
            }
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            owner.LiteralOperand(recordTag.Value);
            owner.Operand(XRegisterTag, 0);
            for (int i = 1; i < sources.Count; i++)
            {
                Field(i);
            }
            var order = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [bound.Name] = 0 };
            EmitGeneralClosure(action.Closure, heapChecked: true, x0Capture: bound.Name);
            entryCaptureOrder = order;
            EmitLookupCompletion(
                action,
                previous,
                fallback,
                slots
            );
            if (first is not null)
            {
                Mark(invalid);
                owner.EmitArithmeticLine(first.SourceLine, ref previous);
                owner.Op(BadRecord, YRegisterTag, 0);
            }

            return true;

            void Field(int index) => owner.Operand(first is null ? YRegisterTag : XRegisterTag,
                first is null ? slots - index - 1 : index + 1);
        }
    }
}
