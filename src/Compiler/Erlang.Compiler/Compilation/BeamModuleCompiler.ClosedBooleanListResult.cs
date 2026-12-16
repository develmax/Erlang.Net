using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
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
