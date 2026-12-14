using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record IntervalPlan(
            Expr.Case Decision,
            Expr.Call Read,
            Atom Ok,
            Atom Error,
            Expr.Call Inspect,
            Atom Missing,
            Expr.Call Default,
            Integer Same,
            Integer Different,
            Expr.Call Search,
            Expr.Binary Offset,
            Expr.Call Continue
        );

        private IntervalPlan? ReadIntervalPlan(FunctionDefinition function)
        {
            if (function.Clauses is not [var a, var b,
                {
                    Guard: null,
                    Patterns: [Pattern.Variable input, Pattern.Tuple { Items: [Pattern.Variable start, Pattern.Variable from] },
                    Pattern.Tuple { Items: [Pattern.Variable end, Pattern.Variable to] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable data] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable buffer] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable codec, Value: Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [Expr.Variable source] } inspect,
                                        Clauses: [
                                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: Expr.Call { Arguments: [] } fallback },
                                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable same }]
                                    }
                                },
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable amount, Value: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable lower, Right: Expr.Variable upper },
                                            Body: Expr.Literal { Value: Integer equal }
                                        },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal { Value: Integer different } }]
                                    }
                                },
                                Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [
                                    Expr.Variable bytes, Expr.Literal, Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus,
                                            Left: Expr.Variable baseValue, Right: Expr.Variable delta
                                        } offset]
                                    } search,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom found }, Pattern.Variable payload] }],
                                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 7 } next
                                    },
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: Expr.Literal { Value: Nil } }]
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, var ignored] }],
                            Body: Expr.Literal { Value: Nil }
                        }]
                    } decision
                }]
                || !ReadPairNormalization(
                    a,
                    1,
                    function.Name,
                    out _
                ) || !ReadPairNormalization(
                    b,
                    2,
                    function.Name,
                    out _
                )
                || !DistinctBindings(
                    input,
                    start,
                    from,
                    end,
                    to,
                    buffer,
                    codec,
                    other,
                    amount,
                    payload
                )
                || !IsWildcard(ignored) || ok.Equals(error) || input.Name != data.Name || source.Name != buffer.Name
                || other.Name != same.Name || lower.Name != start.Name || upper.Name != end.Name
                || bytes.Name != buffer.Name || baseValue.Name != start.Name || delta.Name != amount.Name
                || !MatchesVariables(
                    next.Arguments,
                    payload,
                    codec,
                    start,
                    from,
                    end,
                    to,
                    amount
                )
                || equal.Value < int.MinValue || equal.Value > int.MaxValue || different.Value < int.MinValue || different.Value > int.MaxValue
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(inspect, out _)
                || !TryResolveOrdinaryCallTarget(fallback, out _) || !entries.ContainsKey((next.Function, 7))
                || !localFunctions.TryGetValue((search.Function, 3), out var scanner) || owner.IsDeclaredNative((search.Function, 3))
                || scanner.Clauses.Any(row => !(row.Body is Expr.Tuple { Items: [Expr.Literal pairTag, _] } && pairTag.Value.Equals(found)
                    || row.Body is Expr.Literal atom && atom.Value.Equals(absent)
                    || row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } recursive && recursive.Function == scanner.Name)))
            {
                return null;
            }

            return new(
                decision,
                read,
                ok,
                error,
                inspect,
                missing,
                fallback,
                equal,
                different,
                search,
                offset,
                next
            );
        }

        private static bool MatchesVariables(IReadOnlyList<Expr> arguments, params Pattern.Variable[] expected) =>
            arguments.Count == expected.Length && arguments.Select(expr => (expr as Expr.Variable)?.Name).SequenceEqual(expected.Select(v => v.Name));

        private bool ReadPairNormalization(
            Clause row,
            int index,
            string name,
            out Term constant
        )
        {
            constant = null!;
            if (!HasUnconditionalParameters(row) || row.Guard is not Expr.Call guard
                || !MatchesDispatchGuard(guard, IsInteger, ((Pattern.Variable)row.Patterns[index]).Name)
                || row.Body is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } call || call.Function != name
                || call.Arguments[index] is not Expr.Tuple { Items: [Expr.Variable value, var suffix] }
                || value.Name != ((Pattern.Variable)row.Patterns[index]).Name || !TryFoldSourceConstant(suffix, out constant))
            {
                return false;
            }

            return call.Arguments.Select((arg, i) => i == index
                || arg is Expr.Variable input && input.Name == ((Pattern.Variable)row.Patterns[i]).Name).All(valid => valid);
        }

        private bool TryEmitIntervalDispatch(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || ReadIntervalPlan(function) is not { } plan)
            {
                return false;
            }

            int pairBranch = 0;
            for (int i = 1; i <= 2; i++)
            {
                var clause = function.Clauses[i - 1];
                ReadPairNormalization(
                    clause,
                    i,
                    function.Name,
                    out var constant
                );
                int other = Label();
                owner.Op(IsInteger, LabelTag, other);
                owner.Operand(XRegisterTag, i);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2, i);
                owner.Operand(XRegisterTag, i);
                owner.LiteralOperand(constant);
                EmitPreparedTail((Expr.Call)clause.Body, location);
                Mark(other);
                pairBranch = other;
            }

            owner.frameEntryTupleReads.Add((pairBranch, 1, 1, 3));
            int success = Label();
            int retain = Label();
            int separate = Label();
            int join = Label();
            int empty = Label();
            int invalid = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                failure
            );
            owner.EmitTuplePart(1, 1, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                failure
            );
            EmitFrameAllocation(4, 7);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(3, 4);
            SaveOutgoingX(2, 5);
            SaveOutgoingX(1, 6);
            SaveRequestField(2, 1, 3);
            var at = EmitBranchCall(plan.Read, location);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                invalid
            );
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(
                1,
                invalid,
                new[] { (Key: plan.Ok, Target: success), (Key: plan.Error, Target: empty) }
                .OrderBy(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(success);
            SaveRequestField(0, 1, 2);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(plan.Inspect, at);
            SaveOutgoingX(0, 1);
            owner.EmitAtomTest(0, plan.Missing.Name, retain);
            EmitFrameInitialization(1, 2);
            EmitBranchCall(plan.Default, at);
            SaveOutgoingX(0, 1);
            Mark(retain);
            for (int i = 5; i <= 6; i++)
            {
                owner.Op(GetTupleElement, YRegisterTag, i);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(YRegisterTag, i);
            }

            owner.Op(ExactEqualTest, LabelTag, separate);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(YRegisterTag, 5);
            owner.EmitConstant(plan.Same, 0, YRegisterTag);
            JumpTo(join);
            Mark(separate);
            owner.EmitConstant(plan.Different, 0, YRegisterTag);
            Mark(join);
            var previous = location;
            owner.EmitArithmeticLine(plan.Offset.SourceLine, ref previous);
            EmitCheckedArithmetic(plan.Offset.Operator, 0);
            owner.Operand(YRegisterTag, 6);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                (long)System.Numerics.BigInteger.Min(plan.Same.Value, plan.Different.Value),
                (long)System.Numerics.BigInteger.Max(plan.Same.Value, plan.Different.Value),
                YRegisterTag
            );
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(((Expr.Literal)plan.Search.Arguments[1]).Value, 1);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(2, 3);
            EmitBranchCall(plan.Search, previous);
            owner.Op(IsTuple, LabelTag, empty);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 6);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 5);
            ReloadOutgoingY(4, 3);
            ReloadOutgoingY(5, 4);
            ReloadOutgoingY(6, 2);
            EmitTailLocal(owner.LocalCallTarget(plan.Continue.Function, 7, entries[(plan.Continue.Function, 7)]), 7, 7);
            Mark(empty);
            owner.EmitConstant(Nil.Value, 0);
            owner.EmitFrameReturn(7);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(plan.Decision));

            return true;
        }

        private sealed record NumericListPrefix(
            int[] Heads,
            int Tail,
            RegisterArithmeticPlan Arithmetic,
            EntryCall Invoke
        );

        private NumericListPrefix? ReadNumericListPrefix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Pattern.List { Items: var heads, Tail: Pattern.Variable tail }],
                        Body: Expr.Sequence { Items: var body }
                    }
                ]
                || heads.Count < 2 || heads.Count + 1 >= FirstReservedXRegister
                || tail.Name == VariableScopeNames.Wildcard || body.Count != heads.Count + 1
                || body[^1] is not Expr.Tuple { Items: [Expr.Call invoke, Expr.Variable residual] }
                || residual.Name != tail.Name || invoke.Arguments.Count != heads.Count)
            {
                return null;
            }

            // X0 must retain the original argument through every rejecting
            // is_nonempty_list. The final extraction can retire that input.
            const int tailRegister = 2;
            var registers = new int[heads.Count];
            var sources = new Dictionary<string, int>(StringComparer.Ordinal) { [tail.Name] = tailRegister };
            for (int index = 0; index < heads.Count; index++)
            {
                registers[index] = index == heads.Count - 1 ? 0 : index == 0 ? 1 : index + 2;
                if (heads[index] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } head
                    || !sources.TryAdd(head.Name, registers[index]))
                {
                    return null;
                }
            }

            var expressions = new List<Expr>();
            var names = new HashSet<string>(sources.Keys, StringComparer.Ordinal);
            var outputs = new string[heads.Count];
            for (int index = 0; index < heads.Count; index++)
            {
                if (body[index] is not Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Value: Expr.Binary { Left: Expr.Variable input, Right: Expr.Literal { Value: Integer } } arithmetic
                    }
                    || !names.Add(binding.Name) || !sources.TryGetValue(input.Name, out int register)
                    || register != registers[index] || invoke.Arguments[index] is not Expr.Variable argument
                    || argument.Name != binding.Name)
                {
                    return null;
                }

                expressions.Add(arithmetic);
                outputs[index] = binding.Name;
            }

            // Include the returned tail in the live set of every GC BIF.
            expressions.Add(residual);
            if (PlanRegisterArithmetic(
                expressions,
                sources,
                sources.Count,
                tail: false
            ) is not { } plan || plan.Steps.Count != heads.Count || plan.Outputs[^1].Register != tailRegister)
            {
                return null;
            }

            var arguments = Enumerable.Repeat(VariableScopeNames.Wildcard, sources.Count).ToArray();
            for (int index = 0; index < outputs.Length; index++)
            {
                arguments[plan.Outputs[index].Register] = outputs[index];
            }

            if (ReadEntryCall(invoke, arguments) is not { } call || call.Module == ErlangModuleNames.Module)
            {
                return null;
            }

            return new NumericListPrefix(
                registers,
                tailRegister,
                plan,
                call
            );
        }

        private bool TryEmitNumericListPrefix(FunctionDefinition function, int failure)
        {
            if (ReadNumericListPrefix(function) is not { } prefix)
            {
                return false;
            }

            int source = 0;
            foreach (int head in prefix.Heads)
            {
                owner.EmitNonemptyList(source, failure);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    prefix.Tail
                );
                source = prefix.Tail;
            }

            var previous = EmitRegisterArithmetic(prefix.Arithmetic, location);
            int live = prefix.Arithmetic.Outputs.Max(output => output.Register) + 1;
            EmitFrameAllocation(live, 1);
            owner.MoveRegister(
                XRegisterTag,
                prefix.Tail,
                YRegisterTag,
                0
            );
            EmitEntryCall(prefix.Invoke, previous);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitArithmeticListEntry(FunctionDefinition function, int functionInfo)
        {
            int input = ReadNilBeforeConsInput(function.Clauses, out var ordered);
            if (input < 0 && function.Clauses.Count == 2)
            {
                input = ReadNilBeforeConsInput(function.Clauses.Reverse().ToArray(), out ordered);
            }

            if (input < 0 || function.Arity + 1 >= FirstReservedXRegister
                || ordered is not
                [
                { Guard: null, Body: Expr.Call tail } cons,
                { Guard: null, Body: Expr.Tuple tuple } empty
                ]
                || cons.Patterns[input] is not Pattern.List
                {
                    Items: [Pattern.Variable head],
                    Tail: Pattern.Variable rest
                }
                || tail.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(tail, out string? module))
            {
                return false;
            }

            var consInputs = ReadArithmeticListInputs(cons, input);
            var emptyInputs = ReadArithmeticListInputs(empty, input);
            if (consInputs is null || emptyInputs is null)
            {
                return false;
            }

            if (head.Name != VariableScopeNames.Wildcard && !consInputs.TryAdd(head.Name, function.Arity)
                || rest.Name != VariableScopeNames.Wildcard && !consInputs.TryAdd(rest.Name, input))
            {
                return false;
            }

            var consPlan = PlanRegisterArithmetic(
                tail.Arguments,
                consInputs,
                function.Arity + 1,
                tail: true
            );
            var emptyPlan = PlanRegisterArithmetic(
                tuple.Items,
                emptyInputs,
                function.Arity,
                tail: false
            );
            if (consPlan is null || emptyPlan is null || consPlan.Steps.Count + emptyPlan.Steps.Count == 0)
            {
                return false;
            }

            var arguments = ReadLocalArgumentFacts(function, listArithmetic: true);
            PairFacts listFacts = arguments?[input] ?? PairFacts.Unknown;
            if (arguments is not null)
            {
                var consFacts = new Dictionary<int, PairFacts>();
                var emptyFacts = new Dictionary<int, PairFacts>();
                for (int register = 0; register < arguments.Length; register++)
                {
                    if (register != input && (arguments[register] & PairFacts.Integer) != 0)
                    {
                        consFacts.Add(register, arguments[register]);
                        emptyFacts.Add(register, arguments[register]);
                    }
                }

                if ((listFacts & PairFacts.BitList) == PairFacts.BitList)
                {
                    consFacts.Add(function.Arity, PairFacts.BitValue);
                }

                if (consFacts.Count != 0)
                {
                    consPlan = PlanRegisterArithmetic(
                        tail.Arguments,
                        consInputs,
                        function.Arity + 1,
                        tail: true,
                        consFacts
                    )!;
                }

                if (emptyFacts.Count != 0)
                {
                    emptyPlan = PlanRegisterArithmetic(
                        tuple.Items,
                        emptyInputs,
                        function.Arity,
                        tail: false,
                        emptyFacts
                    )!;
                }
            }

            int fallback = Label();
            owner.EmitNonemptyList(input, fallback);
            bool readsHead = consPlan.Reads(function.Arity);
            bool readsTail = consPlan.Reads(input);
            if (readsHead && readsTail)
            {
                owner.Op(GetList, XRegisterTag, input);
                owner.Operand(XRegisterTag, function.Arity);
                owner.Operand(XRegisterTag, input);
            }
            else if (readsHead || readsTail)
            {
                owner.Op(readsHead ? GetHead : GetTail, XRegisterTag, input);
                owner.Operand(XRegisterTag, readsHead ? function.Arity : input);
            }

            var previous = EmitRegisterArithmetic(consPlan, location);
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            for (int argument = 0; argument < consPlan.Outputs.Count; argument++)
            {
                var operand = consPlan.Outputs[argument];
                if (operand.Constant is { } value)
                {
                    constants.Add((argument, value));
                }
                else if (operand.Register != argument)
                {
                    moves.Add((argument, operand.Register));
                }
            }

            owner.EmitOrderedTailMoves(moves, constants);
            EmitRegisterTailTarget(tail with { Module = module }, tail.Arguments.Count, previous);

            Mark(fallback);
            if ((listFacts & PairFacts.ProperList) == 0 && !HasProperListEntry(function, input))
            {
                owner.EmitNilTest(XRegisterTag, input, functionInfo);
            }

            EmitRegisterArithmetic(emptyPlan, owner.lastEmittedLine);
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            int live = emptyPlan.Outputs.Select(operand => operand.Register).DefaultIfEmpty(-1).Max() + 1;
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            foreach (var operand in emptyPlan.Outputs)
            {
                EmitRegisterArithmeticOperand(operand);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private static Dictionary<string, int>? ReadArithmeticListInputs(Clause clause, int list)
        {
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int register = 0; register < clause.Patterns.Count; register++)
            {
                if (register == list)
                {
                    continue;
                }

                if (clause.Patterns[register] is not Pattern.Variable variable
                    || variable.Name != VariableScopeNames.Wildcard && !inputs.TryAdd(variable.Name, register))
                {
                    return null;
                }
            }

            return inputs;
        }

        private sealed record RegisterArithmeticOperand(
            int Register,
            Term? Constant = null,
            int Type = 0,
            bool Bit = false,
            int RegisterTag = XRegisterTag
        );

        private sealed record RegisterArithmeticStep(
            Expr.Binary Expression,
            RegisterArithmeticOperand Left,
            RegisterArithmeticOperand Right,
            int Live,
            int Destination
        );

        private sealed record RegisterArithmeticPlan(
            IReadOnlyList<RegisterArithmeticStep> Steps,
            IReadOnlyList<RegisterArithmeticOperand> Outputs,
            IReadOnlySet<int> ReadInputs
        )
        {
            internal bool Reads(int register) => ReadInputs.Contains(register);
        }

        private static RegisterArithmeticPlan? PlanRegisterArithmetic(
            IReadOnlyList<Expr> expressions,
            IReadOnlyDictionary<string, int> inputs,
            int firstResult,
            bool tail,
            IReadOnlyDictionary<int, PairFacts>? inputFacts = null,
            IReadOnlyDictionary<int, int>? stackInputs = null,
            bool reuseLowestAvailable = false
        )
        {
            var operations = new List<(Expr.Binary Expression, RegisterArithmeticOperand Left,
                RegisterArithmeticOperand Right, int Preferred)>();
            var outputs = new List<RegisterArithmeticOperand>();
            for (int index = 0; index < expressions.Count; index++)
            {
                if (Read(expressions[index], tail ? index : 0) is not { } value)
                {
                    return null;
                }

                outputs.Add(value);
            }

            var uses = operations.SelectMany(operation => new[] { operation.Left, operation.Right })
                .Concat(outputs).Where(operand => operand.Constant is null)
                .GroupBy(operand => operand.Register).ToDictionary(group => group.Key, group => group.Count());
            var registers = uses.Keys.Where(value => value < firstResult).ToDictionary(value => value);
            var readInputs = registers.Keys.ToHashSet();
            var types = new Dictionary<int, int>();
            if (inputFacts is not null)
            {
                foreach (var (register, facts) in inputFacts)
                {
                    if ((facts & PairFacts.Integer) != 0)
                    {
                        types.Add(register, IntegerTypeBits);
                    }
                }
            }
            var steps = new List<RegisterArithmeticStep>();
            for (int index = 0; index < operations.Count; index++)
            {
                var (expression, left, right, preferred) = operations[index];
                int live = (stackInputs is null ? registers.Values : registers
                    .Where(pair => !stackInputs.ContainsKey(pair.Key)).Select(pair => pair.Value)).DefaultIfEmpty(-1).Max() + 1;
                var lhs = Resolve(left);
                var rhs = Resolve(right);
                Consume(left);
                Consume(right);
                int destination = preferred >= 0 && preferred <= live && IsAvailable(preferred)
                    ? preferred
                    : reuseLowestAvailable ? -1 : new[] { lhs, rhs }.Where(value => value.RegisterTag == XRegisterTag && value.Register >= 0)
                        .Select(value => value.Register).Where(IsAvailable)
                        .DefaultIfEmpty(-1).Min();
                if (destination < 0)
                {
                    destination = Enumerable.Range(0, live + 1).First(IsAvailable);
                }

                if (destination >= FirstReservedXRegister)
                {
                    return null;
                }

                int result = firstResult + index;
                registers.Add(result, destination);
                bool integer = IsIntegerRegisterArithmetic(expression.Operator);
                Refine(left, integer);
                Refine(right, integer);
                types.Add(
                    result,
                    integer || expression.Operator != ErlangOperators.Divide
                    && IsIntegerOperand(lhs) && IsIntegerOperand(rhs) ? IntegerTypeBits : NumberTypeBits
                );
                steps.Add(new(
                    expression,
                    lhs,
                    rhs,
                    live,
                    destination
                ));
            }

            return new(steps, outputs.Select(Resolve).ToArray(), readInputs);

            RegisterArithmeticOperand? Read(Expr expression, int preferred)
            {
                if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    return new(-1, constant);
                }

                if (expression is Expr.Variable variable && inputs.TryGetValue(variable.Name, out int register))
                {
                    return new(register);
                }

                if (expression is Expr.Binary binary && IsRegisterArithmeticOperator(binary.Operator)
                    && Read(binary.Left, -1) is { } left && Read(binary.Right, -1) is { } right)
                {
                    int result = firstResult + operations.Count;
                    operations.Add((binary, left, right, preferred));

                    return new(result);
                }

                return null;
            }

            RegisterArithmeticOperand Resolve(RegisterArithmeticOperand value) =>
                value.Constant is null
                    ? value with
                    {
                        Register = stackInputs?.GetValueOrDefault(value.Register, -1) is int slot && slot >= 0
                            ? slot : registers[value.Register],
                        RegisterTag = stackInputs?.ContainsKey(value.Register) == true ? YRegisterTag : XRegisterTag,
                        Type = types.GetValueOrDefault(value.Register),
                        Bit = ((inputFacts?.GetValueOrDefault(value.Register) ?? PairFacts.Unknown) & PairFacts.BitValue)
                            == PairFacts.BitValue
                    }
                    : value;

            void Refine(RegisterArithmeticOperand value, bool integer)
            {
                if (value.Constant is null && (integer || !types.ContainsKey(value.Register)))
                {
                    types[value.Register] = integer ? IntegerTypeBits : NumberTypeBits;
                }
            }

            static bool IsIntegerOperand(RegisterArithmeticOperand value) =>
                value.Constant is Integer || value.Type == IntegerTypeBits;

            bool IsAvailable(int register) => stackInputs is null ? !registers.ContainsValue(register)
                : !registers.Any(pair => pair.Value == register && !stackInputs.ContainsKey(pair.Key));

            void Consume(RegisterArithmeticOperand value)
            {
                if (value.Constant is null && --uses[value.Register] == 0)
                {
                    registers.Remove(value.Register);
                }
            }
        }

        internal static bool IsRegisterArithmeticOperator(string name) =>
            name is ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply or ErlangOperators.Divide
                or ErlangOperators.IntegerDivide or ErlangOperators.Remainder or ErlangOperators.BitwiseAnd
                or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.ShiftLeft
                or ErlangOperators.ShiftRight;

        private static bool IsIntegerRegisterArithmetic(string name) =>
            name is ErlangOperators.IntegerDivide or ErlangOperators.Remainder or ErlangOperators.BitwiseAnd
                or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.ShiftLeft
                or ErlangOperators.ShiftRight;

        private BeamSourceLocation EmitRegisterArithmetic(RegisterArithmeticPlan plan, BeamSourceLocation previous)
        {
            foreach (var step in plan.Steps)
            {
                owner.EmitArithmeticLine(step.Expression.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, step.Live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, step.Expression.Operator, 2));
                EmitRegisterArithmeticOperand(step.Left, typed: true);
                EmitRegisterArithmeticOperand(step.Right, typed: true);
                owner.Operand(XRegisterTag, step.Destination);
            }

            return previous;
        }

        private void EmitRegisterArithmeticOperand(RegisterArithmeticOperand operand, bool typed = false)
        {
            if (operand.Constant is { } constant)
            {
                owner.LiteralOperand(constant);
            }
            else if (typed && operand.Type != 0)
            {
                owner.EmitTypedRegister(
                    operand.Register,
                    operand.Type,
                    lower: operand.Bit ? 0 : null,
                    upper: operand.Bit ? 1 : null,
                    registerTag: operand.RegisterTag
                );
            }
            else
            {
                owner.Operand(operand.RegisterTag, operand.Register);
            }
        }
    }
}
