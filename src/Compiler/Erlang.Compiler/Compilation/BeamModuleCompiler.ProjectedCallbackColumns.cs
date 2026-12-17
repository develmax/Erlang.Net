using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prepare a static fun alongside pure data constructors. Reserve
        // its fresh register before assigning any tuple destinations; the
        // ordinary parallel copy pass then handles cycles in the call.
        private Action? PlanReferenceConstructorTail(
            Expr.Call call,
            Dictionary<string, int> inputs,
            int live,
            bool requireReference
        )
        {
            if (call.Arguments.Count >= FirstReservedXRegister || live >= FirstReservedXRegister
                || !BindActionCall(ref call) || inputs.ContainsKey(string.Empty))
            {
                return null;
            }

            var values = call.Arguments.ToArray();
            var names = new Dictionary<string, int>(inputs);
            Expr.FunctionReference? reference = null;
            int target = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] is not Expr.FunctionReference item)
                {
                    continue;
                }

                if (reference is not null || !entries.TryGetValue((item.Name, item.Arity), out target))
                {
                    return null;
                }

                reference = item;
                names.Add(string.Empty, live);
                values[i] = new Expr.Variable(string.Empty);
            }

            if (requireReference && reference is null
                || ReadCallArgumentConstructions(
                    values,
                    -1,
                    new Dictionary<string, int>(),
                    inputs: names
                ) is not { } plan)
            {
                return null;
            }

            return () =>
            {
                if (reference is not null)
                {
                    owner.EmitClosureAllocation(plan.Constructions.Sum(step => step.HeapWords), live, 1);
                    owner.EmitDeclaredFunctionReference(reference, target, live);
                }

                EmitCallArgumentConstructions(plan, -1, heapChecked: reference is not null);
                EmitPreparedTail(call, location);
            };
        }

        private bool TryEmitReferenceConstructorClosure(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, GuardFailure: null } || owner.ModuleOptimizationDisabled
                || !owner.SsaTypeInferenceEnabled || function.Clauses is not [
                { Guard: null, Body: Expr.Call tail } row
                ] || !HasUnconditionalParameters(row) || !tail.Arguments.Any(argument => argument is Expr.FunctionReference))
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args)
                || PlanReferenceConstructorTail(
                    tail,
                    args.Select((item, index) => (item.Name, index)).ToDictionary(item => item.Name, item => item.index),
                    function.Arity,
                    requireReference: true
                ) is not { } emit)
            {
                return false;
            }

            emit();

            return true;
        }

        // Explicit record matches and direct record accesses carry
        // different failure terms. Delay the field reads across heap
        // allocation only after proving tag and width on the success edge.
        private Action? PlanCheckedProjectionDispatch(
            Expr.Sequence sequence,
            Dictionary<string, int> inputs,
            Dictionary<string, int> saved,
            List<Action> cold
        )
        {
            if (sequence.Items is not [Expr.Match { Value: Expr.Call { Arguments: [Expr.Variable argument] } read } match,
                Expr.Call { Arguments: [Expr.Tuple prefix, ..] } tail]
                || tail.Arguments.Count >= FirstReservedXRegister || !inputs.TryGetValue(argument.Name, out int source)
                || !BindActionCall(ref read) || !TryResolveOrdinaryCallTarget(tail, out var module)
                || ReadCallArgumentConstructions(
                    [prefix],
                    -1,
                    saved,
                    inputs: new Dictionary<string, int>(),
                    reservedRegisters: [0]
                ) is not { Moves: [(0, 1)] } data)
            {
                return null;
            }

            var binding = match.Pattern as Erlang.Pattern.Variable;
            var record = ReadEventRecord(match.Pattern);
            if (binding is null ? record is not { Alias: null } || record.Fields.Keys.Any(inputs.ContainsKey)
                : IsWildcard(binding) || inputs.ContainsKey(binding.Name))
            {
                return null;
            }

            Expr.RecordAccess? access = null;
            var projected = new SortedDictionary<int, int>();
            for (int index = 1; index < tail.Arguments.Count; index++)
            {
                int field;
                if (tail.Arguments[index] is Expr.Variable variable)
                {
                    if (saved.TryGetValue(variable.Name, out int slot))
                    {
                        data.Loads.Add((index, slot));
                        continue;
                    }

                    if (record is null || !record.Fields.TryGetValue(variable.Name, out field))
                    {
                        return null;
                    }
                }
                else if (tail.Arguments[index] is Expr.RecordAccess { Value: Expr.Variable selected } member
                    && selected.Name == binding?.Name && member.Index > 0 && member.Index < member.Arity
                    && (access is null || access.Name == member.Name && access.Arity == member.Arity))
                {
                    access ??= member;
                    field = member.Index;
                }
                else
                {
                    return null;
                }

                if (index == data.Moves[0].Source || !projected.TryAdd(field, index))
                {
                    return null;
                }
            }

            if (projected.Count == 0 || record is null && access is null)
            {
                return null;
            }

            var tag = record?.Tag ?? Term.A(access!.Name);
            int width = record?.Count ?? access!.Arity;

            return () =>
            {
                int reject = Label();
                EmitSavedDispatchInputs(inputs, saved);
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    XRegisterTag,
                    0
                );
                var at = EmitBranchCall(read, location);
                EmitDetailRecordTest(
                    0,
                    width,
                    tag,
                    reject
                );
                EmitCallArgumentConstructions(data, -1, afterConstruction: () =>
                {
                    foreach (var (field, destination) in projected)
                    {
                        owner.EmitTuplePart(0, field, destination);
                    }
                });
                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    module,
                    [],
                    []
                ), at, saved.Count);
                if (access is not null)
                {
                    cold.Add(() => EmitColumnRecordFailure(
                        reject,
                        access,
                        XRegisterTag,
                        0
                    ));
                }
                else
                {
                    cold.Add(() => EmitColumnMatchFailure(
                        reject,
                        match,
                        XRegisterTag,
                        0
                    ));
                }
            };
        }

        private void EmitSavedDispatchInputs(
            Dictionary<string, int> inputs,
            Dictionary<string, int> saved,
            bool closure = false
        )
        {
            if (closure)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, saved.Count);
                owner.EmitClosureHeap(inputs.Count, inputs.Count + 1, 1);
            }
            else
            {
                EmitFrameAllocation(inputs.Count + 1, saved.Count);
            }

            foreach (var (name, slot) in saved.OrderBy(pair => pair.Value))
            {
                SaveOutgoingX(inputs[name], slot);
            }
        }

        private Action? PlanProjectedCallbackDispatch(
            Expr.Case decision,
            Dictionary<string, int> inputs,
            Dictionary<string, int> saved,
            List<Action> cold
        )
        {
            if (decision is not
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Guard: null, Patterns: [] }] } callback]
                    } invoke,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable result]
                        }], Body: Expr.Variable returned
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Call diagnostic,
                                    Expr.Match { Value: Expr.Call { Arguments: [Expr.Variable list] } } match,
                                    var rejected
                                ]
                        }
                    }
                    ]
                }
                || !BindActionCall(ref invoke) || !BindActionCall(ref diagnostic) || ok.Equals(error)
                || diagnostic.Arguments.Count >= FirstReservedXRegister
                || inputs.ContainsKey(result.Name) || inputs.ContainsKey(reason.Name)
                || !DistinctBindings(result, reason) || result.Name != returned.Name
                || !saved.TryGetValue(list.Name, out int retained)
                || ReadCheckedHeadResult(
                    match,
                    rejected,
                    list.Name,
                    [.. inputs.Keys, reason.Name]
                ) is not { } failure
                || ReadCallArgumentConstructions(
                    diagnostic.Arguments,
                    -1,
                    saved,
                    inputs: new Dictionary<string, int> { [reason.Name] = 2 }
                ) is not { Live: 3, Loads.Count: 0, Moves.Count: 0 } data
                || ClosureCaptures.Capture(callback, inputs.Keys.ToDictionary(name => name, _ => (Term)Nil.Value)).Count != inputs.Count)
            {
                return null;
            }

            return () =>
            {
                int missing = Label();
                EmitSavedDispatchInputs(inputs, saved, closure: true);
                EmitProjectedEnvironment(
                    callback,
                    inputs.OrderBy(pair => pair.Value).Select(pair => (pair.Key, XRegisterTag, pair.Value)).ToArray()
                );
                var at = EmitBranchCall(invoke, location);
                owner.EmitTupleCheck(0, 2, missing);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                EmitAtomContinuations(
                    1,
                    missing,
                    new Dictionary<Atom, Action>
                    {
                        [ok] = () =>
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                2,
                                XRegisterTag,
                                0
                            );
                            owner.EmitFrameReturn(saved.Count);
                        },
                        [error] = () =>
                        {
                            int malformed = Label();
                            EmitCallArgumentConstructions(
                                data,
                                -1,
                                afterConstruction: () =>
                            {
                                int last = saved.Count - 1;
                                if (retained != last)
                                {
                                    owner.MoveRegister(
                                        YRegisterTag,
                                        retained,
                                        YRegisterTag,
                                        last
                                    );
                                }

                                if (last > 0)
                                {
                                    EmitRangeTrim(last, 1);
                                }
                            }
                            );
                            var after = EmitBranchCall(diagnostic, at);
                            EmitCheckedHeadResult(
                                failure,
                                0,
                                1,
                                malformed,
                                after
                            );
                            cold.Add(() => EmitColumnMatchFailure(
                                malformed,
                                match,
                                XRegisterTag,
                                0
                            ));
                        }
                    }
                );
                cold.Add(() => EmitBinaryCaseFailure(decision, missing, 0));
            };
        }

        private bool TryEmitProjectedCallbackColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity < 2
                || function.Arity >= FirstReservedXRegister || function.Clauses.Count < 2
                || !function.Clauses.Any(row => row.Body is Expr.Case { Value: Expr.Call { Arguments: [Expr.Fun] } }))
            {
                return false;
            }

            var actions = new Dictionary<Atom, Action>();
            var cold = new List<Action>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                    }
                    || !IndependentVariables(row.Patterns.Skip(1)) || actions.ContainsKey(tag))
                {
                    return false;
                }

                if (TryFoldSourceConstant(row.Body, out var constant))
                {
                    actions.Add(tag, () => owner.EmitLiteralReturn(constant));
                    continue;
                }

                var names = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings(names))
                {
                    return false;
                }

                var inputs = names.Select((item, index) => (item.Name, Register: index + 1))
                    .ToDictionary(item => item.Name, item => item.Register);
                var saved = inputs.ToDictionary(item => item.Key, item => inputs.Count - item.Value);
                Action? action = row.Body switch
                {
                    Expr.Sequence sequence => PlanCheckedProjectionDispatch(
                        sequence,
                        inputs,
                        saved,
                        cold
                    ),
                    Expr.Case decision => PlanProjectedCallbackDispatch(
                        decision,
                        inputs,
                        saved,
                        cold
                    ),
                    Expr.Call call => PlanReferenceConstructorTail(
                        call,
                        inputs,
                        function.Arity,
                        requireReference: false
                    ),
                    _ => null
                };
                if (action is null)
                {
                    return false;
                }

                actions.Add(tag, action);
            }

            EmitAtomContinuations(0, failure, actions);
            foreach (var emit in cold)
            {
                emit();
            }

            return true;
        }
    }
}
