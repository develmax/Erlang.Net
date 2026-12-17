using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleFilterPlan(
            int[] Widths,
            Erlang.Pattern.Variable Capture,
            Expr.Binary Multiply,
            Integer Factor,
            Expr.Match Check,
            Expr.Call Filter,
            Expr.Fun Predicate,
            Expr.Call Convert,
            Expr.Match Alternative,
            Expr.Call Parse,
            Atom Tag
        );

        private bool TryEmitTupleFilterFlow(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (recursiveClosure is not null)
                return TryEmitCapturedSizePredicate(function);

            if (function.Arity != 1)
                return false;

            if (TryEmitStacktraceSubstitution(function))
                return true;

            if (ReadTupleFilter(function) is not { } plan)
                return false;

            int[] following = plan.Widths.Skip(1).Select(_ => Label()).ToArray();
            int common = Label();
            int alternative = Label();
            int invalid = Label();
            int rejected = Label();
            EmitProjectionTest(IsTuple, 0, alternative);
            for (int i = 0; i < plan.Widths.Length; i++)
            {
                bool last = i == plan.Widths.Length - 1;
                owner.Op(TestArity, LabelTag, last ? alternative : following[i]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, plan.Widths[i]);
                if (!last)
                {
                    JumpTo(common);
                    Mark(following[i]);
                }
            }

            Mark(common);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.TupleSize, 1));
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(XRegisterTag, 0);
            var at = location;
            owner.EmitArithmeticLine(plan.Multiply.SourceLine, ref at);
            EmitChainArithmetic(plan.Multiply.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                plan.Widths.Min(),
                MaxTupleArity
            );
            owner.LiteralOperand(plan.Factor);
            owner.Operand(XRegisterTag, 0);
            owner.EmitClosureAllocation(1, 1, 1);
            EmitGeneralClosure(
                plan.Predicate,
                heapChecked: true,
                destinationTag: YRegisterTag,
                captureRegisters: new Dictionary<string, int> { [plan.Capture.Name] = 0 }
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(plan.Convert, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(plan.Filter, at);
            EmitFoldNil(0, invalid);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(alternative);
            EmitFrameAllocation(1, 0);
            EmitBranchCall(plan.Parse, location);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                rejected
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(0);
            EmitBinaryDetailBadMatch(invalid, plan.Check, plan.Filter);
            EmitBinaryDetailBadMatch(rejected, plan.Alternative, plan.Parse);

            return true;
        }

        private TupleFilterPlan? ReadTupleFilter(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable value],
                    Guard: Expr.GuardAlternatives { Items.Count: >= 2 } guard,
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable bound, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply, Left: Expr.Literal { Value: Integer factor }, Right: var size
                                } multiply
                            },
                                Expr.Match
                            {
                                Pattern: var empty, Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.Filter, DynamicRemote: false,
                                    Arguments: [Expr.Fun { SelfName: null } predicate, Expr.Call convert]
                                } filter
                            } check,
                                Expr.Variable returned
                            ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] },
                            Value: Expr.Call parse
                        } match,
                            Expr.Variable output]
                    }
                }
                ]
                || !DistinctBindings(value, bound) || !DistinctBindings(input, field)
                || value.Name != returned.Name || field.Name != output.Name
                || !IsEmptyListPattern(empty) || !IsUnaryEntryTest(size, AutoImportNames.TupleSize, value)
                || !IsUnaryEntryTest(convert, AutoImportNames.TupleToList, value) || !HasClosureInputs(predicate, [value, bound], bound)
                || !TryResolveOrdinaryCallTarget(parse, out _) || !MatchesVariables(parse.Arguments, input)
                || factor.Value.Sign <= 0 || factor.Value > long.MaxValue / MaxTupleArity)
                return null;

            var widths = new List<int>();
            foreach (var decision in guard.Items)
            {
                if (decision is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: var inspect, Right: Expr.Literal { Value: Integer width }
                    }
                    || !IsUnaryEntryTest(inspect, AutoImportNames.TupleSize, value)
                    || width.Value.Sign < 0 || width.Value > MaxTupleArity || widths.Contains((int)width.Value))
                    return null;

                widths.Add((int)width.Value);
            }

            return new(
                widths.ToArray(),
                bound,
                multiply,
                factor,
                check,
                filter,
                predicate,
                convert,
                match,
                parse,
                tag
            );
        }

        private bool TryEmitCapturedSizePredicate(FunctionDefinition function)
        {
            if (recursiveClosure is not { GuardFailure: not null, CaptureCount: 1, SelfName: null, LexicalOwner: { } parent }
                || ReadTupleFilter(parent) is not { } plan
                || function.Clauses is not
                [
                    {
                        Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable captured],
                        Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Literal { Value: Integer lower }, Right: Expr.Variable argument },
                        Body: Expr.Binary
                        {
                            Operator: ErlangOperators.Less, Left: Expr.Literal { Value: Integer threshold },
                            Right: Expr.Binary { Operator: ErlangOperators.ShiftRight, Left: Expr.Variable left, Right: Expr.Variable right } shift
                        }
                    }
                ]
                || !DistinctBindings(input, captured) || input.Name != argument.Name || input.Name != left.Name
                || captured.Name != right.Name || captured.Name != plan.Capture.Name
                || plan.Predicate.Clauses is not [var source] || !ReferenceEquals(source.Body, function.Clauses[0].Body)
                || lower.Value.Sign < 0 || lower.Value > long.MaxValue || threshold.Value < long.MinValue || threshold.Value >= long.MaxValue)
                return false;

            int failed = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(lower);
            var at = location;
            owner.EmitArithmeticLine(shift.SourceLine, ref at);
            EmitChainArithmetic(shift.Operator, 2);
            owner.EmitTypedRegister(0, AnyTypeBits, lower: (long)lower.Value);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: (long)plan.Factor.Value * plan.Widths.Min());
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
            owner.LiteralOperand(Term.I((long)threshold.Value + 1));
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(failed);
            EmitClosureFailureCall(1);

            return true;
        }

        private bool TryEmitStacktraceSubstitution(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Try
                    {
                        Clauses: [], After: null, Body: Expr.Call read, Catches: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                    var ignored, Erlang.Pattern.Variable trace]
                            }],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Error, Arguments: [Expr.Tuple
                                { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable stack] }]
                            } report
                        }]
                    }
                }
                ]
                || !DistinctBindings(input, trace) || !IsWildcard(ignored) || stack.Name != trace.Name
                || !owner.ResolvesErlangBif(report) || !MatchesVariables(read.Arguments, input) || !TryResolveOrdinaryCallTarget(read, out _))
                return false;

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(1, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(read, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BuildStacktrace);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(tag, 0);
            EmitBranchTail(report, 1, at);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }
    }
}
