using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private bool TryEmitClosurePipelines(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            return recursiveClosure is null ? TryEmitCallThenClosure(clause)
                : recursiveClosure.SelfName is null && (TryEmitCapturedArithmetic(clause) || TryEmitCapturedChoice(clause));
        }

        // A lifted callee can overwrite its last two arguments as soon as their
        // arithmetic consumer runs. The leading operands already occupy the tail ABI.
        private bool TryEmitCapturedArithmetic(Clause clause)
        {
            if (clause.Body is not Expr.Call { Module: null, DynamicRemote: false } tail
                || tail.Arguments is not [.., Expr.Binary { Left: Expr.Variable l, Right: Expr.Variable r } op]
                || !IsIntegerRegisterArithmetic(op.Operator)
                || clause.Patterns.Count != tail.Arguments.Count + 1
                || clause.Patterns is not [.., Pattern.Variable left, Pattern.Variable right]
                || l.Name != left.Name || r.Name != right.Name
                || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry))
            {
                return false;
            }

            int target = tail.Arguments.Count - 1;
            for (int i = 0; i < target; i++)
            {
                if (tail.Arguments[i] is not Expr.Variable input || clause.Patterns[i] is not Pattern.Variable bound
                    || input.Name != bound.Name)
                {
                    return false;
                }
            }

            var at = location;
            owner.EmitArithmeticLine(op.SourceLine, ref at);
            EmitCheckedArithmetic(op.Operator, target + 2);
            owner.Operand(XRegisterTag, target);
            owner.Operand(XRegisterTag, target + 1);
            owner.Operand(XRegisterTag, target);
            owner.EmitCallLine(tail, at);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, entry), tail.Arguments.Count, null);

            return true;
        }

        // Walk unary wrappers from the outside. A closed fun has no live inputs
        // and its allocation may follow evaluation of the complete first argument.
        private bool TryEmitCallThenClosure(Clause clause)
        {
            var after = new Stack<Expr.Call>();
            Expr body = clause.Body;
            while (body is Expr.Call { Arguments: [Expr.Call child] } layer && TryResolveOrdinaryCallTarget(layer, out _))
            {
                after.Push(layer);
                body = child;
            }

            if (body is not Expr.Call { Arguments: [Expr.Call start, Expr.Fun { SelfName: null } fun] } bind
                || !TryResolveOrdinaryCallTarget(bind, out _))
            {
                return false;
            }

            var before = new Stack<Expr.Call>();
            while (start is { Arguments: [Expr.Call inner] } && TryResolveOrdinaryCallTarget(start, out _))
            {
                before.Push(start);
                start = inner;
            }

            if (!TryResolveOrdinaryCallTarget(start, out _))
            {
                return false;
            }

            var at = location;
            if (clause.Patterns is [] && start.Arguments is [])
            {
                EmitFrameAllocation(0, 0);
            }
            else if (clause.Patterns is [Pattern.Variable input] && start.Arguments is [
                Expr.Literal first, Expr.Binary
            {
                Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                Left: Expr.Variable read, Right: Expr.Literal { Value: Integer amount }
            } op]
                && read.Name == input.Name && ClosureCaptures.Capture(fun, new Dictionary<string, Term> { [input.Name] = Nil.Value }).Count == 0)
            {
                owner.EmitArithmeticLine(op.SourceLine, ref at);
                EmitCheckedArithmetic(op.Operator, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(amount);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(first.Value, 0);
            }
            else
            {
                return false;
            }

            at = EmitBranchCall(start, at);
            foreach (var call in before)
            {
                at = EmitBranchCall(call, at);
            }

            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(fun, heapChecked: true, destination: 1);
            after.Push(bind);
            while (after.Count > 1)
            {
                at = EmitBranchCall(after.Pop(), at);
            }
            EmitBranchTail(after.Pop(), 0, at);

            return true;
        }

        private bool TryEmitCapturedChoice(Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable key, ..] || recursiveClosure!.CaptureCount != clause.Patterns.Count - 1
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Integer a }], Body: var constant },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Integer b }], Body: var singleton },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Pattern.Variable saved,
                                Value: Expr.Call { Arguments: [Expr.Fun { SelfName: null } fallback] } prepare
                            },
                            Expr.Call finish]
                        }
                    }]
                }
                || selector.Name != key.Name || a.Value >= b.Value || !AttributeLiteral.TryNormalizeConstant(constant, out var literal)
                || !DistinctBindings([.. clause.Patterns.Cast<Pattern.Variable>(), saved])
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            Expr? item = singleton switch
            {
                Expr.List { Items: [var value], Tail: null } => value,
                Expr.Tuple { Items: [var value] } => value,
                _ => null
            };
            var consume = finish.Arguments is [Expr.Call middle] ? middle : finish;
            if (item is not Expr.Call { Arguments: [Expr.Fun { SelfName: null } single] } create
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || consume.Arguments is not [Expr.Variable original, Expr.Variable result]
                || original.Name != key.Name || result.Name != saved.Name)
            {
                return false;
            }

            var registers = clause.Patterns.Cast<Pattern.Variable>().Select((p, i) => (p.Name, i)).ToDictionary(x => x.Name, x => x.i);
            var bindings = registers.ToDictionary(pair => pair.Key, _ => (Term)Nil.Value);
            var small = ClosureCaptures.Capture(single, bindings);
            if (small.ContainsKey(key.Name))
            {
                return false;
            }

            int other = Label();
            int empty = Label();
            int one = Label();
            owner.EmitMembershipSelect(0, other, [(a, empty), (b, one)]);
            Mark(one);
            EmitThunk(single, small.Count, 0);
            EmitBranchCall(create, location);
            EmitOwnedRecordHeap(2, 1);
            if (singleton is Expr.List)
            {
                owner.EmitListFromCallResults(0);
            }
            else
            {
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0));
            }
            owner.EmitFrameReturn(0);
            Mark(empty);
            owner.EmitConstant(literal, 0);
            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitThunk(fallback, ClosureCaptures.Capture(fallback, bindings).Count, 1);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            if (ReferenceEquals(consume, finish))
            {
                EmitBranchTail(finish, 1, at);
            }
            else
            {
                EmitRangeTrim(1, 0);
                at = EmitBranchCall(consume, at);
                EmitBranchTail(finish, 0, at);
            }

            return true;

            void EmitThunk(Expr.Fun thunk, int count, int slots)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, slots);
                owner.EmitClosureHeap(count, registers.Count, 1);
                if (slots != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                }

                // Outer bindings precede this fun's own argument in lexical order.
                var previous = entryCaptureOrder;
                entryCaptureOrder = registers.Where(p => p.Value != 0).ToDictionary(p => p.Key, p => p.Value);
                EmitGeneralClosure(thunk, heapChecked: true, captureRegisters: registers);
                entryCaptureOrder = previous;
            }
        }

        private int anonymousFailureOrdinal;
        private IReadOnlyDictionary<string, int>? entryCaptureOrder;

        private bool TryEmitClosureArgumentTail(FunctionDefinition function)
        {
            if (TryEmitDeclaredReferenceArgumentTail(function) || TryEmitForwardedClosureArgumentTail(function))
            {
                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } closure]
                    } call
                } clause]
                || !HasUnconditionalParameters(clause)
                || !TryResolveOrdinaryCall(call, out string? module, preparedArgument: 0))
            {
                return false;
            }

            var registers = clause.Patterns.Cast<Pattern.Variable>()
                .Select((parameter, register) => (parameter.Name, Register: register))
                .Where(parameter => parameter.Name != VariableScopeNames.Wildcard)
                .ToDictionary(parameter => parameter.Name, parameter => parameter.Register, StringComparer.Ordinal);
            var bindings = registers.ToDictionary(entry => entry.Key, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (closure.Clauses[0].Patterns.Count + ClosureCaptures.Capture(closure, bindings).Count
                > BeamWire.MaximumArity)
            {
                return false;
            }

            EmitGeneralClosure(closure, captureRegisters: registers);
            EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count);

            return true;
        }

        private bool TryEmitForwardedClosureArgumentTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } incoming],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } closure, Expr.Variable forwarded]
                    } call
                }
                ]
                || forwarded.Name != incoming.Name
                || !TryResolveOrdinaryCall(call, out string? module, preparedArgument: 0)
                || module == ErlangModuleNames.Module)
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal) { [incoming.Name] = Nil.Value };
            if (ClosureCaptures.Capture(closure, bindings).Count != 0)
            {
                return false;
            }

            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(closure, heapChecked: true, destination: 1);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count);

            return true;
        }

        private bool TryEmitDeclaredReferenceArgumentTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } incoming],
                    Body: Expr.Call
                    {
                        DynamicRemote: false,
                        Arguments: [Expr.FunctionReference, Expr.Variable forwarded]
                    } call
                }]
                || forwarded.Name != incoming.Name
                || ReadEntryCall(call, [incoming.Name], allowFunctionArgument: true) is not
                {
                    Module: not ErlangModuleNames.Module,
                    FunctionArgument: { } reference,
                } tail)
            {
                return false;
            }

            // Keep the incoming value in X0 through the heap check and closure creation.
            owner.EmitClosureAllocation(0, 1, 1);
            owner.EmitDeclaredFunctionReference(reference.Reference, reference.Entry, 1);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            EmitRegisterTailTarget(call with { Module = tail.Module }, call.Arguments.Count);

            return true;
        }

        private bool TryEmitRegisterCapturedClosure(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Fun { SelfName: null } closure } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            var registers = clause.Patterns.Cast<Pattern.Variable>()
                .Select((parameter, register) => (parameter.Name, Register: register))
                .Where(parameter => parameter.Name != VariableScopeNames.Wildcard)
                .ToDictionary(parameter => parameter.Name, parameter => parameter.Register, StringComparer.Ordinal);
            EmitGeneralClosure(closure, captureRegisters: registers);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitGeneralClosure(
            Expr.Fun function,
            bool emitCapturedFailure = false,
            bool heapChecked = false,
            int destination = 0,
            IReadOnlyDictionary<string, Term>? captureConstants = null,
            string? x0Capture = null,
            int destinationTag = XRegisterTag,
            IReadOnlyDictionary<string, int>? captureRegisters = null
        )
        {
            var bindings = variables.ToDictionary(entry => entry.Key, _ => (Term)Nil.Value, StringComparer.Ordinal);
            foreach (string binding in (captureConstants?.Keys ?? []).Concat(captureRegisters?.Keys ?? []))
            {
                bindings.TryAdd(binding, Nil.Value);
            }

            if (x0Capture is not null)
            {
                bindings.TryAdd(x0Capture, Nil.Value);
            }

            var captures = ClosureCaptures.Capture(function, bindings).Keys.OrderBy(name =>
                entryCaptureOrder?.TryGetValue(name, out int order) == true
                    ? (Local: false, Order: order)
                    : (Local: entryCaptureOrder is not null, Order: captureRegisters?.GetValueOrDefault(name) ?? variables[name])).ToArray();
            if (UsesCoreNamedCallCaptureOrder(function, captures))
            {
                Array.Sort(captures, StringComparer.Ordinal);
            }

            int declaredArity = function.Clauses[0].Patterns.Count;
            int arity = declaredArity + captures.Length;
            if (arity > BeamWire.MaximumArity)
            {
                throw new NotSupportedException(UnsupportedExpression(function));
            }

            var lexicalOwner = parentFunction!;
            int ordinal = function.CoreOrdinal ?? anonymousOrdinal++;
            string name = function.SelfName is { } self
                ? FormattableString.Invariant($"-{lexicalOwner.Name}/{lexicalOwner.Arity}-{self}/{declaredArity}-{ordinal}-")
                : owner.ReadSsaClosureName(lexicalOwner, function, ordinal) ?? AnonymousClosureName(lexicalOwner, ordinal);
            var clauses = function.Clauses.Select(clause =>
            {
                // A fun head binds its own names. Keep the capture slot for other clauses.
                var shadowed = captures.Length != 0
                    && !clause.Patterns.SelectMany(LocalFunctionEntries.PatternExpressions).Any()
                    ? clause.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal)
                    : null;

                return clause with
                {
                    Patterns = [.. clause.Patterns, .. captures.Select(capture =>
                        new Pattern.Variable(shadowed?.Contains(capture) == true ? VariableScopeNames.Wildcard : capture))]
                };
            }).ToArray();
            BeamSourceLocation source = function.DeclarationLine == 0 ? location : new(function.DeclarationFile, function.DeclarationLine);
            var lifted = new FunctionDefinition(name, arity, clauses);

            if (!heapChecked)
            {
                int live = captureRegisters is null ? 0
                    : captures.Select(name => captureRegisters[name]).DefaultIfEmpty(-1).Max() + 1;
                owner.EmitClosureAllocation(captures.Length, live, 1);
            }
            owner.Op(MakeFun, BeamWire.UnsignedTag, owner.closures.Count);
            owner.Operand(destinationTag, destination);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, captures.Length);
            foreach (string capture in captures)
            {
                if (captureConstants?.TryGetValue(capture, out Term? constant) == true)
                {
                    owner.LiteralOperand(constant);
                }
                else if (captureRegisters?.TryGetValue(capture, out int register) == true)
                {
                    owner.Operand(XRegisterTag, register);
                }
                else if (capture == x0Capture)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, variables[capture]);
                }
            }
            bool entryPatternFailure = captures.Length != 0 && function.SelfName is null
                && CanRejectClosureTupleAtEntry(function);
            string? failure = null;
            if (entryPatternFailure || captures.Length != 0 && (function.SelfName is null || emitCapturedFailure)
                && !function.Clauses.Any(clause => clause.Guard is null && HasUnconditionalParameters(clause)))
            {
                if (owner.recursiveClosureFailureOrdinals.TryGetValue(
                    (lexicalOwner.Name, lexicalOwner.Arity, ordinal), out int plannedFailure
                ))
                {
                    failure = FormattableString.Invariant(
                        $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{plannedFailure}-"
                    );
                }
                else if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && !owner.UsesSourceInlining
                    && (HasEarlierClosureFailureReservation(lexicalOwner, function, ordinal)
                        || HasPriorListCallbackFailureReservation(lexicalOwner, function, ordinal)))
                {
                    const int reservedAfterFirstFailure = 1;
                    failure = FormattableString.Invariant(
                        $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{reservedAfterFirstFailure}-"
                    );
                }
                else
                {
                    do
                    {
                        failure = FormattableString.Invariant(
                            $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{anonymousFailureOrdinal++}-"
                        );
                    }
                    while (owner.closures.Any(closure => closure.GuardFailure == failure));
                }
            }

            owner.closures.Add(new(
                name,
                null,
                source,
                captures.Length,
                null,
                GuardFailure: failure,
                General: lifted,
                LexicalOwner: lexicalOwner,
                SelfName: function.SelfName,
                EntryPatternFailure: entryPatternFailure,
                RequiresSelfValue: ClosureCaptures.RequiresSelfValue(function)
            ));
        }

        private bool UsesCoreNamedCallCaptureOrder(Expr.Fun closure, IReadOnlyList<string> captures)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || captures.Count != 2
                || captures.Any(name => !name.All(char.IsAscii)) || parentFunction is not { } lexicalOwner
                || owner.SourceModule?.DeclaredFunctions.FirstOrDefault(function =>
                    function.Name == lexicalOwner.Name && function.Arity == lexicalOwner.Arity)?.Clauses is not
                    [{ Guard: null, Body: Expr.Sequence sequence } source])
            {
                return false;
            }

            var parameters = source.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            if (captures.Any(parameters.Contains))
            {
                return false;
            }

            var boundCalls = new HashSet<string>(StringComparer.Ordinal);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            string? callback = null;
            for (int index = 0; index + 1 < sequence.Items.Count; index++)
            {
                if (sequence.Items[index] is Expr.Match
                    { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding } match)
                {
                    if (match.Value is Expr.Fun { SelfName: null } sourceClosure
                        && sourceClosure.DeclarationLine == closure.DeclarationLine)
                    {
                        if (callback is not null || !captures.All(boundCalls.Contains))
                        {
                            return false;
                        }

                        callback = binding.Name;
                    }
                    else if (match.Value is Expr.Call { DynamicRemote: false })
                    {
                        boundCalls.Add(binding.Name);
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(match.Value, out Term value, constants))
                    {
                        constants.TryAdd(binding.Name, value);
                    }
                }
                else if (callback is not null && sequence.Items[index] is Expr.ListComprehension
                {
                    Items: [Expr.Apply { Function: Expr.Variable callable, Arguments: [Expr.Variable item] }],
                    Qualifiers: [ComprehensionQualifier.Generator
                    { Strict: false, Pattern: Pattern.Variable generator, Source: var list }]
                } && callable.Name == callback && item.Name == generator.Name
                    && AttributeLiteral.TryNormalizeConstant(list, out Term literal, constants) && literal is Cons)
                {
                    // No Core alpha-renaming is needed for the two dominating
                    // call result names. beam_core_to_ssa uses an ordered set
                    // of free names when adding those arguments to the lifted fun.
                    return true;
                }
            }

            return false;
        }

        private bool TryEmitEntryClosureTail(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                        Value: Expr.Call prefix
                    },
                        Expr.Call tail
                    ]
                })
            {
                return false;
            }

            int argument = Enumerable.Range(0, tail.Arguments.Count)
                .FirstOrDefault(index => tail.Arguments[index] is Expr.Fun, -1);
            if (argument < 0 || tail.Arguments.Count >= FirstReservedXRegister
                || tail.Arguments[argument] is not Expr.Fun { SelfName: null } closure)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(result.Name, StringComparer.Ordinal)
                || ReadEntryCall(prefix, parameters) is not { } first
                || ReadEntryCall(
                    tail,
                    [result.Name],
                    parameters,
                    preparedOperand: argument
                ) is not { } continuation)
            {
                return false;
            }

            var bindings = parameters.Append(result.Name).Where(name => name != VariableScopeNames.Wildcard)
                .ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, bindings).Keys.ToHashSet(StringComparer.Ordinal);
            if (closure.Clauses[0].Patterns.Count + captures.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            var constants = parentFunction is { Clauses: [var original] } function && ReferenceEquals(original, clause)
                ? ReadPrivateBranchConstants(function, parameters, captures) : null;
            var loads = continuation.SavedInputs ?? [];
            int[] saved = Enumerable.Range(0, parameters.Length).Reverse()
                .Where(index => loads.Any(load => load.Source == index)
                    || captures.Contains(parameters[index]) && constants?.ContainsKey(parameters[index]) != true)
                .ToArray();
            var slots = new Dictionary<int, int>();
            int live = Math.Max(EntryCallLiveCount(first, parameters), saved.DefaultIfEmpty(-1).Max() + 1);
            EmitFrameAllocation(live, saved.Length);
            var previousVariables = variables;
            var previousOrder = entryCaptureOrder;
            variables = new(StringComparer.Ordinal);
            entryCaptureOrder = parameters.Append(result.Name).Select((name, index) => (name, index))
                .Where(parameter => captures.Contains(parameter.name))
                .ToDictionary(parameter => parameter.name, parameter => parameter.index, StringComparer.Ordinal);
            for (int slot = 0; slot < saved.Length; slot++)
            {
                int input = saved[slot];
                slots.Add(input, slot);
                variables.Add(parameters[input], slot);
                owner.MoveRegister(
                    XRegisterTag,
                    input,
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(first);
            bool capturesResult = captures.Contains(result.Name);
            bool keepsResult = capturesResult || tail.Arguments.OfType<Expr.Variable>().Any(variable => variable.Name == result.Name);
            int destination = argument == 0 && keepsResult ? 1 : argument;
            owner.EmitClosureAllocation(captures.Count, keepsResult ? 1 : 0, 1);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: destination,
                captureConstants: constants,
                x0Capture: capturesResult ? result.Name : null
            );
            var moves = destination == argument ? continuation.Moves : [.. continuation.Moves, (argument, destination)];
            owner.EmitOrderedTailMoves(moves, continuation.Constants,
                loads.Select(load => (load.Destination, slots[load.Source])).ToList());
            EmitPreparedFrameTail(continuation, CallLocation(prefix, location), saved.Length);
            variables = previousVariables;
            entryCaptureOrder = previousOrder;

            return true;
        }

        private bool TryEmitCapturedClosureEntry(FunctionDefinition function)
        {
            if (recursiveClosure?.GuardFailure is null || recursiveClosure.SelfName is not null
                || function.Clauses.Any(clause => !CanReturnFromRegisters(clause)))
            {
                return false;
            }

            var clauses = function.Clauses;
            bool guardDispatch = clauses.All(clause => clause.Guard is not null
                && HasUnconditionalParameters(clause) && CanEmitSeparateEntryGuard(clause, clause.Guard));
            int atomRegister = -1;
            var atoms = new List<Atom>();
            if (!guardDispatch)
            {
                foreach (var clause in clauses)
                {
                    var literals = clause.Patterns
                        .Select((pattern, register) => (Pattern: pattern, Register: register))
                        .Where(entry => entry.Pattern is not Erlang.Pattern.Variable).ToArray();
                    if (clause.Guard is not null
                        || literals is not [{ Pattern: Pattern.Literal { Value: Atom atom }, Register: var register }]
                        || atomRegister >= 0 && atomRegister != register || atoms.Contains(atom))
                    {
                        return false;
                    }

                    atoms.Add(atom);
                    atomRegister = register;
                }
            }

            int branchLabels = guardDispatch ? clauses.Count - 1 : atoms.Count > 1 ? atoms.Count : 0;
            var labels = Enumerable.Range(0, branchLabels).Select(_ => Label()).ToArray();
            int failure = Label();
            if (guardDispatch)
            {
                for (int index = 0; index < clauses.Count; index++)
                {
                    var clause = clauses[index];
                    int next = index == labels.Length ? failure : labels[index];
                    EmitEntryGuardPrefix(clause, clause.Guard, next);
                    // On exact equality x0 can already hold the returned value.
                    bool returnsEquivalentFirstArgument = clause.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Variable left, Right: Expr.Variable right
                    } && clause.Body is Expr.Variable value
                        && (left.Name == value.Name && ArgumentRegister(clause, right.Name) == 0
                            || right.Name == value.Name && ArgumentRegister(clause, left.Name) == 0);
                    if (!returnsEquivalentFirstArgument)
                    {
                        owner.EmitBody(clause);
                    }

                    owner.instructions.WriteByte(Return);
                    if (next != failure)
                    {
                        Mark(next);
                    }
                }
            }
            else if (atoms.Count == 1)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, atomRegister);
                owner.LiteralOperand(atoms[0]);
                owner.EmitBody(clauses[0]);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitMembershipSelect(
                    atomRegister,
                    failure,
                    atoms.Select((atom, index) => (Key: (Term)atom, Label: labels[index]))
                        .OrderBy(entry => entry.Key, Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true)))
                );

                for (int index = 0; index < clauses.Count; index++)
                {
                    Mark(labels[index]);
                    owner.EmitBody(clauses[index]);
                    owner.instructions.WriteByte(Return);
                }
            }

            Mark(failure);
            EmitClosureFailureCall(function.Arity - recursiveClosure.CaptureCount);

            return true;

            static bool CanReturnFromRegisters(Clause clause)
            {
                var bindings = new HashSet<string>(StringComparer.Ordinal);
                foreach (var parameter in clause.Patterns.OfType<Pattern.Variable>())
                {
                    if (parameter.Name != VariableScopeNames.Wildcard && !bindings.Add(parameter.Name))
                    {
                        return false;
                    }
                }

                if (AttributeLiteral.TryNormalizeConstant(clause.Body, out _))
                {
                    return true;
                }

                return clause.Body switch
                {
                    Expr.Variable variable => bindings.Contains(variable.Name),
                    Expr.Tuple tuple => tuple.Items.All(IsRegisterOperand),
                    Expr.List { Items: [var head] } list => IsRegisterOperand(head)
                        && (list.Tail is null || IsRegisterOperand(list.Tail)),
                    _ => false
                };

                bool IsRegisterOperand(Expr item) => item is Expr.Variable variable
                    ? bindings.Contains(variable.Name)
                    : item is Expr.Literal { Value: Atom or Nil }
                        || item is Expr.Literal { Value: Integer integer } && integer.Value >= int.MinValue && integer.Value <= int.MaxValue;
            }
        }

        private void EmitClosureFailureCall(int arity, bool framed = false)
        {
            owner.Op(framed ? TailLocalCallWithFrame : TailLocalCall, BeamWire.UnsignedTag, arity);
            guardFailureOperands?.Add(recursiveClosure!.GuardFailure!, checked((int)owner.instructions.Position));
            owner.Operand(LabelTag, 0);
            if (framed)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSize);
            }
        }

        private static bool CanRejectClosureTupleAtEntry(Expr.Fun function)
        {
            if (function.Clauses is not [{ Guard: null } clause]
                || clause.Patterns.Count(pattern => pattern is Pattern.Tuple) != 1
                || !clause.Patterns.All(pattern => pattern is Pattern.Variable { }
                    || pattern is Pattern.Tuple tuple
                    && tuple.Items.Skip(HasTupleTag(tuple, out _) ? 1 : 0).All(item => item is Pattern.Variable)))
            {
                return false;
            }

            var bindings = clause.Patterns.SelectMany(Semantics.Variables).ToArray();

            return bindings.Distinct(StringComparer.Ordinal).Count() == bindings.Length;
        }

        private bool TryEmitEmptyListClosureCallChain(FunctionDefinition function, Clause clause, int failure)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [], Tail: null }, Pattern.Variable parameter],
                    Body: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Fun closure, Expr.Variable input] } first] } tail
                }
                || parameter.Name == VariableScopeNames.Wildcard || input.Name != parameter.Name
                || !TryResolveOrdinaryCall(first, out string? firstModule, preparedArgument: 0)
                || !TryResolveOrdinaryCall(tail, out string? tailModule, preparedArgument: 0)
                || ClosureCaptures.Capture(closure,
                    new Dictionary<string, Term>(StringComparer.Ordinal) { [parameter.Name] = Nil.Value }).Count != 0)
            {
                return false;
            }

            if (!HasProperListEntry(function, 0))
            {
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
            }
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(0, 2, 1);
            variables = new(StringComparer.Ordinal);
            EmitGeneralClosure(closure, heapChecked: true);
            owner.EmitCallLine(first, location);
            Call(firstModule, first.Function, 2);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                tailModule,
                [],
                []
            ), CallLocation(first, location), 0);

            return true;
        }

        private int selfSlot = -1;
        private int selfEntry;
        private int[] selfCaptures = [];

        private void PrepareClosureSelf(int[] arguments, int entry)
        {
            if (recursiveClosure?.SelfName is null)
            {
                return;
            }

            selfEntry = entry;
            selfCaptures = arguments[^recursiveClosure.CaptureCount..];
            if (!recursiveClosure.RequiresSelfValue)
            {
                return;
            }

            owner.EmitClosureAllocation(selfCaptures.Length, 0, 1);
            owner.Op(MakeFun, BeamWire.UnsignedTag, recursiveClosureIndex);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, selfCaptures.Length);
            foreach (int capture in selfCaptures)
            {
                owner.Operand(YRegisterTag, capture);
            }

            selfSlot = Save();
        }

        private bool IsClosureSelfCall(Expr.Apply apply) =>
            recursiveClosure?.SelfName is { } self
            && apply.Function is Expr.Variable variable && variable.Name == self
            && apply.Arguments.Count == recursiveClosure.Arity - recursiveClosure.CaptureCount
            && (selfSlot >= 0
                ? variables.TryGetValue(self, out int slot) && slot == selfSlot
                : !variables.ContainsKey(self) && !deferredPairMembers.ContainsKey(self));

        private void EmitClosureSelfCall(Expr.Apply apply, bool tail)
        {
            int operandBase = nextSlot;
            LoadCallArguments(apply.Arguments, null);
            for (int index = 0; index < selfCaptures.Length; index++)
            {
                Load(selfCaptures[index], apply.Arguments.Count + index);
            }

            if (!tail)
            {
                var previous = location;
                owner.EmitArithmeticLine(apply.SourceLine, ref previous);
            }
            owner.Op(tail ? TailLocalCallWithFrame : LocalCall, BeamWire.UnsignedTag, apply.Arguments.Count + selfCaptures.Length);
            owner.Operand(LabelTag, selfEntry);
            ReleaseOperandSlots(operandBase);
            if (tail)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSize);
            }
        }
    }
}
