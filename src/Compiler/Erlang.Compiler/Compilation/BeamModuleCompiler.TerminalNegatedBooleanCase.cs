using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_bool can discard the badarg edge only when the
        // predicate is known to be boolean. Keep the comparison live
        // across the optional call, then negate it with an exact test.
        private bool TryEmitComparisonEffect(
            Expr body,
            (Pattern.Variable Variable, int Register)[]? inputs = null
        )
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || body is not Expr.Sequence
                {
                    Items: [.., Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Value: Expr.Binary comparison
                    }, Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse,
                        Left: Expr.Variable flag,
                        Right: Expr.Call { DynamicRemote: false } effect
                    } branch, Expr.Tuple result]
                } sequence
                || flag.Name != binding.Name || variables.ContainsKey(binding.Name) || deferredPairMembers.Count != 0
                || comparison.Operator is not (ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual
                    or ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual)
                || !BindColumnCall(ref effect) || !effect.Arguments.All(IsPreparedOperand)
                || effect.Arguments.OfType<Expr.Variable>().Any(v => v.Name == binding.Name))
            {
                return false;
            }

            // For symmetric comparisons the constant can move to the right
            // without changing the order of effects or numeric equality.
            var (value, literal) = comparison.Left is Expr.Literal
                ? (comparison.Right, comparison.Left)
                : (comparison.Left, comparison.Right);
            if (value is not Expr.Call { DynamicRemote: false } producer || !producer.Arguments.All(IsPreparedOperand)
                || literal is not Expr.Literal constant)
            {
                return false;
            }

            bool negate = false;
            foreach (var item in result.Items)
            {
                if (item is Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable input }
                    && input.Name == binding.Name)
                {
                    negate = true;
                }
                else if (item is not Expr.Literal && item is not Expr.Variable)
                {
                    return false;
                }
            }

            if (!negate || sequence.Items.Count > 4
                || inputs is not null && (decoderSlotCount != 0 || nextSlot != 0
                    || inputs.Any(input => input.Variable.Name == binding.Name)))
            {
                return false;
            }

            // Forward one fresh construction to its sole use. Other
            // arguments are already values, so evaluation order is fixed.
            if (sequence.Items.Count == 4)
            {
                if (sequence.Items[0] is not Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } prefix,
                        Value: Expr.List or Expr.Tuple
                    } build
                    || variables.ContainsKey(prefix.Name) || inputs?.Any(input => input.Variable.Name == prefix.Name) == true
                    || prefix.Name == binding.Name
                    || LocalFunctionEntries.Walk(build.Value).Any(node => node is not
                        (Expr.List or Expr.Tuple or Expr.Literal or Expr.Variable))
                    || producer.Arguments.OfType<Expr.Variable>().Count(v => v.Name == prefix.Name) != 1
                    || sequence.Items.Skip(1).SelectMany(LocalFunctionEntries.Walk)
                        .OfType<Expr.Variable>().Count(v => v.Name == prefix.Name) != 1)
                {
                    return false;
                }

                producer = producer with
                {
                    Arguments = producer.Arguments.Select(arg =>
                        arg is Expr.Variable v && v.Name == prefix.Name ? build.Value : arg).ToArray()
                };
            }

            int? reserved = null;
            if (inputs is not null)
            {
                // The predicate has the latest last use. It gets the low
                // slot so earlier arguments can die at the effect call.
                reserved = Slot();
                int live = inputs.Length == 0 ? 0 : inputs.Max(binding => binding.Register) + 1;
                EmitFrameAllocation(live, frameSize);
                EmitFrameInitialization(inputs.Length + 1, frameSize, reserved);
                foreach (var (variable, register) in inputs)
                {
                    int slot = Slot();
                    SaveOutgoingX(register, slot);
                    variables.Add(variable.Name, slot);
                }
            }

            var saved = result.Items.OfType<Expr.Variable>().Where(v => v.Name != binding.Name)
                .Select(v => variables[v.Name]).ToHashSet();
            var arguments = effect.Arguments.OfType<Expr.Variable>().Select(v => variables[v.Name]).ToHashSet();
            int? released = variables.Values.Where(slot => !saved.Contains(slot) && !arguments.Contains(slot))
                .OrderDescending().Cast<int?>().FirstOrDefault();
            Expression(producer);
            int predicate = reserved ?? released ?? Slot();
            string operation = IsNumericEquality(comparison) ? NumericComparisonBif(comparison) : comparison.Operator;
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(constant.Value);
            owner.Operand(YRegisterTag, predicate);

            int skip = Label();
            owner.Op(branch.Operator == ErlangOperators.OrElse ? ExactNotEqualTest : ExactEqualTest, LabelTag, skip);
            owner.Operand(YRegisterTag, predicate);
            owner.Operand(AtomTag, owner.Intern(ErlangBooleanAtoms.True));
            var previous = LoadCallArguments(effect.Arguments, null, orderSimpleOperands: true);
            int[] retired = arguments.Except(saved).Order().ToArray();
            if (retired.Length != 0)
            {
                ClearDetailSlots(retired);
            }

            EmitBranchCall(effect, previous);
            Mark(skip);
            EmitOwnedRecordHeap(result.Items.Count + 1, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.EmitTypedRegister(predicate, AtomTypeBits, registerTag: YRegisterTag);
            owner.Operand(AtomTag, owner.Intern(ErlangBooleanAtoms.False));
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (var item in result.Items)
            {
                if (item is Expr.Literal member)
                {
                    owner.LiteralOperand(member.Value);
                }
                else if (item is Expr.Variable variable)
                {
                    owner.Operand(YRegisterTag, variable.Name == binding.Name ? predicate : variables[variable.Name]);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }

            owner.EmitFrameReturn(frameSize);

            return true;
        }

        private bool TryEmitTerminalNegatedBooleanCase(Expr body)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || owner.receiveScratchRegisters is not null || recursiveClosure is not null)
            {
                return false;
            }

            Expr.Sequence? sequence = body as Expr.Sequence;
            Pattern.Variable? pending = null;
            if (sequence is not null)
            {
                if (sequence.Items is not
                    [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Value: Expr.Call prefix
                    },
                        Expr.Case
                    ] || HasBinding(binding.Name) || prefix.DynamicRemote
                    || !prefix.Arguments.All(argument => CanRead(argument, added: null)))
                {
                    return false;
                }

                pending = binding;
                body = sequence.Items[^1];
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Unary
                        {
                            Operator: ErlangOperators.Not,
                            Operand: Expr.Call { DynamicRemote: false } producer
                        } negation,
                        Right: var right
                    }
                } decision || negation.SourceLine <= 0 || !IsBooleanCase(decision)
                || !IsOrdinaryProducer(producer) || HasProvenBooleanResult(producer)
                || !producer.Arguments.All(argument => CanRead(argument, pending?.Name) || argument is Expr.Tuple
                {
                    Items: [var first, var second]
                } && CanRead(first, pending?.Name) && CanRead(second, pending?.Name)))
            {
                return false;
            }

            var predicates = new List<Expr.Call>();
            if (!ReadDisjunction(right) || predicates.Count < 2)
            {
                return false;
            }

            Expr success = decision.Clauses.Single(clause =>
                clause.Patterns is [Pattern.Literal { Value: Atom { Name: "true" } }]).Body;
            Expr rejected = decision.Clauses.Single(clause =>
                clause.Patterns is [Pattern.Literal { Value: Atom { Name: "false" } }]).Body;
            if (!CanReturn(success) || !CanReturn(rejected))
            {
                return false;
            }

            if (sequence is not null)
            {
                DiscardSequencePrefix(
                    sequence.Items,
                    guardFailure: null,
                    reuseCallSlots: true,
                    rememberRecords: true
                );
            }

            Expression(producer);
            int evaluate = Label();
            int succeed = Label();
            int reject = Label();
            int badArgument = Label();
            owner.EmitMembershipSelect(
                0,
                badArgument,
                [(new Atom("false"), evaluate), (new Atom("true"), reject)]
            );

            // Keep roots used on either return edge, including stack aliases.
            var remaining = ReadSlots([success, rejected]).ToHashSet();
            int[][] retired = new int[predicates.Count][];
            for (int index = predicates.Count - 1; index >= 0; index--)
            {
                retired[index] = ReadSlots(predicates[index].Arguments).Where(remaining.Add).Order().ToArray();
            }

            Mark(evaluate);
            for (int index = 0; index < predicates.Count; index++)
            {
                Expr.Call predicate = predicates[index];
                var argumentLocation = LoadCallArguments(predicate.Arguments, null, orderSimpleOperands: true);
                WriteFrameInitialization(owner.instructions, retired[index]);
                owner.EmitCallLine(predicate, argumentLocation);
                Call(predicate.Module, predicate.Function, predicate.Arguments.Count);
                bool last = index == predicates.Count - 1;
                owner.Op(last ? ExactEqualTest : ExactNotEqualTest, LabelTag, last ? reject : succeed);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(AtomTag, owner.Intern("true"));
            }

            Mark(succeed);
            Expression(success);
            owner.EmitFrameReturn(frameSize);

            Mark(reject);
            Expression(rejected);
            owner.EmitFrameReturn(frameSize);

            // sys_core_fold inverts the Boolean literals of the negated case
            // and preserves the negation's own failure annotation.
            Mark(badArgument);
            owner.EmitConstant(new Atom(ErlangErrorReasons.BadArgument), 0);
            owner.EmitLine(new(producer.PreprocessorFile ?? location.File, negation.SourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, "error", 1));
            owner.Operand(BeamWire.UnsignedTag, frameSize);

            return true;

            bool HasBinding(string name) => variables.ContainsKey(name) || deferredPairMembers.ContainsKey(name);

            bool CanRead(Expr expression, string? added) =>
                AttributeLiteral.TryNormalizeConstant(expression, out _)
                || expression is Expr.Variable variable
                && (variable.Name == added || variables.ContainsKey(variable.Name)
                    && !deferredPairMembers.ContainsKey(variable.Name));

            bool IsOrdinaryProducer(Expr.Call call) => call.Module is not null
                ? call.Module != ErlangModuleNames.Module
                : entries.ContainsKey((call.Function, call.Arguments.Count));

            bool ReadDisjunction(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } either)
                {
                    return ReadDisjunction(either.Left) && ReadDisjunction(either.Right);
                }

                if (expression is not Expr.Call call || !HasProvenBooleanResult(call)
                    || !call.Arguments.All(argument => CanRead(argument, pending?.Name)))
                {
                    return false;
                }

                predicates.Add(call);

                return true;
            }

            IEnumerable<int> ReadSlots(IEnumerable<Expr> expressions) => expressions
                .SelectMany(LocalFunctionEntries.Walk)
                .OfType<Expr.Variable>()
                .Select(variable => variables[variable.Name]);

            bool CanReturn(Expr expression) => CanRead(expression, pending?.Name)
                || expression is Expr.List { Items: [var head], Tail: var tail }
                && CanRead(head, pending?.Name) && (tail is null || CanRead(tail, pending?.Name));
        }
    }
}
