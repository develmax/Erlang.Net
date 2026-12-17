using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DeferredEnvelope(
            Atom Result,
            Atom Outer,
            Atom Inner,
            Expr.RecordAccess Data,
            Expr.FunctionReference Reference,
            int Entry,
            Expr.RecordAccess[] Projections,
            int[] Arguments,
            Expr.Call Convert,
            CallArgumentConstructions Header,
            RenderedColumns? Rendered
        )
        {
            // A callback pair, a tagged triple and two tagged pairs surround
            // the argument list and one additional cell of the result.
            internal int HeapWords => Header.Constructions.Sum(op => op.HeapWords)
                + (Rendered?.Plan.Constructions.Sum(op => op.HeapWords) ?? 0)
                + (Arguments.Length + Projections.Length + 1) * ConsHeapWords + 3 * 3 + 4;
        }

        private bool TryEmitDeferredEnvelope(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable record, ..] inputs,
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, var options] } acquire, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable resource] }],
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.Call release, Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call identify },
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable kind, Value: Expr.Call
                                        {
                                            Arguments: [
                                        Expr.RecordAccess { Value: Expr.Variable ownerVar } access, Expr.Variable id, var fallback]
                                        } lookup
                                    },
                                    Expr.Match binding, Expr.Case { Value: Expr.Call validate, Clauses: [var success, var rejected] } choice]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom error },
                                Erlang.Pattern.Variable reason]
                                }], Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom unchanged },
                                    Expr.RecordAccess data]
                                }
                            }]
                        } decision
                    }]
                || ok.Equals(error) || !IndependentVariables(
                    inputs,
                    resource,
                    name,
                    kind
                ) || inputs.Any(IsWildcard)
                || !DistinctBindings(resource, name, kind) || !IndependentVariables(inputs, reason) || source.Name != key.Name || ownerVar.Name != record.Name
                || id.Name != name.Name || !SameRecord(data, access) || !MatchesVariables(release.Arguments, resource) || !MatchesVariables(identify.Arguments, key)
                || !TryFoldSourceConstant(options, out var flags) || !TryFoldSourceConstant(fallback, out var missing)
                || !new[] { acquire, release, identify, lookup, validate }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasForwardedRecordInput(function, 1, access) || success.Guard is not null || rejected.Guard is not null)
                return false;

            var bound = inputs.Cast<Erlang.Pattern.Variable>().Concat([resource, name, kind]).ToArray();
            bool paired = binding.Pattern is Erlang.Pattern.Tuple;
            int slots = inputs.Count + (paired ? 3 : 4);
            int recordSlot = slots - 2;
            int pathSlot = slots - 1;
            Action<BeamSourceLocation, int, int, int> emit;
            if (paired)
            {
                if (inputs is not [_, _, Erlang.Pattern.Variable items]
                    || binding is not { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable info, Erlang.Pattern.Variable more] }, Value: Expr.Call read }
                    || !MatchesVariables(read.Arguments, key) || !TryResolveOrdinaryCallTarget(read, out _) || !HasFixedTupleCallResult(read, 2)
                    || !MatchesVariables(
                        validate.Arguments,
                        items,
                        key,
                        info
                    ) || !ReturnsFoldPair(validate)
                    || success.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable list, Erlang.Pattern.Literal expected] }]
                    || !DistinctBindings([.. bound, info, more, list]) || rejected.Patterns is not [Erlang.Pattern.Variable unused]
                    || !IndependentVariables([unused], [.. bound, info, more]) || !TryFoldSourceConstant(rejected.Body, out var alternative)
                    || ReadDeferredEnvelope(
                        success.Body,
                        [.. bound, info, more, list],
                        access,
                        info,
                        more,
                        kind,
                        null,
                        new Dictionary<string, int> { [list.Name] = 2, [record.Name] = 3, [kind.Name] = 1, [key.Name] = 4 }
                    ) is not { } envelope)
                    return false;

                emit = (
                    at,
                    _,
                    reject,
                    _
                ) =>
                {
                    SaveOutgoingX(0, 2);
                    ReloadOutgoingY(pathSlot, 0);
                    at = EmitBranchCall(read, at);
                    SaveRequestField(0, 0, 1);
                    SaveRequestField(0, 1, 0);
                    ReloadOutgoingY(1, 2);
                    ReloadOutgoingY(pathSlot, 1);
                    ReloadOutgoingY(3, 0);
                    ClearDetailSlots(3);
                    at = EmitBranchCall(validate, at);
                    SaveRequestField(0, 0, 3);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(expected.Value);
                    ReloadOutgoingY(1, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, slots - 1);
                    EmitDeferredEnvelope(envelope, slots - 1, at);
                    Mark(reject);
                    owner.EmitConstant(alternative, 0);
                    owner.EmitFrameReturn(slots);
                };
            }
            else
            {
                if (inputs is not [_, _, Erlang.Pattern.Variable start, Erlang.Pattern.Variable end, Erlang.Pattern.Variable info, Erlang.Pattern.Variable more]
                    || binding is not { Pattern: Erlang.Pattern.Variable size, Value: Expr.Call measure } || !TryResolveOrdinaryCallTarget(measure, out _)
                    || !MatchesVariables(
                        measure.Arguments,
                        start,
                        end,
                        info
                    ) || !MatchesVariables(
                        validate.Arguments,
                        start,
                        end,
                        info
                    )
                    || success.Patterns is not [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom yes },
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c]
                    }]
                    || rejected.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom no }, Erlang.Pattern.Variable detail] }]
                    || !DistinctBindings([.. bound, size, a, b, c]) || !DistinctBindings([.. bound, size, detail])
                    || !IsTagImpliedByWidth(validate, 4, yes) || !IsTagImpliedByWidth(validate, 2, no)
                    || ReadCallResultUnion(validate) != (AtomTypeBits | TupleTypeBits)
                    || ReadCallArgumentConstructions(
                        [rejected.Body],
                        -1,
                        new Dictionary<string, int>(),
                        registerValue: detail.Name
                    ) is not { } alternative
                    || ReadDeferredEnvelope(
                        success.Body,
                        [.. bound, size, a, b, c],
                        access,
                        info,
                        more,
                        kind,
                        size,
                        new Dictionary<string, int> { [key.Name] = pathSlot, [start.Name] = 7, [end.Name] = 6 }
                    ) is not { } envelope)
                    return false;

                emit = (
                    at,
                    accept,
                    reject,
                    invalid
                ) =>
                {
                    at = Forward(measure, 3, at);
                    at = Forward(validate, 2, at);
                    SaveOutgoingX(0, 1);
                    owner.EmitTupleArityDispatch(invalid, [(2, reject), (4, accept)], selectorType: AtomTypeBits | TupleTypeBits);
                    Mark(accept);
                    ReloadOutgoingY(5, 0);
                    ClearDetailSlots(5);
                    EmitDeferredEnvelope(envelope, slots, at);
                    Mark(reject);
                    EmitOwnedRecordHeap(alternative.Constructions.Sum(op => op.HeapWords), 0);
                    owner.EmitTuplePart(
                        1,
                        1,
                        0,
                        YRegisterTag
                    );
                    EmitCallArgumentConstructions(alternative, -1, heapChecked: true);
                    owner.EmitFrameReturn(slots);
                };
            }

            int process = Label();
            int acceptLabel = paired ? 0 : Label();
            int rejectLabel = Label();
            int failed = Label();
            int invalidLabel = paired ? 0 : Label();
            int bad = Label();
            EmitFrameAllocation(inputs.Count, slots);
            EmitFrameInitialization(0, slots - inputs.Count);
            for (int i = inputs.Count - 1; i >= 0; i--)
                SaveOutgoingX(i, pathSlot - i);

            owner.EmitConstant(flags, 1);
            var previous = EmitBranchCall(acquire, location);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            EmitTagPair(
                1,
                error,
                failed,
                ok,
                process,
                bad
            );
            Mark(process);
            owner.EmitTuplePart(0, 1, 0);
            previous = EmitBranchCall(release, previous);
            ReloadOutgoingY(pathSlot, 0);
            previous = EmitBranchCall(identify, previous);
            owner.EmitTuplePart(
                recordSlot,
                access.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(missing, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            previous = EmitBranchCall(lookup, previous);
            emit(
                previous,
                acceptLabel,
                rejectLabel,
                invalidLabel
            );
            Mark(failed);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTuplePart(
                recordSlot,
                data.Index,
                0,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(unchanged.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(slots);
            if (!paired)
                EmitBooleanCaseFailure(invalidLabel, CaseSourceLocation(choice));

            EmitBooleanCaseFailure(bad, CaseSourceLocation(decision));

            return true;

            BeamSourceLocation Forward(Expr.Call call, int spill, BeamSourceLocation at)
            {
                ReloadOutgoingY(6, 1);
                ReloadOutgoingY(7, 3);
                SaveOutgoingX(0, spill);
                ReloadOutgoingY(5, 2);
                owner.MoveToX0(XRegisterTag, 3);

                return EmitBranchCall(call, at);
            }

            bool ReturnsFoldPair(Expr.Call call) => HasFixedTupleCallResult(call, 2)
                || call is { Module: null, DynamicRemote: false } && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                && !owner.IsDeclaredNative((target.Name, target.Arity)) && target.Clauses.All(row => row.Body is Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.MapFoldLeft, DynamicRemote: false, Arguments.Count: 3
                });
        }

        private DeferredEnvelope? ReadDeferredEnvelope(
            Expr body,
            Erlang.Pattern.Variable[] bound,
            Expr.RecordAccess record,
            Erlang.Pattern.Variable info,
            Erlang.Pattern.Variable tail,
            Erlang.Pattern.Variable kind,
            Erlang.Pattern.Variable? size,
            IReadOnlyDictionary<string, int> args
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable head,
                        Value: Expr.List { Tail: Expr.Variable previous } fields
                    }, ..,
                    Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom result }, Expr.List
                        {
                            Items: [Expr.Tuple
                            {
                                Items: [
                        Expr.Literal { Value: Atom outer }, Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, Expr.Variable header, var value] }]
                            }],
                            Tail: Expr.RecordAccess data
                        }]
                    }]
                } sequence
                || head.Name != header.Name || !SameRecord(data, record) || tail.Name != previous.Name)
                return null;

            Expr.FunctionReference reference;
            Expr.List arguments;
            if (size is null)
            {
                if (sequence.Items is not [_, Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable pair,
                        Value: Expr.Tuple { Items: [Expr.FunctionReference local, Expr.List list] }
                    }, _]
                    || value is not Expr.Variable input || input.Name != pair.Name || !DistinctBindings([.. bound, head, pair]))
                    return null;

                reference = local;
                arguments = list;
            }
            else
            {
                if (sequence.Items is not [_, Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.FunctionReference local },
                        Expr.Match { Pattern: Erlang.Pattern.Variable values, Value: Expr.List list }, _]
                    || value is not Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }
                    || first.Name != callback.Name || second.Name != values.Name || !DistinctBindings([.. bound, head, callback, values]))
                    return null;

                reference = local;
                arguments = list;
            }

            if (!entries.TryGetValue((reference.Name, reference.Arity), out int entry) || arguments.Tail is not null)
                return null;

            var projections = arguments.Items.TakeWhile(item => item is Expr.RecordAccess).Cast<Expr.RecordAccess>().ToArray();
            if (projections.Any(field => !SameRecord(field, record)) || projections.Length + 3 >= FirstReservedXRegister)
                return null;

            var slots = new List<int>();
            foreach (var argument in arguments.Items.Skip(projections.Length))
            {
                if (argument is not Expr.Variable variable || !args.TryGetValue(variable.Name, out int slot))
                    return null;

                slots.Add(slot);
            }

            if (slots.Count == 0)
                return null;

            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [tail.Name] = size is null ? 0 : 4 };
            if (size is not null)
            {
                saved.Add(size.Name, 2);
                saved.Add(kind.Name, 3);
                saved.Add(info.Name, 5);
            }

            var transformed = new List<Expr>();
            Expr.Call? convert = null;
            RenderedColumns? render = null;
            foreach (Expr field in fields.Items)
            {
                if (TryFoldSourceConstant(field, out var constant))
                {
                    transformed.Add(new Expr.Literal(constant));
                    continue;
                }

                if (field is not Expr.Tuple { Items: [Expr.Literal key, var payload] } column)
                    return null;

                if (payload is Expr.Call call && convert is null && MatchesVariables(call.Arguments, info) && TryResolveOrdinaryCallTarget(call, out _))
                {
                    convert = call;
                    transformed.Add(column with { Items = [key, new Expr.Variable(info.Name)] });
                }
                else if (payload is Expr.List list && size is not null && convert is not null && render is null
                    && ReadRenderedColumns(
                        list,
                        bound[^3],
                        bound[^2],
                        bound[^1],
                        null,
                        false
                    ) is { } columns)
                {
                    render = columns;
                    transformed.Add(column with { Items = [key, new Expr.Variable(bound[^1].Name)] });
                }
                else if (payload is Expr.Variable scalar && size is not null && (scalar.Name == size.Name || scalar.Name == kind.Name))
                    transformed.Add(column);
                else
                    return null;
            }

            string register = size is null ? info.Name : bound[^1].Name;
            if (convert is null || (size is null) != (render is null)
                || ReadCallArgumentConstructions(
                    [fields with { Items = transformed.ToArray() }],
                    -1,
                    saved,
                    registerValue: register
                ) is not { } plan)
                return null;

            return new(
                result,
                outer,
                inner,
                data,
                reference,
                entry,
                projections,
                slots.ToArray(),
                convert,
                plan,
                render
            );
        }

        private void EmitDeferredEnvelope(DeferredEnvelope envelope, int slots, BeamSourceLocation at)
        {
            at = EmitBranchCall(envelope.Convert, at);
            if (envelope.Rendered is { } render)
            {
                for (int i = 0; i < render.Calls.Length; i++)
                {
                    owner.EmitTuplePart(
                        1,
                        i + 1,
                        1,
                        YRegisterTag
                    );
                    SaveOutgoingX(0, i == 0 ? 5 : i - 1);
                    owner.MoveToX0(XRegisterTag, 1);
                    at = EmitBranchCall(render.Calls[i], at);
                }
            }

            owner.EmitClosureAllocation(envelope.HeapWords, 1, 1);
            if (envelope.Rendered is { } rendered)
                EmitCallArgumentConstructions(rendered.Plan, -1, heapChecked: true);

            EmitCallArgumentConstructions(envelope.Header, -1, heapChecked: true);
            owner.EmitDeclaredFunctionReference(envelope.Reference, envelope.Entry, 1);
            int recordSlot = slots - 2;
            for (int i = 0; i < envelope.Projections.Length; i++)
                owner.EmitTuplePart(
                    recordSlot,
                    envelope.Projections[i].Index,
                    2 + i,
                    YRegisterTag
                );

            int spine = envelope.Projections.Length + 2;
            EmitWindowSingleton(YRegisterTag, envelope.Arguments[^1], spine);
            for (int i = envelope.Arguments.Length - 2; i >= 0; i--)
            {
                owner.Op(PutList, YRegisterTag, envelope.Arguments[i]);
                owner.Operand(XRegisterTag, spine);
                owner.Operand(XRegisterTag, spine);
            }

            while (spine > 2)
            {
                owner.Op(PutList, XRegisterTag, spine - 1);
                owner.Operand(XRegisterTag, spine);
                owner.Operand(XRegisterTag, --spine);
            }

            int tail = envelope.Projections.Length == 0 ? 2 : 3;
            if (tail == 3)
                owner.EmitTuplePart(
                    recordSlot,
                    envelope.Data.Index,
                    tail,
                    YRegisterTag
                );

            owner.EmitTagMatchTuple(1, (XRegisterTag, 1), (XRegisterTag, 2));
            if (tail == 2)
                owner.EmitTuplePart(
                    recordSlot,
                    envelope.Data.Index,
                    tail,
                    YRegisterTag
                );

            owner.EmitTagMatchTuple(
                0,
                (AtomTag, owner.Intern(envelope.Inner.Name)),
                (XRegisterTag, 0),
                (XRegisterTag, 1)
            );
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(envelope.Outer.Name)), (XRegisterTag, 0));
            EmitRecordCons(XRegisterTag, tail);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(envelope.Result.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(slots);
        }
    }
}
