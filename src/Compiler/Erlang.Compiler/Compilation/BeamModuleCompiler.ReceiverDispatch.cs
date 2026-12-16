using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Atom? ReadReceiverMethod(Expr.Call call, string receiver, string parameter)
        {
            return call is
            {
                DynamicRemote: true, Arguments: [
                    Expr.Variable instance, Expr.Literal { Value: Atom method },
                    Expr.List { Tail: null, Items: [Expr.Variable value] }
                ]
            } && instance.Name == receiver && value.Name == parameter ? method : null;
        }

        private static int? ReadBoundProjection(Expr source, EventRecord state)
        {
            return source is Expr.RecordAccess { Value: Expr.Variable basis } access
                && basis.Name == state.Alias?.Name && access.Arity == state.Count && access.Name == state.Tag.Name
                && access.Index > 0 && access.Index < access.Arity ? access.Index : null;
        }

        private sealed record ReceiverProjection(Expr.Call Call, int? Field);

        private sealed record ReceiverEffect(
            ReceiverProjection[] Actions,
            Expr.Call Report,
            Term Format,
            int Field
        );

        private ReceiverEffect? ReadReceiverEffect(
            Expr body,
            Atom key,
            string receiver,
            string parameter,
            EventRecord state,
            HashSet<string> bound
        )
        {
            // Only the successful selector edge proves a particular receiver.
            // All nested arguments must form a single def-use chain and an
            // optional second argument can only be a surviving state field.
            if (key.Name == ErlangModuleNames.Module)
            {
                return null;
            }

            Expr[] items = body is Expr.Sequence sequence ? sequence.Items.ToArray() : [body];
            if (items is not [.., Expr.Call
                {
                    Arguments: [var basis, var format, Expr.List { Items: [var argument], Tail: null }]
                } report] || ReadBoundProjection(basis, state) is not int field
                || !TryFoldSourceConstant(format, out var literal)
                || !TryResolveOrdinaryCallTarget(report, out var reporter))
            {
                return null;
            }
            var steps = new List<ReceiverProjection>();
            var local = new HashSet<string>(bound, StringComparer.Ordinal);
            string current = parameter;
            foreach (var item in items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call action }
                    || IsWildcard(value) || !local.Add(value.Name) || !Visit(action))
                {
                    return null;
                }
                current = value.Name;
            }
            if (!Visit(argument) || steps.Count == 0)
            {
                return null;
            }

            return new(
                steps.ToArray(),
                report with { Module = reporter },
                literal,
                field
            );

            bool Visit(Expr expression)
            {
                if (expression is Expr.Variable variable)
                {
                    return variable.Name == current && steps.Count != 0;
                }
                if (expression is not Expr.Call call)
                {
                    return false;
                }
                if (steps.Count == 0 && ReadReceiverMethod(call, receiver, parameter) is { } method)
                {
                    var resolved = call with
                    {
                        Module = key.Name,
                        DynamicRemote = false,
                        Function = method.Name,
                        Arguments = [new Expr.Variable(parameter)]
                    };
                    steps.Add(new(resolved, null));

                    return true;
                }
                if (!TryResolveOrdinaryCallTarget(call, out var module) || call.Arguments.Count is not (1 or 2)
                    || !Visit(call.Arguments[0]))
                {
                    return false;
                }
                int? extra = null;
                if (call.Arguments.Count == 2)
                {
                    if (call.Arguments[1] is not Expr.Variable source || !state.Fields.TryGetValue(source.Name, out int position))
                    {
                        return false;
                    }
                    extra = position;
                }
                steps.Add(new(call with { Module = module }, extra));

                return true;
            }
        }

        private bool TryEmitSelectedReceiverEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom message }, ..] } envelope,
                            var record
                        ],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable args,
                            Value: Expr.Call { Arguments: [Expr.Variable key, Expr.Variable entries] } lookup
                        },
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable resource,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Apply,
                                Arguments: [Expr.Variable module, Expr.Literal { Value: Atom create }, Expr.Variable arguments]
                            } invoke
                        },
                                Expr.Case
                        {
                            Value: Expr.Call query,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer yes }],
                                Body: Expr.Case { Value: Expr.Variable selected } dispatch
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer no }], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable other],
                                Body: Expr.Call
                                {
                                    Arguments: [var template, Expr.List { Tail: null, Items: [Expr.Variable supplied] }]
                                } log
                            }
                                    ]
                        },
                                Expr.Call release,
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                            ]
                    }
                },
                {
                    Guard: null, Patterns: [var eventFallback, var stateFallback],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Call
                        {
                            Arguments: [var config, var text, Expr.List { Tail: null, Items: [Expr.Variable value] }]
                        } report,
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom fallback }, Expr.Variable result] }
                            ]
                    }
                }
                ] || ReadEventRecord(record) is not { Alias: { } boundState } state
                || ReadEventRecord(eventFallback) is not { Alias: { } eventAlias, Fields.Count: 0 } rest
                || ReadEventRecord(stateFallback) is not { Alias: { } stateAlias, Fields.Count: 0 } secondary
                || !message.Equals(rest.Tag) || envelope.Items.Count != rest.Count || !state.Tag.Equals(secondary.Tag)
                || state.Count != secondary.Count || !DistinctBindings(eventAlias, stateAlias)
                || !tag.Equals(fallback) || eventAlias.Name != value.Name || stateAlias.Name != result.Name
                || boundState.Name != returned.Name || ReadBoundProjection(config, secondary) is not int configField
                || !TryFoldSourceConstant(text, out var defaultText)
                || !TryResolveOrdinaryCallTarget(report, out var finalModule)
                || !TryFoldSourceConstant(template, out var format)
                || !TryResolveOrdinaryCallTarget(log, out var logging)
                || !TryResolveOrdinaryCallTarget(lookup, out var source)
                || !owner.ResolvesErlangBif(invoke) || invoke.DynamicRemote
                || !TryResolveOrdinaryCallTarget(invoke, out var apply) || apply != ErlangModuleNames.Module
                || !state.Fields.TryGetValue(entries.Name, out int lookupField)
                || args.Name != arguments.Name || key.Name != module.Name || key.Name != selected.Name
                || other.Name != supplied.Name || yes.Equals(no) || dispatch.Clauses.Count < 2
                || ReadReceiverMethod(query, key.Name, resource.Name) is not { } operation
                || ReadReceiverMethod(release, key.Name, resource.Name) is not { } cleanup)
            {
                return false;
            }

            var tested = Enumerable.Range(1, envelope.Items.Count - 1)
                .Where(i => !IsWildcard(envelope.Items[i])).ToArray();
            if (tested is not [int selectorField, int innerField]
                || envelope.Items[selectorField] is not Erlang.Pattern.Variable receiver || receiver.Name != key.Name
                || envelope.Items[innerField] is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom subtype }, ..]
                } nested || nested.Items.Count < 2)
            {
                return false;
            }
            var checks = Enumerable.Range(1, nested.Items.Count - 1).Where(i => !IsWildcard(nested.Items[i])).ToArray();
            if (checks is not [int testedField]
                || nested.Items[testedField] is not Erlang.Pattern.Literal { Value: Atom expected }
                || !DistinctBindings(
                    receiver,
                    boundState,
                    args,
                    resource,
                    other
                ))
            {
                return false;
            }
            var names = new HashSet<string>(state.Fields.Keys, StringComparer.Ordinal);
            if (!names.Add(boundState.Name) || !names.Add(receiver.Name)
                || !names.Add(args.Name) || !names.Add(resource.Name) || names.Contains(other.Name))
            {
                return false;
            }

            var alternatives = new SortedDictionary<Atom, ReceiverEffect?>(
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var branch in dispatch.Clauses)
            {
                if (branch.Guard is not null
                    || branch.Patterns is not [Erlang.Pattern.Literal { Value: Atom selector }]
                    || alternatives.ContainsKey(selector))
                {
                    return false;
                }
                if (branch.Body is Expr.Literal)
                {
                    alternatives.Add(selector, null);
                }
                else if (ReadReceiverEffect(
                    branch.Body,
                    selector,
                    key.Name,
                    resource.Name,
                    state,
                    names
                ) is { } effect)
                {
                    alternatives.Add(selector, effect);
                }
                else
                {
                    return false;
                }
            }

            int enter = Label();
            var emitted = alternatives.Reverse().Where(pair => pair.Value is not null)
                .Select(pair => (pair.Key, Effect: pair.Value!, Entry: Label())).ToArray();
            int unexpected = Label();
            int join = Label();
            int otherwise = Label();
            int rejected = Label();
            var destinations = emitted.ToDictionary(item => item.Key, item => item.Entry);

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                message,
                rest.Count
            );
            owner.EmitTuplePart(0, innerField, 2);
            owner.EmitRecordTest(
                otherwise,
                XRegisterTag,
                2,
                subtype,
                nested.Items.Count
            );
            owner.EmitTuplePart(2, testedField, 2);
            owner.EmitAtomTest(2, expected.Name, otherwise);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                state.Tag,
                state.Count
            );
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(1, lookupField, 1);
            EmitRangeProjection(0, selectorField, 1);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(lookup with { Module = source }, location);
            owner.EmitConstant(create, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(invoke with { Module = apply }, at);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(operation, 2);
            ReloadOutgoingY(1, 1);
            owner.EmitCallLine(query, at);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            at = CallLocation(query, at);
            owner.EmitMembershipSelect(0, unexpected, yes.Value < no.Value
                ? [((Term)yes, enter), ((Term)no, join)]
                : [((Term)no, join), ((Term)yes, enter)]);
            Mark(enter);
            owner.Op(SelectValue, YRegisterTag, 1);
            owner.Operand(LabelTag, rejected);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, alternatives.Count * 2);
            foreach (var atom in alternatives.Keys)
            {
                owner.LiteralOperand(atom);
                owner.Operand(LabelTag, destinations.GetValueOrDefault(atom, join));
            }

            foreach (var (_, effect, entry) in emitted)
            {
                Mark(entry);
                ReloadOutgoingY(0, 0);
                var previous = at;
                foreach (var step in effect.Actions)
                {
                    if (step.Field is int index)
                    {
                        EmitSavedRecordField(2, index, 1);
                    }
                    previous = EmitBranchCall(step.Call, previous);
                }
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
                EmitSavedRecordField(2, effect.Field, 0);
                owner.EmitConstant(effect.Format, 1);
                EmitBranchCall(effect.Report, previous);
                owner.Op(Jump, LabelTag, join);
            }

            Mark(unexpected);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(format, 0);
            EmitBranchCall(log with { Module = logging }, at);
            Mark(join);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(cleanup, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            owner.EmitCallLine(release, at);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            EmitStackPair(tag, 0, 1);

            Mark(otherwise);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                state.Tag,
                state.Count
            );
            EmitFrameAllocation(2, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            owner.EmitTuplePart(1, configField, 0);
            owner.EmitConstant(defaultText, 1);
            EmitBranchCall(report with { Module = finalModule }, location);
            EmitStackPair(tag, 0, 1);

            Mark(rejected);
            if (CaseSourceLocation(dispatch) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, YRegisterTag, 1);

            return true;
        }
    }
}
