using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private int EmitIdentitySelection(SortedSet<Atom> keys, int register, int slot)
        {
            var cases = keys.Reverse().Select(key => (Key: key, Target: Label())).ToArray();
            int rejected = Label();
            int join = Label();
            owner.EmitMembershipSelect(register, rejected, cases.Reverse().Select(item => ((Term)item.Key, item.Target)));
            foreach (var item in cases)
            {
                Mark(item.Target);
                owner.EmitConstant(item.Key, slot, YRegisterTag);
                if (item.Target != cases[^1].Target)
                {
                    JumpTo(join);
                }
            }

            Mark(join);

            return rejected;
        }

        private sealed record ConditionalField(
            int Index,
            Expr.Case? Select,
            Atom? Marker,
            Expr.Call? Call,
            SortedSet<Atom>? Atoms
        );

        private (Atom Marker, Expr.Call Call)? ReadConditionalCall(Expr.Case select, string source, string state)
        {
            if (select.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }],
                    Body: Expr.Literal { Value: Atom returned }
                },
                {
                    Guard: null, Patterns: [var wildcard], Body: Expr.Call
                    {
                        Arguments: [Expr.Variable payload, Expr.Variable shared, ..]
                    } call
                }
                ]
                || !marker.Equals(returned) || !IsEffectWildcard(wildcard)
                || payload.Name != source || shared.Name != state || !HasOrdinaryClosedTryTarget(call)
                || call.Arguments.Count >= FirstReservedXRegister
                || !call.Arguments.Skip(2).All(argument => AttributeLiteral.TryNormalizeConstant(argument, out _)))
            {
                return null;
            }

            return (marker, call);
        }

        private bool TryEmitSmallConditionalProduct(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound,
                            Value: Expr.Case { Value: Expr.Variable source } choice
                        }, .., var output
                        ] and var items
                    }
                }
                ]
                || items.Count > 3 || !DistinctBindings(state, bound)
                || ReadEventRecord(pattern) is not { Alias: null } input
                || input.Fields.ContainsKey(state.Name) || input.Fields.ContainsKey(bound.Name)
                || !input.Fields.TryGetValue(source.Name, out int index)
                || ReadConditionalCall(choice, source.Name, state.Name) is not { } first
                || first.Call.Arguments.Count != 2)
            {
                return false;
            }

            var tuple = output is Expr.RecordConstruction { Wildcard: null } record
                ? RecordExpressions.Create(record) : output as Expr.Tuple;
            if (tuple is not { Items: [Expr.Literal { Value: Atom tag }, ..] }
                || tuple.Items.Count is < 2 or >= FirstReservedXRegister)
            {
                return false;
            }

            // If the projected value is the only non-literal field, fold the
            // entire sentinel arm. Delay the frame until a call is necessary.
            if (items.Count == 2 && tuple.Items.Count >= 3
                && tuple.Items.Count(field => field is Expr.Variable usedValue && usedValue.Name == bound.Name) == 1)
            {
                int position = -1;
                var constants = new Term[tuple.Items.Count];
                bool folded = true;
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (tuple.Items[i] is Expr.Variable local && local.Name == bound.Name)
                    {
                        position = i;
                        constants[i] = first.Marker;
                    }
                    else if (TryFoldSourceConstant(tuple.Items[i], out var literal))
                    {
                        constants[i] = literal;
                    }
                    else
                    {
                        folded = false;
                        break;
                    }
                }

                if (folded)
                {
                    int compute = Label();
                    EmitDetailRecordTest(
                        0,
                        input.Count,
                        input.Tag,
                        failure
                    );
                    owner.EmitTuplePart(0, index, 0);
                    owner.EmitAtomTest(0, first.Marker.Name, compute);
                    owner.EmitLiteralReturn(Term.Tuple(constants));
                    Mark(compute);
                    EmitFrameAllocation(2, 0);
                    EmitBranchCall(first.Call, location);
                    EmitOwnedRecordHeap(constants.Length + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, constants.Length);
                    for (int i = 0; i < constants.Length; i++)
                    {
                        if (position == i)
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                        else
                        {
                            owner.LiteralOperand(constants[i]);
                        }
                    }
                    owner.EmitFrameReturn(0);

                    return true;
                }
            }

            if (items.Count == 2 && tuple.Items is [_, Expr.Call left, Expr.Call right, Expr.Variable suffix]
                && suffix.Name == bound.Name && left.Arguments is [Expr.Variable a, Expr.Variable leftContext]
                && right.Arguments is [Expr.Variable b, Expr.Variable rightContext]
                && leftContext.Name == state.Name && rightContext.Name == state.Name
                && input.Fields.TryGetValue(a.Name, out int leftIndex) && input.Fields.TryGetValue(b.Name, out int rightIndex)
                && leftIndex != rightIndex && leftIndex != index && rightIndex != index
                && HasOrdinaryClosedTryTarget(left) && HasOrdinaryClosedTryTarget(right))
            {
                int project = Label();
                int continueCalls = Label();
                EmitDetailRecordTest(
                    0,
                    input.Count,
                    input.Tag,
                    failure
                );
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                owner.EmitTuplePart(0, index, 0);
                owner.EmitAtomTest(0, first.Marker.Name, project);
                owner.EmitConstant(first.Marker, 0, YRegisterTag);
                JumpTo(continueCalls);
                Mark(project);
                EmitBranchCall(first.Call, location);
                SaveOutgoingX(0, 0);
                Mark(continueCalls);

                // The join retains the source tuple rather than projecting
                // both remaining fields into separate slots across the call.
                EmitSavedRecordField(2, leftIndex, 0);
                ReloadOutgoingY(1, 1);
                var at = EmitBranchCall(left, location);
                EmitSavedRecordField(2, rightIndex, 1);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(1, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 2);
                EmitBranchCall(right, at);
                EmitOwnedRecordHeap(5, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            if (tuple.Items.Count > 3)
            {
                return false;
            }

            bool reversed = tuple.Items[1] is not Expr.Variable head || head.Name != bound.Name;
            if (tuple.Items.Count == 2)
            {
                if (reversed || items.Count != 2)
                {
                    return false;
                }

                int call = Label();
                EmitDetailRecordTest(
                    0,
                    input.Count,
                    input.Tag,
                    failure
                );
                owner.EmitTuplePart(0, index, 0);
                owner.EmitAtomTest(0, first.Marker.Name, call);
                owner.EmitLiteralReturn(Term.Tuple(tag, first.Marker));
                Mark(call);
                EmitFrameAllocation(2, 0);
                EmitBranchCall(first.Call, location);
                EmitTaggedRegisterResult(tag);
                owner.EmitFrameReturn(0);

                return true;
            }

            if (reversed && (tuple.Items[2] is not Expr.Variable tail || tail.Name != bound.Name))
            {
                return false;
            }

            Expr other = tuple.Items[reversed ? 1 : 2];
            Expr.Call? next = null;
            Atom? marker = null;
            Action<Action>? tagged = null;
            int last;
            if (items.Count == 3)
            {
                if (items[1] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Case { Value: Expr.Variable second } select
                    }
                    || !DistinctBindings(result, state, bound) || input.Fields.ContainsKey(result.Name)
                    || other is not Expr.Variable used || used.Name != result.Name
                    || !input.Fields.TryGetValue(second.Name, out last))
                {
                    return false;
                }

                if (ReadConditionalCall(select, second.Name, state.Name) is { } step)
                {
                    marker = step.Marker;
                    next = step.Call;
                }
                else
                {
                    var boundNames = new HashSet<string>(input.Fields.Keys, StringComparer.Ordinal) { state.Name, bound.Name, result.Name };
                    tagged = ReadOptionalTaggedField(
                        select,
                        second.Name,
                        state.Name,
                        boundNames
                    );
                    if (tagged is null)
                    {
                        return false;
                    }
                }
            }
            else if (other is Expr.Call { Arguments: [Expr.Variable field, _] } direct && HasOrdinaryClosedTryTarget(direct)
                && input.Fields.TryGetValue(field.Name, out last))
            {
                next = direct;
            }
            else
            {
                return false;
            }

            if (last == index || next is not null
                && (next.Arguments is not [Expr.Variable value, Expr.Variable shared] || shared.Name != state.Name
                    || !input.Fields.TryGetValue(value.Name, out int usedField) || usedField != last))
            {
                return false;
            }

            // Project in tuple order. When the first operation reads the
            // later field, that last projection may overwrite the tuple.
            int invoke = Label();
            int join = Label();
            int register = index < last ? 1 : 0;
            EmitDetailRecordTest(
                0,
                input.Count,
                input.Tag,
                failure
            );
            EmitGeneralFrame(2, initializedByMoves: 2, slots: 3);
            SaveOutgoingX(1, 2);
            if (register == 1)
            {
                owner.EmitTuplePart(0, index, register);
            }

            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, last);
            owner.Operand(YRegisterTag, 1);
            if (register == 0)
            {
                owner.EmitTuplePart(0, index, register);
            }

            owner.EmitAtomTest(register, first.Marker.Name, invoke);
            owner.EmitConstant(first.Marker, 0, YRegisterTag);
            JumpTo(join);
            Mark(invoke);
            if (register == 1)
            {
                owner.MoveToX0(XRegisterTag, 1);
                ReloadOutgoingY(2, 1);
            }

            EmitBranchCall(first.Call, location);
            SaveOutgoingX(0, 0);
            Mark(join);
            if (tagged is not null)
            {
                tagged(() => EmitSmallConditionalResult(
                    tag,
                    reversed,
                    null,
                    3
                ));

                return true;
            }
            EmitSmallConditionalContinuation(
                tag,
                reversed,
                marker,
                next!
            );

            return true;
        }

        private void EmitSmallConditionalContinuation(
            Atom tag,
            bool reversed,
            Atom? marker,
            Expr.Call next
        )
        {
            if (marker is not null)
            {
                int reduce = Label();
                owner.Op(ExactEqualTest, LabelTag, reduce);
                owner.Operand(YRegisterTag, 1);
                owner.LiteralOperand(marker);
                EmitSmallConditionalResult(
                    tag,
                    reversed,
                    marker,
                    3
                );
                Mark(reduce);
            }

            ReloadOutgoingY(2, 1);
            owner.MoveToX0(YRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(next, location);
            EmitSmallConditionalResult(
                tag,
                reversed,
                null,
                1
            );
        }

        private void EmitSmallConditionalResult(
            Atom tag,
            bool reversed,
            Atom? known,
            int frame
        )
        {
            EmitOwnedRecordHeap(4, known is null ? 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            if (!reversed)
            {
                owner.Operand(YRegisterTag, 0);
            }

            if (known is null)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.LiteralOperand(known);
            }

            if (reversed)
            {
                owner.Operand(YRegisterTag, 0);
            }

            owner.EmitFrameReturn(frame);
        }

        private Action<Action>? ReadOptionalTaggedField(
            Expr body,
            string input,
            string context,
            HashSet<string> bound
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Literal sentinel }, ..]
                } choice
                || selector.Name != input || !absent.Equals(sentinel.Value) || choice.Clauses.Count < 3)
            {
                return null;
            }

            var arms = new Dictionary<Atom, Expr.Call>();
            foreach (var row in choice.Clauses.Skip(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field]
                        }]
                    }
                    || bound.Contains(field.Name) || IsWildcard(field))
                {
                    return null;
                }

                var call = row.Body switch
                {
                    Expr.Tuple { Items: [Expr.Literal tag, Expr.Call invoke] } when tag.Value.Equals(key) => invoke,
                    Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: Expr.Call invoke },
                        Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable projected] }]
                    }
                        when tag.Value.Equals(key) && !IsWildcard(variable) && !bound.Contains(variable.Name)
                            && variable.Name != field.Name && variable.Name == projected.Name => invoke,
                    _ => null
                };
                if (call is null || !HasOrdinaryClosedTryTarget(call) || call.Arguments is not [Expr.Variable argument, Expr.Variable environment]
                    || argument.Name != field.Name || environment.Name != context
                    || !arms.TryAdd(key, call))
                {
                    return null;
                }
            }

            return success =>
            {
                var cases = arms.OrderByDescending(entry => entry.Key, MapKeyOrder)
                    .Select(entry => (entry.Key, entry.Value, Target: Label())).ToArray();
                int missing = Label();
                int join = Label();
                int invalid = Label();
                owner.Op(IsTuple, LabelTag, missing);
                owner.Operand(YRegisterTag, 1);
                owner.Op(TestArity, LabelTag, invalid);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitSavedRecordField(1, 0, 0);
                EmitSavedRecordField(1, 1, 1);
                owner.EmitMembershipSelect(0, invalid, cases.Reverse().Select(entry => ((Term)entry.Key, entry.Target)));
                foreach (var (tag, invoke, target) in cases)
                {
                    Mark(target);
                    owner.MoveToX0(XRegisterTag, 1);
                    ReloadOutgoingY(2, 1);
                    EmitFrameInitialization(1, 3);
                    EmitBranchCall(invoke, owner.lastEmittedLine);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag);
                    owner.Operand(XRegisterTag, 0);
                    JumpTo(join);
                }
                Mark(missing);
                EmitColumnComparison(
                    1,
                    absent,
                    invalid,
                    tag: YRegisterTag
                );
                owner.EmitConstant(absent, 0);
                Mark(join);

                success();
                Mark(invalid);
                if (choice.SourceLine > 0)
                {
                    owner.EmitLine(new BeamSourceLocation(choice.PreprocessorFile ?? location.File, choice.SourceLine));
                }
                owner.Op(CaseEnd, YRegisterTag, 1);
            };
        }

        // Each conditional produces one field of the outgoing product. Keep
        // the original aggregate across calls and project on first demand.
        private bool TryEmitConditionalRecordFields(FunctionDefinition function, int failure) =>
            function.Clauses is [var row] && CanEmitClosedTryTuple(function) && !function.IsInlineFailure
            && TryEmitConditionalRecordFields(row, null, failure);

        private bool TryEmitConditionalRecordFields(Clause row, Atom? omitted, int failure)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [.., var result] and var items }
                }
                || IsWildcard(state) || ReadEventRecord(pattern) is not { Alias: null } input
                || input.Fields.ContainsKey(state.Name) || items.Count < 3 || items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var tuple = result is Expr.RecordConstruction { Wildcard: null } record
                ? RecordExpressions.Create(record) : result as Expr.Tuple;
            if (tuple is not { Items: [Expr.Literal { Value: Atom }, ..] }
                || tuple.Items.Count < items.Count || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var bound = new HashSet<string>(input.Fields.Keys, StringComparer.Ordinal) { state.Name };
            // Declarations may interleave defaults and computed fields. Only
            // the latter occupy registers, in evaluation order.
            var fields = new List<ConditionalField>();
            var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < items.Count; i++)
            {
                if (items[i] is Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable destination,
                        Value: Expr.Call { Arguments: [Expr.Variable argument, Expr.Variable contextVariable] } direct
                    }
                    && input.Fields.TryGetValue(argument.Name, out int projection)
                    && contextVariable.Name == state.Name && !IsWildcard(destination)
                    && fields.All(step => step.Select is null) && HasOrdinaryClosedTryTarget(direct)
                    && bound.Add(destination.Name))
                {
                    bindings.Add(destination.Name, i);
                    fields.Add(new(
                        projection,
                        null,
                        null,
                        direct,
                        null
                    ));
                    continue;
                }

                if (items[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable target, Value: Expr.Case { Value: Expr.Variable source } select
                    }
                    || !input.Fields.TryGetValue(source.Name, out int index)
                    || IsWildcard(target) || !bound.Add(target.Name))
                {
                    return false;
                }

                bindings.Add(target.Name, i);
                if (ReadOptionalAtomMap(select, source.Name) is { } alternatives)
                {
                    fields.Add(new(
                        index,
                        select,
                        null,
                        null,
                        alternatives
                    ));
                    continue;
                }

                if (ReadConditionalCall(select, source.Name, state.Name) is not { } step)
                {
                    return false;
                }

                fields.Add(new(
                    index,
                    select,
                    step.Marker,
                    step.Call,
                    null
                ));
            }

            if (fields[^1].Marker is null || fields.Count == 2)
            {
                return false;
            }

            var output = new List<RecordFieldProjection>();
            foreach (var member in tuple.Items)
            {
                if (member is Expr.Variable variable && bindings.Remove(variable.Name, out int resultIndex))
                {
                    output.Add(new(resultIndex, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(member, out Term literal))
                {
                    output.Add(new(null, literal));
                }
                else
                {
                    return false;
                }
            }

            if (bindings.Count != 0)
            {
                return false;
            }

            int frame = fields.Count + 1;
            int context = frame - 2;
            int tupleSlot = frame - 1;
            int nonTuple = omitted is null ? 0 : Label();
            var errors = new List<(int Label, Expr.Case Select)>();
            if (omitted is not null)
            {
                EmitProjectionTest(IsTuple, 0, nonTuple);
                EmitDetailRecordTest(
                    0,
                    input.Count,
                    input.Tag,
                    failure,
                    TupleTypeBits
                );
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    input.Count,
                    input.Tag,
                    failure
                );
            }
            EmitGeneralFrame(2, initializedByMoves: 2, slots: frame);
            SaveOutgoingX(1, context);
            SaveOutgoingX(0, tupleSlot);
            for (int i = 0; i < fields.Count; i++)
            {
                var field = fields[i];
                int slot = context - 1 - i;
                // With a direct predecessor X0 still owns its result. Project
                // into X1 before committing that result to the next free slot.
                int register = i > 0 && fields[i - 1].Select is null ? 1 : 0;
                owner.EmitTuplePart(
                    i == 0 ? 0 : tupleSlot,
                    field.Index,
                    register,
                    i == 0 ? XRegisterTag : YRegisterTag
                );
                if (register != 0)
                {
                    SaveOutgoingX(0, slot + 1);
                    if (slot < 0 || field.Atoms is not null)
                    {
                        owner.MoveToX0(XRegisterTag, register);
                        register = 0;
                    }
                }

                if (field.Select is null)
                {
                    if (register != 0)
                    {
                        ReloadOutgoingY(context, 2);
                        owner.MoveToX0(XRegisterTag, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            1
                        );
                    }

                    EmitBranchCall(field.Call!, location);
                    continue;
                }

                if (field.Atoms is { } keys)
                {
                    errors.Add((EmitIdentitySelection(keys, register, slot), field.Select));
                    continue;
                }

                int done = Label();
                if (slot < 0)
                {
                    owner.Op(ExactNotEqualTest, LabelTag, done);
                    owner.Operand(XRegisterTag, register);
                    owner.LiteralOperand(field.Marker!);
                }
                else
                {
                    int invoke = Label();
                    owner.EmitAtomTest(register, field.Marker!.Name, invoke);
                    owner.EmitConstant(field.Marker!, slot, YRegisterTag);
                    JumpTo(done);
                    Mark(invoke);
                }

                var call = field.Call!;
                if (register != 0)
                {
                    owner.MoveToX0(XRegisterTag, register);
                }

                for (int offset = 2; offset < call.Arguments.Count; offset++)
                {
                    int position = i == 0 ? call.Arguments.Count + 1 - offset : offset;
                    owner.EmitConstant(call.Arguments[position], position);
                }

                if (i != 0)
                {
                    ReloadOutgoingY(context, 1);
                }

                if (slot < 0)
                {
                    EmitFrameInitialization(context, frame);
                }

                EmitBranchCall(call, location);
                if (slot >= 0)
                {
                    SaveOutgoingX(0, slot);
                }

                Mark(done);
            }

            EmitOwnedRecordHeap(output.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, output.Count);
            foreach (var member in output)
            {
                if (member.Result is int resultIndex)
                {
                    int slot = context - 1 - resultIndex;
                    owner.Operand(slot < 0 ? XRegisterTag : YRegisterTag, Math.Max(slot, 0));
                }
                else
                {
                    owner.LiteralOperand(member.Literal!);
                }
            }

            owner.EmitFrameReturn(frame);
            if (omitted is not null)
            {
                EmitTransformOmission(omitted, nonTuple, failure);
            }

            foreach (var (label, select) in errors.AsEnumerable().Reverse())
            {
                Mark(label);
                EmitCaseEnd(CaseSourceLocation(select));
            }

            return true;
        }
    }
}
