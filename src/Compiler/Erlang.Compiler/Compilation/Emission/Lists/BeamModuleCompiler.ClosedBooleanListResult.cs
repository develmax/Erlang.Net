using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DepthArm(
            EventRecord Record,
            int Field,
            Term? Tag,
            Expr.Binary Step
        );

        private bool TryEmitDepthWalk(FunctionDefinition function, int failure)
        {
            if (function.Arity != 4 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses.Count < 5 || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c,
                        Erlang.Pattern.Literal { Value: Integer limit }], Body: Expr.Literal { Value: Atom rejected }
                } || !IndependentVariables([a, b, c])
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [
                    var nil, Erlang.Pattern.Variable accumulated, Erlang.Pattern.Variable category, Erlang.Pattern.Variable ignored],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom success },
                        Expr.List { Items: [Expr.Variable label], Tail: Expr.Variable elements }]
                    }
                } || !IsEmptyListPattern(nil) || !IndependentVariables([accumulated, category, ignored])
                || IsWildcard(accumulated) || IsWildcard(category) || accumulated.Name != elements.Name || label.Name != category.Name
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable acc, Erlang.Pattern.Variable kind, Erlang.Pattern.Variable depth],
                    Body: Expr.Case { Value: Expr.Call test } decision
                } || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Literal negative || !negative.Value.Equals(rejected)
                || yes is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Call children, var seed, Expr.Call classify, Expr.Binary descend] } inner,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal tag,
                            Erlang.Pattern.Variable key]
                        }],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable rest, Expr.List
                            {
                                Items: [Expr.Variable payload], Tail: Expr.Variable old
                            }, Expr.Variable outer, Expr.Binary resume]
                        } next
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Literal absent }
                    ]
                }
                || !DistinctBindings(
                    head,
                    tail,
                    acc,
                    kind,
                    depth,
                    key
                )
                || !tag.Value.Equals(success) || !missing.Value.Equals(rejected) || !absent.Value.Equals(rejected)
                || !TryFoldSourceConstant(seed, out var initial) || initial is not Nil
                || !Unary(test) || !Unary(children) || !Unary(classify)
                || !Self(inner) || !Self(next) || !Decrements(descend, depth) || !Decrements(resume, depth)
                || rest.Name != tail.Name || payload.Name != key.Name || old.Name != acc.Name || outer.Name != kind.Name)
            {
                return false;
            }

            var arms = new SortedDictionary<int, DepthArm>();
            foreach (var clause in function.Clauses.Skip(1).SkipLast(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var pattern], Tail: Erlang.Pattern.Variable remaining },
                    Erlang.Pattern.Variable prior, Erlang.Pattern.Variable current, Erlang.Pattern.Variable count],
                        Body: Expr.Call { Arguments: [var list, var state, Expr.Variable forwarded, Expr.Binary step] } call
                    } || !Self(call) || !Decrements(step, count) || forwarded.Name != current.Name
                    || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 1 } record
                    || !DistinctBindings(
                        remaining,
                        prior,
                        current,
                        count
                    )
                    || new[] { remaining, prior, current, count }.Any(v => record.Fields.ContainsKey(v.Name)))
                {
                    return false;
                }

                var (name, position) = record.Fields.Single();
                Term? marker;
                if (list is Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable suffix }
                    && state is Expr.Variable same && item.Name == name && suffix.Name == remaining.Name && same.Name == prior.Name)
                {
                    marker = null;
                }
                else if (list is Expr.Variable unchanged && unchanged.Name == remaining.Name
                    && state is Expr.List
                    {
                        Items: [Expr.List { Items: [Expr.Literal literal, Expr.Variable selected], Tail: null }],
                        Tail: Expr.Variable previous
                    } && selected.Name == name && previous.Name == prior.Name)
                {
                    marker = literal.Value;
                }
                else
                {
                    return false;
                }
                if (!arms.TryAdd(record.Count, new(
                    record,
                    position,
                    marker,
                    step
                )))
                {
                    return false;
                }
            }

            // Every recursive edge above preserves an integer countdown.
            // A public or indirect entry may pass a float, so retain the
            // untyped arithmetic and the exact (not numeric) limit test.
            bool integer = HasOnlyLocalCalls(
                function,
                4,
                (caller, call) =>
                caller.Name == function.Name && caller.Arity == function.Arity || call.Arguments[3] is Expr.Literal { Value: Integer }
            );
            bool boolean = IsExhaustiveLocalBooleanSelector(test);
            int more = Label();
            var starts = new Dictionary<int, int>();
            foreach (int width in arms.Keys.Reverse())
            {
                starts.Add(width, Label());
            }
            int general = Label();
            int positive = boolean ? 0 : Label();
            int reject = Label();
            int empty = Label();
            int invalid = boolean ? 0 : Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            EmitCount(XRegisterTag, 3);
            owner.LiteralOperand(limit);
            owner.EmitConstant(rejected, 0);
            owner.instructions.WriteByte(Return);

            Mark(more);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            owner.EmitTupleArityDispatch(general, arms.Keys.Select(width => (width, starts[width])).ToArray(), 4);
            foreach (var (width, arm) in arms.Reverse())
            {
                Mark(starts[width]);
                owner.EmitTuplePart(4, 0, 5);
                owner.EmitAtomTest(5, arm.Record.Tag.Name, general);
                var previous = location;
                Subtract(
                    arm.Step,
                    5,
                    3,
                    ref previous
                );
                EmitOwnedRecordHeap((arm.Tag is null ? 1 : 3) * ConsHeapWords, 5);
                owner.EmitTuplePart(4, arm.Field, 4);
                if (arm.Tag is null)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 0, 0);
                }
                else
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 4), null, 4);
                    EmitBranchCons(() => owner.LiteralOperand(arm.Tag), 4, 4);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 1, 1);
                }
                EmitTailLocal(entry, 4, null);
            }

            Mark(general);
            EmitFrameAllocation(5, 5);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.MoveToX0(XRegisterTag, 4);
            var at = EmitBranchCall(test, location);
            if (boolean)
            {
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
            }
            else
            {
                EmitBooleanSelector(positive, reject, invalid);
            }

            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(children, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(classify, at);
            Subtract(
                descend,
                1,
                3,
                ref at
            );
            owner.EmitConstant(initial, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(inner, at);
            EmitTakeTest(reject);
            Subtract(
                resume,
                1,
                1,
                ref at
            );
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitTailLocal(entry, 4, 5);

            Mark(reject);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(5);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitOwnedRecordHeap(ConsHeapWords + 3, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(success);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            if (!boolean)
            {
                EmitBooleanCaseFailure(invalid, CaseSourceLocation(decision));
            }

            return true;

            bool Unary(Expr.Call call) => MatchesVariables(call.Arguments, head) && TryResolveOrdinaryCallTarget(call, out _);

            bool Self(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call);

            static bool Decrements(Expr.Binary operation, Erlang.Pattern.Variable input) =>
                operation is
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Variable source,
                    Right: Expr.Literal { Value: Integer }
                } && input.Name == source.Name;

            void EmitCount(int registerTag, int register)
            {
                if (integer)
                {
                    owner.EmitTypedRegister(register, IntegerTypeBits, registerTag: registerTag);
                }
                else
                {
                    owner.Operand(registerTag, register);
                }
            }

            void Subtract(
                Expr.Binary step,
                int live,
                int destination,
                ref BeamSourceLocation previous
            )
            {
                owner.EmitArithmeticLine(step.SourceLine, ref previous);
                EmitCheckedArithmetic(step.Operator, live);
                EmitCount(live == 5 ? XRegisterTag : YRegisterTag, live == 5 ? 3 : 2);
                owner.LiteralOperand(((Expr.Literal)step.Right).Value);
                owner.Operand(XRegisterTag, destination);
            }
        }

        private BeamSourceLocation EmitBranchCall(Expr.Call call, BeamSourceLocation previous)
        {
            owner.EmitCallLine(call, previous);
            Call(call.Module, call.Function, call.Arguments.Count);

            return CallLocation(call, previous);
        }

        private static bool ReadBooleanBranches(Expr.Case decision, out Expr yes, out Expr no)
        {
            yes = no = null!;
            if (decision.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var a },
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var b }])
            {
                return false;
            }

            yes = a;
            no = b;

            return true;
        }

        private bool TryEmitMembershipPredicate(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                            Arguments: [Expr.Variable target, Expr.Call { Arguments: [Expr.Call { Arguments: [] } seed] } build]
                        } member
                    } decision
                }
                || input.Name == VariableScopeNames.Wildcard || target.Name != input.Name
                || !ReadBooleanBranches(decision, out var success, out var failed)
                || failed is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                || success is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable key] } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom sentinel }], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                    {
                        Guard: null, Patterns: [Pattern.Variable parameter], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Literal prefix, Expr.Variable argument] } get,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Tuple pair], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                            { Guard: null, Patterns: [Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } }
                            ]
                        }
                    }
                    ]
                }
                || key.Name != input.Name || !DistinctBindings(input, parameter) || parameter.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(seed, out _) || !TryResolveOrdinaryCallTarget(build, out _)
                || !TryResolveOrdinaryCallTarget(lookup, out var module) || !TryResolveOrdinaryCallTarget(get, out _)
                || pair.Items.Any(p => p is not Erlang.Pattern.Literal)
                || !TryFoldSourceConstant(new Expr.Tuple(pair.Items.Cast<Pattern.Literal>().Select(p => (Expr)new Expr.Literal(p.Value)).ToArray()), out var expected))
            {
                return false;
            }

            int absent = Label();
            int present = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(seed, location);
            at = EmitBranchCall(build, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(member, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(lookup, at);
            owner.EmitAtomTest(
                0,
                sentinel.Name,
                present,
                module is null ? ReadLocalAtomComparisonResultType((lookup.Function, 1)) : 0
            );
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
            owner.EmitFrameReturn(1);
            Mark(present);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            EmitBranchCall(get, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(absent);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitAppendReductions(Clause clause, int failure)
        {
            if (clause is not
                {
                    Patterns: [Pattern.List { Items: [], Tail: null }], Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Pattern.Variable header, Value: Expr.Case { Value: Expr.Call { Arguments: [] } test } decision },
                    _, _, .., Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Tuple { Items: [Expr.Variable saved, var reduction] }] }]
                    } sequence
                }
                || saved.Name != header.Name || header.Name == VariableScopeNames.Wildcard
                || !ReadTagChoice(
                    decision,
                    out var key,
                    out var yes,
                    out var no
                ) || !TryResolveOrdinaryCallTarget(test, out _))
            {
                return false;
            }

            var inputs = new HashSet<string> { header.Name };
            var calls = new List<(Term Key, Expr.Call Inner, Expr.Call Outer)>();
            var appends = new Stack<Expr.Binary>();
            foreach (var item in sequence.Items.Skip(1).SkipLast(1))
            {
                if (item is not Expr.Match
                    {
                        Pattern: Pattern.Variable binding, Value: Expr.Call
                        { Arguments: [Expr.Literal first, Expr.Call { Arguments: [Expr.Literal second] } inner] } outer
                    }
                    || !first.Value.Equals(second.Value) || binding.Name == VariableScopeNames.Wildcard || !inputs.Add(binding.Name)
                    || !TryResolveOrdinaryCallTarget(inner, out _) || !TryResolveOrdinaryCallTarget(outer, out _))
                {
                    return false;
                }

                calls.Add((first.Value, inner, outer));
                if (reduction is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable head } append && head.Name == binding.Name)
                {
                    appends.Push(append);
                    reduction = append.Right;
                }
                else if (reduction is not Expr.Variable variable || variable.Name != binding.Name)
                {
                    return false;
                }
            }

            if (appends.Count + 1 != calls.Count || reduction is not Expr.Variable)
            {
                return false;
            }

            int slots = calls.Count;
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(0, slots);
            EmitFrameInitialization(0, slots);
            EmitBranchCall(test, location);
            EmitTagChoice(
                key,
                yes,
                no,
                slots - 1,
                YRegisterTag
            );
            var previous = location;
            for (int i = 0; i < calls.Count; i++)
            {
                var call = calls[i];
                owner.EmitConstant(call.Key, 0);
                previous = EmitBranchCall(call.Inner, previous);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(call.Key, 0);
                previous = EmitBranchCall(call.Outer, previous);
                if (i + 1 < slots)
                {
                    SaveOutgoingX(0, slots - 2 - i);
                }
            }

            foreach (var append in appends)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                TrimConsumedInput(--slots);
                var line = new BeamSourceLocation(location.File, append.SourceLine);
                if (line != previous)
                {
                    owner.EmitLine(line);
                    previous = line;
                }

                EmitAppend();
            }

            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitResultWrapper(wrapper, XRegisterTag, 0);
            owner.EmitFrameReturn(slots);

            return true;
        }

        private bool TryEmitClosedBooleanListResult(
            EntrySequenceBody sequence,
            (Pattern.Variable Variable, int Register)[] inputs,
            IReadOnlyList<Pattern> entryPatterns
        )
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || decoderSlotCount != 0 || parentFunction is not { } function
                || entryPatterns is not [Pattern.Literal { Value: Nil } or Pattern.List { Items: [], Tail: null }, ..]
                || inputs.Length != function.Arity - 1
                || inputs.Any(input => input.Register <= 0 || input.Register >= function.Arity)
                || sequence.Binding is not { Name: not VariableScopeNames.Wildcard } result
                || sequence.Call.Call.DynamicRemote || owner.ResolvesErlangBif(sequence.Call.Call)
                || sequence.Continuation is not Expr.Tuple
                {
                    Items: [
                        Expr.If
                    {
                        Clauses: [
                        {
                            Patterns: [], Guard: Expr.Variable condition, Body: Expr.List
                            { Items: [Expr.Tuple, ..], Tail: Expr.Variable tail } accepted
                        },
                        {
                            Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.Variable otherwise
                        }
                            ]
                    },
                        Expr.Variable returned
                    ]
                }
                || condition.Name != returned.Name || tail.Name != otherwise.Name
                || !inputs.Any(input => input.Variable.Name == condition.Name)
                || !inputs.Any(input => input.Variable.Name == tail.Name)
                || !ReadClosedBooleanParameter(function, inputs.First(input => input.Variable.Name == condition.Name).Register))
            {
                return false;
            }

            var saved = inputs.Where(input => sequence.Used.Contains(input.Variable.Name))
                .OrderByDescending(input => input.Register).ToArray();
            var slots = saved.Select((input, slot) => (input.Variable.Name, Slot: slot))
                .ToDictionary(input => input.Name, input => input.Slot, StringComparer.Ordinal);
            if (!slots.TryGetValue(condition.Name, out int selector) || !slots.ContainsKey(tail.Name))
            {
                return false;
            }

            var positive = new Expr.Tuple([accepted, new Expr.Literal(Term.A(ErlangBooleanAtoms.True))]);
            var negative = new Expr.Tuple([otherwise, new Expr.Literal(Term.A(ErlangBooleanAtoms.False))]);
            var callResult = new Dictionary<string, int>(StringComparer.Ordinal) { [result.Name] = 0 };
            if (ReadCallArgumentConstructions(
                [positive],
                -1,
                slots,
                inputs: callResult,
                stageConsOperands: true
            ) is not { Live: 1, Moves.Count: 0, Loads.Count: 0, Constants.Count: 0 } success
                || ReadCallArgumentConstructions(
                    [negative],
                    -1,
                    slots,
                    inputs: new Dictionary<string, int>()
                ) is not { Live: 0 } failure)
            {
                return false;
            }

            int frame = saved.Length;
            peakSlot = Math.Max(peakSlot, frame);
            EmitFrameAllocation(Math.Max(sequence.Live, saved[0].Register + 1), frame);
            for (int slot = 0; slot < frame; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    saved[slot].Register,
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(sequence.Call);
            int rejected = Label();
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.Operand(YRegisterTag, selector);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            EmitCallArgumentConstructions(success, -1);
            owner.EmitFrameReturn(frame);

            Mark(rejected);
            EmitCallArgumentConstructions(failure, -1);
            owner.EmitFrameReturn(frame);

            return true;
        }

        private bool ReadClosedBooleanParameter(FunctionDefinition target, int index)
        {
            var signature = (target.Name, target.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || !localFunctions.ContainsKey(signature))
            {
                return false;
            }

            bool initialized = false;
            foreach (FunctionDefinition caller in localFunctions.Values)
            {
                bool recursive = (caller.Name, caller.Arity) == signature;
                foreach (Clause clause in caller.Clauses)
                {
                    foreach (Expr expression in LocalFunctionEntries.ClauseExpressions([clause])
                        .SelectMany(LocalFunctionEntries.Walk))
                    {
                        if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                        {
                            return false;
                        }

                        if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                            || (call.Function, call.Arguments.Count) != signature)
                        {
                            continue;
                        }

                        Expr argument = call.Arguments[index];
                        if (argument is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } }
                            || HasBooleanOperatorResult(argument)
                            || argument is Expr.Call producer && owner.HasBooleanCallResult(
                                producer,
                                localFunctions.ContainsKey((producer.Function, producer.Arguments.Count))
                            ))
                        {
                            initialized |= !recursive;
                            continue;
                        }

                        // A direct self edge reaching the head binding cannot shadow it.
                        if (!recursive || !ReferenceEquals(call, clause.Body)
                            || clause.Patterns[index] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } parameter
                            || argument is not Expr.Variable forwarded || forwarded.Name != parameter.Name)
                        {
                            return false;
                        }
                    }
                }
            }

            return initialized;
        }
    }
}
