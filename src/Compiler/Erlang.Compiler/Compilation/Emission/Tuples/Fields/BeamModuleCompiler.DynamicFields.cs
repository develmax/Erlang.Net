using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConstructedIdentityCatch(FunctionDefinition function)
        {
            // This proof depends only on the current function. No argument
            // or result fact from another function survives an on_load edge.
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.List or Expr.Tuple } prepare,
                            Expr.Try
                        {
                            Body: Expr.Call call, After: null, Clauses: var success,
                            Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom kind }, Pattern.Variable reason, var ignored]
                                }],
                                Body: var recovery
                            }]
                        }]
                    } sequence
                } clause]
                || !HasUnconditionalParameters(clause) || !IsWildcard(ignored) || IsWildcard(binding)
                || !TryResolveOrdinaryCallTarget(call, out var module)
                || !call.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == binding.Name)
                || call.Arguments.Any(argument => argument is not Expr.Variable && !TryFoldSourceConstant(argument, out _)))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            var bound = inputs.Append(binding).ToArray();
            string[] parameters = inputs.Select(input => input.Name).ToArray();
            if (parameters.Contains(binding.Name) || IsWildcard(reason) || bound.Any(input => input.Name == reason.Name)
                || success.Count > 0 && (!HasFreshIdentityExit(success[^1], bound)
                    || !success.SkipLast(1).All(ReturnsAlias)))
            {
                return false;
            }

            // Keep only the handler slot. The pure prefix executes outside
            // the protected region and all its values die at the call.
            var straight = sequence with { Items = [prepare, call] };
            if (LowerTerminalCaseArm(null, straight, parameters) is not { Tail: true, Calls.Length: 1 } arm
                || AllocateTerminalCaseRegisters(arm, parameters) is not
                {
                    EntrySpills.Length: 0, Projections.Length: 0, Calls: [
                    { Tail: true, Projections.Length: 0, Constructions: { HeapWords: > 0 } prefix } planned]
                }
                || planned.ArgumentProjections is { Length: > 0 })
            {
                return false;
            }

            // A catch receives class, reason and trace in X0..X2. Only
            // the reason can be used to construct the recovered result.
            string[] caught = [VariableScopeNames.Wildcard, reason.Name, VariableScopeNames.Wildcard];
            if (LowerTerminalCaseArm(
                null,
                recovery,
                caught,
                pureConstructionOnly: true
            ) is not { Calls.Length: 0 } handlerArm
                || AllocateTerminalCaseRegisters(handlerArm, caught) is not
                {
                    EntrySpills.Length: 0, Projections.Length: 0, ReturnProjections.Length: 0
                } handlerPlan)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(prefix.Live, 1, prefix.HeapWords);
            EmitTerminalConstructions(prefix, heapReserved: true);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitTerminalCallOperands(planned);
            EmitBranchCall(call with { Module = module }, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(handler);
            EmitCaughtClass(0, kind, propagate);
            EmitTerminalCaseArm(handlerPlan with { RemainingSlots = 1 }, frame: true, frameAlreadyOpen: true);
            EmitPropagatedCatch(propagate);

            return true;

            bool ReturnsAlias(Clause row) =>
                row is { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable result }
                && TryReadPatternAlias(alias, out var name, out var shape)
                && name.Name == result.Name && !IsWildcard(name) && bound.All(input => input.Name != name.Name)
                && shape is Pattern.Tuple tuple && tuple.Items.All(item => item is Erlang.Pattern.Variable or Erlang.Pattern.Literal);
        }

        private bool TryEmitWrappedIdentityCatch(FunctionDefinition function)
        {
            if (TryEmitConstructedIdentityCatch(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: var args, Body: Expr.Try
                    {
                        Body: Expr.Call call, After: null,
                        Clauses: var success,
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var ignored]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrap }, Expr.Variable value] }
                            }]
                    }
                }]
                || args.Any(arg => arg is not Erlang.Pattern.Variable) || !IsWildcard(ignored)
                || success.Count != 0 && (success is not
                    [{ Guard: null, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Variable returned }]
                    || !DistinctBindings([.. args.Cast<Erlang.Pattern.Variable>(), item]) || item.Name != returned.Name)
                || !DistinctBindings([.. args.Cast<Erlang.Pattern.Variable>(), reason]) || reason.Name != value.Name
                || !MatchesVariables(call.Arguments.Take(args.Count).ToArray(), args.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return false;
            }
            var extras = new List<(int Destination, Term Value)>();
            foreach (var argument in call.Arguments.Skip(args.Count))
            {
                if (!TryFoldSourceConstant(argument, out var literal))
                {
                    return false;
                }

                extras.Add((args.Count + extras.Count, literal));
            }

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(args.Count, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.EmitOrderedTailMoves([], extras);
            EmitBranchCall(call with { Module = module }, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(handler);
            EmitCaughtClass(0, kind, propagate);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(wrap, 1);
            owner.EmitFrameReturn(1);
            EmitPropagatedCatch(propagate);

            return true;
        }

        private sealed record DynamicFields(Expr.Bits Source, List<BinaryConstructionSegment> Parts);

        private DynamicFields? ReadDynamicFields(Expr expression)
        {
            if (expression is not Expr.Bits { Segments.Count: > 0 } bits
                || bits.Segments.Any(item => item.IsStringLiteral || item.Type is not (BitSegmentTypes.Integer or BitSegmentTypes.Binary)
                    || item.Value is not (Expr.Variable or Expr.RecordAccess or Expr.Call or Expr.Binary)
                    || item.Size is not (null or Expr.Literal { Value: Integer { Value.Sign: >= 0 } })))
            {
                return null;
            }
            var parts = ReadBinaryConstruction(bits);

            return parts.Count == bits.Segments.Count && parts.All(part => part.Bytes is null && part.Size is Expr.Literal)
                ? new(bits, parts) : null;
        }

        private BeamSourceLocation EmitDynamicFields(
            DynamicFields plan,
            int live,
            int destination,
            int heap,
            BeamSourceLocation at,
            Action<int> operand
        )
        {
            owner.EmitArithmeticLine(plan.Source.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                live,
                BinaryConstructionResultUnit(plan.Parts),
                destination,
                plan.Parts.Count,
                heap
            );
            for (int i = 0; i < plan.Parts.Count; i++)
            {
                var part = plan.Parts[i];
                EmitBinaryConstructionSegment(part);
                operand(i);
                owner.LiteralOperand(((Expr.Literal)part.Size).Value);
            }

            return at;
        }

        private bool TryEmitGuardedBinaryValue(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal literal, ..] args, Body: var body },
                { Guard: null, Patterns: var otherwise, Body: var result }]
                || !IndependentVariables(otherwise) || !IndependentVariables(args.Skip(1)) || !TryFoldSourceConstant(result, out var constant)
                || ReadDynamicFields(body) is not { } fields || args.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || fields.Parts.Any(part => part.Kind != BitSegmentTypes.Integer || part.Value is not Expr.Variable))
            {
                return false;
            }

            var names = args.Skip(1).Cast<Erlang.Pattern.Variable>().Select(arg => arg.Name).ToArray();
            int[] registers = fields.Parts.Select(part => 1 + Array.IndexOf(names, ((Expr.Variable)part.Value).Name)).ToArray();
            if (registers.Contains(0))
            {
                return false;
            }

            int fallback = Label();
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(literal.Value);
            EmitDynamicFields(
                fields,
                registers.Max() + 1,
                0,
                0,
                location,
                i => owner.Operand(XRegisterTag, registers[i])
            );
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            owner.EmitLiteralReturn(constant);

            return true;
        }
    }
}
