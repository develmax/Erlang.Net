using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEventProcessing(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                2 => TryEmitEnvelopeProcessing(function, failure) || TryEmitProtectedPairList(function),
                3 => TryEmitProvenRecordSwitch(function),
                _ => false
            };
        }

        // A union of one sentinel and triples is enough to split a case by
        // is_tuple. Eliding the list element tests needs the stronger proof.
        private bool HasEnvelopeResult(Expr.Call call, Atom sentinel, bool requirePairs)
        {
            if (call is not { Module: null, DynamicRemote: false }
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                || target.IsInlineFailure || owner.IsDeclaredNative((target.Name, target.Arity)))
            {
                return false;
            }

            var active = new HashSet<(string, int)>();

            return target.Clauses.All(row => row.Body is Expr.Literal literal && sentinel.Equals(literal.Value)
                || row.Body is Expr.Tuple { Items: [_, _, var payload] } && (!requirePairs || Pairs(payload)));

            bool Pairs(Expr expression)
            {
                if (IsNilExpression(expression))
                {
                    return true;
                }

                if (expression is Expr.List list)
                {
                    return list.Items.All(item => item is Expr.Tuple { Items.Count: 2 })
                        && (list.Tail is null || Pairs(list.Tail));
                }

                if (expression is Expr.Case decision)
                {
                    return decision.Clauses.All(row => Pairs(row.Body));
                }

                if (expression is not Expr.Call { Module: null, DynamicRemote: false } invoke
                    || !localFunctions.TryGetValue((invoke.Function, invoke.Arguments.Count), out var producer)
                    || producer.IsInlineFailure || owner.IsDeclaredNative((producer.Name, producer.Arity)))
                {
                    return false;
                }

                var key = (producer.Name, producer.Arity);
                if (!active.Add(key))
                {
                    return true;
                }

                bool proven = producer.Clauses.All(row => Pairs(row.Body));
                active.Remove(key);

                return proven;
            }
        }

        private sealed record PairListPlan(
            EventRecord State,
            Expr.Call Invoke,
            Expr.Call Recover,
            Expr.Call Recur,
            Term? Literal,
            int? Field,
            InterpolatedParts? Format
        );

        private PairListPlan? ReadProvenPairList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var record, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                        Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Try
                            {
                                Body: Expr.Call invoke, After: null,
                                Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable pass }],
                                Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var stack] }],
                                    Body: Expr.Call
                                    {
                                        Arguments: [Expr.Variable saved, var text, Expr.List { Tail: null } arguments]
                                    } recover
                                }]
                            }
                        },
                            Expr.List { Items: [Expr.Variable result], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var nil], Body: var done }]
                || ReadClosedListPattern(nil) is not Nil || !IsNilExpression(done) || !IsWildcard(kind)
                || !IsWildcard(reason) || !IsWildcard(stack) || value.Name != pass.Name || result.Name != bound.Name
                || !TryResolveOrdinaryCallTarget(invoke, out _) || !TryResolveOrdinaryCallTarget(recover, out _)
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, 2))
                || !MatchesVariables(arguments.Items, first, second))
            {
                return null;
            }

            var pattern = ReadEventRecord(record);
            var state = record as Erlang.Pattern.Variable ?? pattern?.Alias;
            if (state is null || !DistinctBindings(
                state,
                first,
                second,
                tail,
                bound,
                value
            )
                || saved.Name != state.Name || !MatchesVariables(
                    invoke.Arguments,
                    state,
                    first,
                    second
                )
                || !MatchesVariables(recur.Arguments, state, tail))
            {
                return null;
            }

            EventRecord? proof = null;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, recur))
                    {
                        return true;
                    }

                    var contexts = caller.Clauses.Where(row => LocalFunctionEntries.Walk(row.Body).Any(node => ReferenceEquals(node, site))).ToArray();
                    if (caller.Arity != 2 || contexts is not [
                        {
                            Patterns: [var ownerPattern, _],
                            Body: Expr.Case
                            {
                                Value: Expr.Call parse, Clauses: [
                                { Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }] },
                                {
                                    Patterns: [Erlang.Pattern.Tuple { Items: [_, _, Erlang.Pattern.Variable items] }],
                                    Body: Expr.Sequence sequence
                                }]
                            }
                        }]
                        || !sequence.Items.Any(item => item is Expr.Match match && ReferenceEquals(match.Value, site))
                        || ReadEventRecord(ownerPattern) is not { Alias: { } sender } ownerRecord
                        || !MatchesVariables(site.Arguments, sender, items) || !HasEnvelopeResult(parse, sentinel, requirePairs: true)
                        || proof is not null && (proof.Count != ownerRecord.Count || !proof.Tag.Equals(ownerRecord.Tag)))
                    {
                        return false;
                    }

                    proof = ownerRecord;

                    return true;
                }
            )
                || proof is null || pattern is not null && (pattern.Count != proof.Count || !pattern.Tag.Equals(proof.Tag)
                    || pattern.Fields.Keys.Any(name => new[] { first, second, tail, bound, value }.Any(parameter => parameter.Name == name))))
            {
                return null;
            }

            if (TryFoldSourceConstant(text, out var literal))
            {
                return new(
                    proof,
                    invoke,
                    recover,
                    recur,
                    literal,
                    null,
                    null
                );
            }

            if (pattern is not { Fields.Count: 1 } || ReadInterpolatedParts(text, new(pattern.Fields.Keys.Single())) is not { } format)
            {
                return null;
            }

            return new(
                proof,
                invoke,
                recover,
                recur,
                null,
                pattern.Fields.Values.Single(),
                format
            );
        }

        private bool TryEmitProvenRecordSwitch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple filtered, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Call fast
                },
                {
                    Guard: null, Patterns: [var record, Erlang.Pattern.Variable input, Erlang.Pattern.Variable argument],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: Expr.Call begin },
                        Expr.Match { Pattern: Erlang.Pattern.Variable transformed, Value: Expr.Call adjust },
                        Expr.Call finish]
                    }
                }]
                || !DistinctBindings(first, second) || !MatchesVariables(fast.Arguments, first, second)
                || !TryResolveOrdinaryCallTarget(fast, out _) || !TryResolveOrdinaryCallTarget(begin, out _)
                || !TryResolveOrdinaryCallTarget(adjust, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || ReadEventRecord(record) is not { Alias: null, Fields.Count: 1 } state
                || filtered.Items.Count != state.Count || !HasTupleTag(filtered, out var tag) || !tag.Equals(state.Tag))
            {
                return false;
            }

            int field = state.Fields.Values.Single();
            var choice = new Erlang.Pattern.Variable(state.Fields.Keys.Single());
            if (filtered.Items[field] is not Erlang.Pattern.Literal marker
                || filtered.Items.Skip(1).Where((_, index) => index + 1 != field).Any(item => !IsWildcard(item))
                || !DistinctBindings(
                    input,
                    argument,
                    initial,
                    transformed,
                    choice
                )
                || !MatchesVariables(begin.Arguments, input, argument) || !MatchesVariables(adjust.Arguments, initial, choice)
                || !MatchesVariables(finish.Arguments, transformed)
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, site) => caller.Arity == 2 && ReadProvenPairList(caller) is { } plan
                    && (ReferenceEquals(plan.Invoke, site) || ReferenceEquals(plan.Recover, site))
                    && plan.State.Count == state.Count && plan.State.Tag.Equals(state.Tag)
                ))
            {
                return false;
            }

            int other = Label();
            owner.EmitTuplePart(0, field, 0);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            EmitPreparedTail(fast, location);
            Mark(other);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            var at = EmitBranchCall(begin, location);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(adjust, at);
            EmitBranchTail(finish, 0, at);

            return true;
        }

        private bool TryEmitProtectedPairList(FunctionDefinition function)
        {
            if (ReadProvenPairList(function) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int join = Label();
            int empty = Label();
            EmitProjectionTest(IsNonemptyList, 1, empty);
            EmitFrameAllocation(2, 5);
            SaveOutgoingX(0, 3);
            owner.EmitListParts(
                1,
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 0);
            var at = EmitBranchCall(plan.Invoke, location);
            owner.Op(TryEnd, YRegisterTag, 4);
            SaveOutgoingX(0, 4);
            JumpTo(join);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 4);
            if (plan.Format is { } format)
            {
                SaveEventField(3, plan.Field!.Value, 4);
                owner.EmitConstant(format.End, 1);
                for (int index = format.Parts.Count - 1; index >= 0; index--)
                {
                    if (index + 1 < format.Parts.Count)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                    }

                    ReloadOutgoingY(4, 0);
                    if (index == 0)
                    {
                        EmitFrameInitialization(4, 5);
                    }

                    var part = format.Parts[index];
                    owner.EmitArithmeticLine(part.Insert, ref at);
                    EmitAppend();
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(part.Literal, 0);
                    owner.EmitArithmeticLine(part.Line, ref at);
                    EmitAppend();
                }
            }

            int live = plan.Format is null ? 0 : 1;
            EmitOwnedRecordHeap(4, live);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                live
            );
            EmitFormatCons(
                YRegisterTag,
                1,
                XRegisterTag,
                live,
                2
            );
            if (plan.Literal is { } literal)
            {
                owner.EmitConstant(literal, 1);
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

            EmitFrameInitialization(0, 2);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(plan.Recover, at);
            SaveOutgoingX(0, 4);
            Mark(join);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitRangeTrim(4, 1);
            EmitBranchCall(plan.Recur, at);
            EmitSavedConsResult();
            Mark(empty);
            owner.EmitLiteralReturn(Nil.Value);

            return true;
        }

        private void SaveEventField(int slot, int index, int target)
        {
            owner.Op(GetTupleElement, YRegisterTag, slot);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, target);
        }

        private bool TryEmitEnvelopeProcessing(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count is < 1 or > 2 || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var pattern, var payload], Body: Expr.Case
                    {
                        Value: Expr.Call parse, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }],
                            Body: Expr.Literal skipped
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable title, Erlang.Pattern.Variable pid, Erlang.Pattern.Variable list]
                            }],
                            Body: Expr.Sequence block
                        }]
                    }
                }
                || ReadEventRecord(pattern) is not { Alias: { } state, Fields.Count: 1 } info
                || !HasEnvelopeResult(parse, sentinel, requirePairs: false) || !TryResolveOrdinaryCallTarget(parse, out _))
            {
                return false;
            }

            bool paired = payload is Erlang.Pattern.Tuple;
            int offset = paired ? 0 : 1;
            if (block.Items.Count != 5
                || block.Items[offset] is not Expr.Match { Pattern: Erlang.Pattern.Variable header, Value: Expr.Call format }
                || block.Items[offset + 1] is not Expr.Match { Pattern: Erlang.Pattern.Variable body, Value: Expr.Call render }
                || block.Items[offset + 2] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable node, Value: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: var guard, Body: Expr.List
                            {
                                Tail: null, Items: [var lead, Expr.Call { Arguments: [var remote] } convert, var end]
                            }
                        },
                        {
                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: var local
                        }]
                    }
                }
                || !TryResolveOrdinaryCallTarget(format, out _) || !TryResolveOrdinaryCallTarget(render, out _)
                || !MatchesVariables(render.Arguments, state, list) || !IsNodeDifference(guard, pid)
                || !IsUnaryEntryTest(remote, AutoImportNames.Node, pid) || !IsNilExpression(local)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryFoldSourceConstant(lead, out var prefix)
                || !TryFoldSourceConstant(end, out var suffix))
            {
                return false;
            }

            var field = new Erlang.Pattern.Variable(info.Fields.Keys.Single());
            var names = new List<Erlang.Pattern.Variable> { state, field, title, pid, list, header, body, node };
            Expr.Call? getTime = null;
            Expr.Call output;
            Expr.RecordAccess? option = null;
            Expr.Case? choice = null;
            Atom? keep = null;
            Atom? invoke = null;
            Term? device = null;
            Term? fallback = null;
            if (paired)
            {
                if (function.Clauses is not [_, { Guard: null, Body: Expr.Literal ignored } other]
                    || !HasUnconditionalParameters(other)
                    || payload is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable time, Erlang.Pattern.Variable data] }
                    || !MatchesVariables(parse.Arguments, data, field) || !MatchesVariables(
                        format.Arguments,
                        time,
                        title,
                        field
                    )
                    || block.Items[3] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable text, Value: Expr.List { Tail: null } parts
                    }
                    || !MatchesVariables(
                        parts.Items,
                        header,
                        node,
                        body
                    )
                    || block.Items[4] is not Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable source } access,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom returnTag }],
                            Body: Expr.Variable saved
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom printTag }],
                            Body: Expr.Call { Arguments: [Expr.Literal destination, Expr.Variable str] } write
                        }]
                    } decision
                    || source.Name != state.Name || access.Name != info.Tag.Name || access.Arity != info.Count
                    || saved.Name != text.Name || str.Name != text.Name || printTag.Equals(returnTag))
                {
                    return false;
                }

                names.AddRange([time, data, text]);
                output = write;
                choice = decision;
                option = access;
                device = destination.Value;
                keep = returnTag;
                invoke = printTag;
                fallback = ignored.Value;
            }
            else
            {
                if (function.Clauses.Count != 1 || payload is not Erlang.Pattern.Variable data
                    || !MatchesVariables(parse.Arguments, data)
                    || block.Items[0] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable time, Value: Expr.Call { DynamicRemote: false, Arguments: [] } now
                    }
                    || !TryResolveOrdinaryCallTarget(now, out _) && now.Module != ErlangModuleNames.Module
                    || !MatchesVariables(format.Arguments, time, title)
                    || block.Items[4] is not Expr.Call { Arguments: [Expr.Variable destination, Expr.List { Tail: null } parts] } write
                    || destination.Name != field.Name || !MatchesVariables(
                        parts.Items,
                        header,
                        node,
                        body
                    ))
                {
                    return false;
                }

                names.AddRange([time, data]);
                getTime = now;
                output = write;
            }

            if (!DistinctBindings(names.ToArray()) || !TryResolveOrdinaryCallTarget(output, out _))
            {
                return false;
            }

            int same = Label();
            int ready = Label();
            int retain = paired ? Label() : 0;
            int send = paired ? Label() : 0;
            int ignore = Label();
            int invalid = paired ? Label() : failure;
            int bad = paired ? Label() : 0;
            int slots = paired ? 4 : 3;
            int ownerSlot = slots - 1;
            int message = paired ? 0 : 1;
            int heading = paired ? 2 : 0;
            int binding = info.Fields[field.Name];
            EmitDetailRecordTest(
                0,
                info.Count,
                info.Tag,
                invalid
            );
            if (paired)
            {
                EmitTupleArityGuard(1, 2, invalid);
            }

            EmitFrameAllocation(2, slots);
            EmitFrameInitialization(0, paired ? 1 : 2);
            SaveOutgoingX(0, ownerSlot);
            if (paired)
            {
                SaveRequestField(1, 0, 2);
                owner.EmitTuplePart(1, 1, 0);
                SaveEventField(ownerSlot, binding, 1);
                ReloadOutgoingY(1, 1);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            var at = EmitBranchCall(parse, location);
            SaveOutgoingX(0, message);
            owner.Op(IsTuple, LabelTag, ignore);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            if (paired)
            {
                owner.EmitTuplePart(0, 0, 1);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 0);
                EmitFrameInitialization(1, 3);
            }
            else
            {
                at = EmitBranchCall(getTime!, at);
                owner.EmitTuplePart(
                    message,
                    0,
                    1,
                    YRegisterTag
                );
            }

            at = EmitBranchCall(format, at);
            owner.EmitTuplePart(
                message,
                2,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, heading);
            ReloadOutgoingY(ownerSlot, 0);
            at = EmitBranchCall(render, at);
            owner.EmitTuplePart(
                message,
                1,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 1);
            EmitNodeDifference(1, 0, same);
            if (paired)
            {
                EmitFrameInitialization(0, 1);
            }

            at = EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(4, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Cons.From([suffix], Nil.Value));
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            JumpTo(ready);
            Mark(same);
            owner.EmitConstant(Nil.Value, 0);
            Mark(ready);
            EmitOwnedRecordHeap(6, 1);
            EmitFormatCons(
                YRegisterTag,
                1,
                null,
                0,
                1
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                heading,
                XRegisterTag,
                0,
                paired ? 0 : 1
            );
            if (paired)
            {
                owner.EmitTuplePart(
                    ownerSlot,
                    option!.Index,
                    1,
                    YRegisterTag
                );
                EmitLiteralBranches(
                    1,
                    bad,
                    (invoke!, send),
                    (keep!, retain)
                );
                Mark(retain);
                owner.EmitFrameReturn(slots);
                Mark(send);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(device!, 0);
            }
            else
            {
                owner.EmitTuplePart(
                    ownerSlot,
                    binding,
                    0,
                    YRegisterTag
                );
            }

            EmitBranchTail(output, slots, at);
            Mark(ignore);
            owner.EmitConstant(skipped.Value, 0);
            owner.EmitFrameReturn(slots);
            if (paired)
            {
                Mark(invalid);
                owner.EmitLiteralReturn(fallback!);
                Mark(bad);
                if (CaseSourceLocation(choice!) is { } site)
                {
                    owner.EmitLine(site);
                }

                owner.Op(CaseEnd, XRegisterTag, 1);
            }

            return true;
        }
    }
}
