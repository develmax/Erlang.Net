using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TransformedField(
            Expr.Call Call,
            int Entry,
            int Index,
            Term[] Extra,
            int? Shared = null,
            Term? BeforeContext = null
        );
        private sealed record RecordFieldProjection(int? Result, Term? Literal, int? Selection = null);

        private bool TryEmitTransformedRecordFields(FunctionDefinition function, int failure) =>
            function.Clauses is [var clause] && TryEmitTransformedRecordFields(function, clause, failure);

        private bool TryEmitTransformedRecordFields(
            FunctionDefinition function,
            Clause clause,
            int failure,
            int? nonTupleFailure = null
        )
        {
            if (clause is
                {
                    Patterns: [Erlang.Pattern.Variable recordInput, Erlang.Pattern.Variable forwardedState],
                    Guard: Expr.Call
                    {
                        Module: ErlangModuleNames.Module,
                        Function: AutoImportNames.IsRecord,
                        DynamicRemote: false,
                        Arguments: [Expr.Variable variable, Expr.Literal { Value: Atom name }, Expr.Literal { Value: Integer width }]
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom type }, ..] } unpack,
                            Value: Expr.Variable originalRecord
                        }, ..
                        ]
                    } assignments
                } && DistinctBindings(recordInput, forwardedState) && originalRecord.Name == recordInput.Name && variable.Name == recordInput.Name
                && name.Equals(type) && width.Value == unpack.Items.Count
                && unpack.Items.OfType<Erlang.Pattern.Variable>().All(value => value.Name != recordInput.Name)
                && assignments.Items.Count > 1 && assignments.Items.Skip(1).All(item =>
                    item is not Expr.Match { Pattern: Erlang.Pattern.Variable boundValue } || boundValue.Name != recordInput.Name))
            {
                clause = clause with
                {
                    Guard = null,
                    Patterns = [unpack, forwardedState],
                    Body = assignments with
                    {
                        Items = assignments.Items.Skip(1).ToArray()
                    }
                };
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || clause.Patterns is not
                [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple, Erlang.Pattern.Variable state]
                || IsWildcard(state) || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is Erlang.Pattern.Any)
                {
                    continue;
                }

                if (tuple.Items[index] is not Erlang.Pattern.Variable field || field.Name == state.Name
                    || !IsWildcard(field) && !fields.TryAdd(field.Name, index))
                {
                    return false;
                }
            }

            var calls = new List<TransformedField>();
            var selections = new List<(int Index, Expr.Case Choice, SortedSet<Atom> Keys)>();
            var selectedBindings = new Dictionary<string, int>(StringComparer.Ordinal);
            var bound = new Dictionary<string, int>(StringComparer.Ordinal);
            Expr.Fun? mapper = null;
            Term? key = null;
            string? callback = null;
            Expr body = clause.Body;
            if (body is Expr.Sequence sequence)
            {
                foreach (var assignment in sequence.Items.SkipLast(1))
                {
                    if (assignment is Expr.Literal)
                    {
                        continue;
                    }

                    if (assignment is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable variableName,
                            Value: Expr.Fun { SelfName: null } closure
                        } && calls.Count == 0 && mapper is null && !IsWildcard(variableName)
                        && !fields.ContainsKey(variableName.Name) && variableName.Name != state.Name)
                    {
                        var scope = fields.Keys.Append(state.Name).ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
                        var captures = ClosureCaptures.Capture(closure, scope);
                        if (captures.Count != 1 || !captures.ContainsKey(state.Name))
                        {
                            return false;
                        }

                        mapper = closure;
                        callback = variableName.Name;
                        continue;
                    }

                    if (assignment is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable choice,
                            Value: Expr.Case { Value: Expr.Variable sourceField } select
                        }
                        && calls.Count == 0 && mapper is null && !IsWildcard(choice)
                        && fields.TryGetValue(sourceField.Name, out int fieldIndex)
                        && !fields.ContainsKey(choice.Name) && choice.Name != state.Name
                        && ReadOptionalAtomMap(select, sourceField.Name) is { } alternatives
                        && selectedBindings.TryAdd(choice.Name, selections.Count))
                    {
                        selections.Add((fieldIndex, select, alternatives));
                        continue;
                    }

                    if (assignment is not Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.Call invoke }
                        || IsWildcard(local) || fields.ContainsKey(local.Name) || state.Name == local.Name
                        || selectedBindings.ContainsKey(local.Name) || local.Name == callback || !bound.TryAdd(local.Name, calls.Count) || !ReadInvocation(invoke))
                    {
                        return false;
                    }
                }

                body = sequence.Items[^1];
            }

            if (body is not Expr.RecordConstruction { Wildcard: null } record)
            {
                return false;
            }

            var output = new List<RecordFieldProjection>();
            foreach (var item in RecordExpressions.Create(record).Items)
            {
                if (item is Expr.Variable value && bound.TryGetValue(value.Name, out int saved))
                {
                    output.Add(new(saved, null));
                }
                else if (item is Expr.Variable selectedField && selectedBindings.TryGetValue(selectedField.Name, out int selection))
                {
                    output.Add(new(null, null, selection));
                }
                else if (item is Expr.Call call && ReadInvocation(call))
                {
                    output.Add(new(calls.Count - 1, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                {
                    output.Add(new(null, constant));
                }
                else
                {
                    return false;
                }
            }

            if (calls.Count == 0 || output.Count >= FirstReservedXRegister
                || output.Where(member => member.Result.HasValue).Select(member => member.Result).Distinct().Count() != calls.Count
                || output.Where(member => member.Selection.HasValue).Select(member => member.Selection).Distinct().Count() != selections.Count
                || calls.Select(call => call.Index).Distinct().Count() != calls.Count)
            {
                return false;
            }

            bool ReadInvocation(Expr.Call invocation)
            {
                if (mapper is not null && calls.Count == 0)
                {
                    if (invocation.Arguments is not [var selector, Expr.Variable payload, Expr.Variable ctx, Expr.Variable fn]
                        || !TryFoldSourceConstant(selector, out var literal) || ctx.Name != state.Name || fn.Name != callback
                        || !fields.TryGetValue(payload.Name, out int selected) || !HasOrdinaryClosedTryTarget(invocation))
                    {
                        return false;
                    }

                    key = literal;
                    calls.Add(new(
                        invocation,
                        entries[(invocation.Function, invocation.Arguments.Count)],
                        selected,
                        []
                    ));

                    return true;
                }

                if (mapper is null && calls.Count == 1
                    && invocation.Arguments is [Expr.Variable secondField, var seed, Expr.Variable environment]
                    && environment.Name == state.Name && fields.TryGetValue(secondField.Name, out int selectedPosition)
                    && HasOrdinaryClosedTryTarget(invocation) && TryFoldSourceConstant(seed, out var initial))
                {
                    calls.Add(new(
                        invocation,
                        entries[(invocation.Function, 3)],
                        selectedPosition,
                        [],
                        BeforeContext: initial
                    ));

                    return true;
                }

                if (invocation.Arguments is not [Expr.Variable argument, Expr.Variable context, ..]
                    || context.Name != state.Name || !fields.TryGetValue(argument.Name, out int position)
                    || !HasOrdinaryClosedTryTarget(invocation))
                {
                    return false;
                }

                int arity = invocation.Arguments.Count;
                int entry = entries[(invocation.Function, arity)];
                if (invocation.Arguments is [_, _, Expr.Variable reused] && fields.TryGetValue(reused.Name, out int source))
                {
                    calls.Add(new(
                        invocation,
                        entry,
                        position,
                        [],
                        source
                    ));

                    return true;
                }

                if (ReadConstantArguments(invocation.Arguments.Skip(2)) is not { } constants)
                {
                    return false;
                }

                calls.Add(new(
                    invocation,
                    entry,
                    position,
                    constants
                ));

                return true;
            }
            int count = calls.Count;
            if (count > 1 && calls[1].BeforeContext is not null && (count != 2 || clause.Guard is not null || selections.Count != 0))
            {
                return false;
            }
            bool captured = calls[^1].Shared is not null;
            var guarded = new List<int>();

            bool ListGuard(Expr guard)
            {
                if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    return ListGuard(both.Left) && ListGuard(both.Right);
                }

                if (guard is not Expr.Call { Arguments: [Expr.Variable tested] } check
                    || !IsDirectStateBif(check, AutoImportNames.IsList, tested.Name)
                    || !fields.TryGetValue(tested.Name, out int position) || guarded.Contains(position))
                {
                    return false;
                }

                guarded.Add(position);

                return true;
            }

            var shared = calls.FindIndex(step => step.Shared is not null);
            if (selections.Count > 0 && (count < 2 || count == 2 && selections.Count != 1
                || clause.Guard is not null || shared >= 0 || mapper is not null || nonTupleFailure.HasValue
                || calls.Any(step => step.Extra.Length != 0)))
            {
                return false;
            }

            if (mapper is not null && (!captured || count < 3 || key is null))
            {
                return false;
            }

            if (count == 2)
            {
                if (shared >= 0 || clause.Guard is not null && (!ListGuard(clause.Guard)
                    || guarded[^1] != calls[1].Index || guarded.Count > 2
                    || guarded.Count == 2 && guarded[0] != calls[0].Index)
                    || calls.Any(step => step.Extra.Length is not (0 or 2)) || guarded.Count != 0 && calls.Any(step => step.Extra.Length != 0))
                {
                    return false;
                }
            }
            else if (clause.Guard is not null || calls.Any(step => step.Extra.Length > 0)
                || shared >= 0 && (calls[shared].Shared != calls[0].Index || shared == 0
                    || calls.Count(step => step.Shared.HasValue) != 1))
            {
                return false;
            }

            if (nonTupleFailure.HasValue)
            {
                EmitProjectionTest(IsTuple, 0, nonTupleFailure.Value);
            }

            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                failure,
                nonTupleFailure.HasValue ? TupleTypeBits : 0
            );
            var results = new int[count];
            var previous = location;
            int finalFrame = count + selections.Count - 1;
            var errors = new Stack<(int Label, Expr.Case Decision, int Register)>();
            if (count == 1)
            {
                // The aggregate dies at its only projection. Keep both
                // source arguments live across allocation and save no Ys.
                EmitFrameAllocation(2, 0);
                owner.EmitTuplePart(0, calls[0].Index, 0);
                Invoke(calls[0]);
            }
            else if (count == 2 && selections.Count == 1)
            {
                // The second argument and the selection cross both calls.
                // The input tuple itself dies before the first call.
                EmitGeneralFrame(2, initializedByMoves: 2, slots: 3);
                SaveOutgoingX(1, 2);
                ProjectSaved(calls[1].Index, 1);
                var selection = selections[0];
                owner.EmitTuplePart(0, selection.Index, 1);
                errors.Push((EmitIdentitySelection(selection.Keys, 1, 0), selection.Choice, 1));
                owner.EmitTuplePart(0, calls[0].Index, 0);
                ReloadOutgoingY(2, 1);
                Invoke(calls[0]);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, finalFrame);
                owner.MoveToX0(XRegisterTag, 2);
                results[0] = 1;
                Invoke(calls[1]);
            }
            else if (count == 2)
            {
                for (int index = 0; index < guarded.Count; index++)
                {
                    owner.EmitTuplePart(0, guarded[index], 2 + index);
                    EmitProjectionTest(IsList, 2 + index, failure);
                }

                EmitFrameAllocation(2 + guarded.Count, 2);
                if (guarded.Count != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1 + guarded.Count,
                        YRegisterTag,
                        0
                    );
                }

                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    1
                );
                if (guarded.Count == 0)
                {
                    owner.EmitTuplePart(0, calls[0].Index, 1);
                    ProjectSaved(calls[1].Index, 0);
                    if (calls[0].Extra is [var first, var second])
                    {
                        owner.EmitConstant(first, 2);
                        owner.EmitConstant(second, 3);
                    }

                    owner.MoveToX0(XRegisterTag, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        XRegisterTag,
                        1
                    );
                }
                else if (guarded.Count == 1)
                {
                    owner.EmitTuplePart(0, calls[0].Index, 0);
                }
                else
                {
                    owner.MoveToX0(XRegisterTag, 2);
                }

                Invoke(calls[0]);
                bool seeded = calls[1].BeforeContext is not null;
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    seeded ? 1 : 2
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    seeded ? 2 : 1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                if (calls[1].BeforeContext is { } initial)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(initial, 1);
                    EmitRangeTrim(1, 1);
                }
                else if (calls[1].Extra is [var third, var fourth])
                {
                    owner.EmitConstant(fourth, 3);
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.EmitConstant(third, 2);
                    EmitRangeTrim(1, 1);
                }
                else
                {
                    EmitRangeTrim(1, 1);
                    owner.MoveToX0(XRegisterTag, 2);
                }

                Invoke(calls[1]);
            }
            else
            {
                int frame = count + selections.Count + (captured ? 1 : 0);
                int input = frame - 1;
                int context = input - 1;
                int reserve = context - 1;
                int free = shared >= 0 ? reserve - 1 : reserve;
                if (mapper is null)
                {
                    EmitFrameAllocation(2, frame);
                }
                else
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
                    owner.EmitClosureHeap(1, 2, 1);
                }
                EmitFrameInitialization(0, free + 1);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    context
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    input
                );
                foreach (var selection in selections)
                {
                    bool first = free == reserve;
                    owner.EmitTuplePart(
                        first ? 0 : input,
                        selection.Index,
                        0,
                        first ? XRegisterTag : YRegisterTag
                    );
                    errors.Push((EmitIdentitySelection(selection.Keys, 0, free--), selection.Choice, 0));
                }

                if (mapper is not null)
                {
                    EmitGeneralClosure(
                        mapper,
                        heapChecked: true,
                        destination: 3,
                        captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [state.Name] = 1 }
                    );
                    ProjectSaved(calls[0].Index, reserve);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        YRegisterTag,
                        reserve,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(key!, 0);
                }
                else if (shared >= 0)
                {
                    ProjectSaved(calls[0].Index, reserve);
                    owner.MoveToX0(YRegisterTag, reserve);
                }
                else
                {
                    bool saved = selections.Count != 0;
                    owner.EmitTuplePart(
                        saved ? input : 0,
                        calls[0].Index,
                        0,
                        saved ? YRegisterTag : XRegisterTag
                    );
                }

                Invoke(calls[0]);
                for (int index = 1; index < count; index++)
                {
                    var step = calls[index];
                    bool last = index == count - 1;
                    owner.EmitTuplePart(
                        input,
                        step.Index,
                        1,
                        YRegisterTag
                    );
                    int slot = last ? input : index == shared ? reserve : free--;
                    results[index - 1] = slot;
                    int temp = step.Shared.HasValue ? 3 : 2;
                    if (index == shared)
                    {
                        if (!last)
                        {
                            owner.MoveRegister(
                                YRegisterTag,
                                reserve,
                                XRegisterTag,
                                2
                            );
                        }

                        owner.MoveRegister(
                            YRegisterTag,
                            context,
                            XRegisterTag,
                            temp
                        );
                    }

                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        slot
                    );
                    if (index != shared)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            context,
                            XRegisterTag,
                            temp
                        );
                    }
                    else if (last)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            reserve,
                            XRegisterTag,
                            2
                        );
                    }

                    owner.MoveToX0(XRegisterTag, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        temp,
                        XRegisterTag,
                        1
                    );
                    if (last)
                    {
                        int drop = captured ? 2 : 1;
                        for (int old = 0; old < drop; old++)
                        {
                            int resultIndex = Array.IndexOf(
                                results,
                                old,
                                0,
                                count - 1
                            );
                            if (resultIndex >= 0)
                            {
                                owner.MoveRegister(
                                    YRegisterTag,
                                    old,
                                    YRegisterTag,
                                    context - old
                                );
                                results[resultIndex] = context - old;
                            }
                        }

                        EmitRangeTrim(drop, frame - drop);
                        for (int saved = 0; saved < count - 1; saved++)
                        {
                            results[saved] -= drop;
                        }
                    }

                    Invoke(step);
                }
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, output.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, output.Count);
            foreach (var item in output)
            {
                if (item.Result is int index)
                {
                    owner.Operand(index == count - 1 ? XRegisterTag : YRegisterTag, results[index]);
                }
                else if (item.Selection is int selection)
                {
                    owner.Operand(YRegisterTag, count == 2 ? 0 : finalFrame - 3 - selection);
                }
                else
                {
                    owner.LiteralOperand(item.Literal!);
                }
            }

            owner.EmitFrameReturn(finalFrame);
            foreach (var error in errors)
            {
                Mark(error.Label);
                if (CaseSourceLocation(error.Decision) is { } line)
                {
                    owner.EmitLine(line);
                }

                owner.Op(CaseEnd, XRegisterTag, error.Register);
            }

            return true;

            void Invoke(TransformedField step)
            {
                EmitSequenceDecoderCall(
                    step.Call,
                    null,
                    step.Entry,
                    ref previous
                );
            }

            void ProjectSaved(int index, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, slot);
            }
        }
    }
}
