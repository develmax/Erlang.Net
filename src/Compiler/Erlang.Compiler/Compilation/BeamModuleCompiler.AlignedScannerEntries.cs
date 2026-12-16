using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A caller can pass a constructed binary, a matched binary tail,
        // or an alias of a pattern whose every segment is byte-aligned.
        // Follow only lexical paths that cannot shadow a proven name.
        private bool HasAlignedScannerCallers(FunctionDefinition definition, int argument = 0)
        {
            return HasOnlyLocalCalls(
                definition,
                definition.Arity,
                (caller, call) =>
                call.Arguments[argument] switch
                {
                    Expr.Bits literal => literal.Segments.All(Aligned),
                    Expr.Literal { Value: BitString { IsBinary: true } } => true,
                    Expr.Variable name => caller.Clauses.Any(row => InRow(
                        row,
                        name.Name,
                        call,
                        false
                    )),
                    _ => false
                }
            );

            static bool Aligned(BitSegment segment) =>
                IsByte(segment) || segment.Type == BitSegmentTypes.Binary && segment.Unit == BitSyntaxDefaults.BinaryUnit;

            static bool Proves(Pattern pattern, string variable)
            {
                if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out var shape))
                {
                    if (bound.Name == variable && shape is BitPattern bits && bits.Segments.All(item => Aligned(item.Specification)))
                    {
                        return true;
                    }

                    pattern = shape;
                }

                return pattern is BitPattern { Segments: [.., var last] }
                    && ReadBinaryTailBinding(last) is { } tail && tail.Name == variable;
            }

            static bool InRow(
                Clause clause,
                string variable,
                Expr.Call target,
                bool aligned
            ) =>
                InBody(
                    clause.Body,
                    variable,
                    target,
                    aligned || clause.Patterns.Any(pattern => Proves(pattern, variable))
                );

            static bool InBody(
                Expr expression,
                string variable,
                Expr.Call target,
                bool aligned
            )
            {
                if (ReferenceEquals(expression, target))
                {
                    return aligned;
                }

                return expression switch
                {
                    Expr.Sequence steps => steps.Items.Any(item => InBody(
                        item,
                        variable,
                        target,
                        aligned
                    )),
                    Expr.Block block => InBody(
                        block.Body,
                        variable,
                        target,
                        aligned
                    ),
                    Expr.Case decision => decision.Clauses.Any(row => InRow(
                        row,
                        variable,
                        target,
                        aligned
                    )),
                    Expr.Try attempt => attempt.Clauses.Any(row => InRow(
                        row,
                        variable,
                        target,
                        aligned
                    )),
                    _ => false
                };
            }
        }

        private sealed record AlignedScanResume(byte[] Prefix, Atom Module, Atom Handler);

        private static AlignedScanResume? ReadScanResume(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var head, ..],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom handler },
                        Expr.List { Items: [var first, ..], Tail: null } args]
                    }
                }
                || row.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var inputs = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs) || !MatchesVariables(args.Items.Skip(1).ToArray(), inputs))
            {
                return null;
            }

            if (ReadBinaryLiteral(head) is { Length: 0 } && TryFoldSourceConstant(first, out var empty)
                && empty is BitString { BitLength: 0 })
            {
                return new([], module, handler);
            }

            return head is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out var pattern)
                && DistinctBindings([bound, .. inputs]) && first is Expr.Variable original && bound.Name == original.Name
                && ReadBinaryLiteral(pattern) is { Length: > 0 } prefix
                    ? new(prefix, module, handler) : null;
        }

        private void EmitScanResume(AlignedScanResume plan, int width, bool retainInput = false)
        {
            EmitOwnedRecordHeap(4 + ConsHeapWords * width, width);
            int? tail = null;
            for (int i = width - 1; i >= 0; i--)
            {
                int destination = !retainInput && plan.Prefix.Length == 0 ? 0 : i;
                if (i == 0 && !retainInput && plan.Prefix.Length == 0)
                {
                    EmitBranchCons(() => owner.LiteralOperand(new BitString([])), tail, destination);
                }
                else
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, i), tail, destination);
                }

                tail = destination;
            }

            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Module);
            owner.LiteralOperand(plan.Handler);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
        }

        private sealed record ScanLimit(
            int Register,
            Term Value,
            Expr.Call Target,
            Term Reason,
            int Argument
        );

        private ScanLimit? ReadScanLimit(Clause row)
        {
            if (row is not { Guard: null, Body: Expr.Call { Arguments: [Expr.Literal reason, Expr.Variable value] } call }
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            int limit = -1;
            int argument = -1;
            Term? test = null;
            for (int i = 0; i < row.Patterns.Count; i++)
            {
                var item = row.Patterns[i];
                if (item is Erlang.Pattern.Literal literal && limit < 0)
                {
                    limit = i;
                    test = literal.Value;
                }
                else if (item is Erlang.Pattern.Variable input && input.Name == value.Name && argument < 0 && !IsWildcard(input))
                {
                    argument = i;
                }
                else if (!IsEffectWildcard(item))
                {
                    return null;
                }
            }

            return argument < 0 || test is null ? null : new(
                limit,
                test,
                call,
                reason.Value,
                argument
            );
        }

        private void EmitScanLimit(ScanLimit plan)
        {
            int scan = Label();
            owner.Op(ExactEqualTest, LabelTag, scan);
            owner.Operand(XRegisterTag, plan.Register);
            owner.LiteralOperand(plan.Value);
            if (plan.Argument != 1)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    plan.Argument,
                    XRegisterTag,
                    1
                );
            }

            owner.EmitConstant(plan.Reason, 0);
            EmitRegisterTailTarget(plan.Target, 2);
            Mark(scan);
        }

        private void EmitScanEntry(int width, AlignedScanResume empty, int failure)
        {
            int next = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, width);
            EmitBitMatchHeader(
                width,
                next,
                2,
                0,
                null
            );
            EmitScanResume(empty, width);
            Mark(next);
            EmitScanByte(width, width + 1, failure);
        }

        private void EmitScanByte(int context, int register, int failure)
        {
            ReadScanOctet(
                context,
                register,
                failure,
                register
            );
            SaveScanPosition(context, register + 1);
        }

        private void ReadScanOctet(
            int context,
            int register,
            int failure,
            int live
        )
        {
            EmitBitMatchHeader(
                context,
                failure,
                9,
                ByteMatrixWidth,
                BitSyntaxDefaults.NumericUnit
            );
            owner.Operand(AtomTag, owner.Intern(BitSegmentTypes.Integer));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(BeamWire.UnsignedTag, ByteMatrixWidth);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.NumericUnit);
            owner.Operand(XRegisterTag, register);
        }

        private void SaveScanPosition(int context, int position)
        {
            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Operand(BeamWire.UnsignedTag, position);
        }

        private void EmitScanKey(int register, byte value, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                byte.MinValue,
                byte.MaxValue
            );
            owner.LiteralOperand(Term.I(value));
        }

        private void EmitScanByteMatch(
            int context,
            byte value,
            int failure,
            int? tail = null
        )
        {
            EmitBitMatchHeader(
                context,
                failure,
                tail is null ? 7 : 11,
                ByteMatrixWidth,
                BitSyntaxDefaults.NumericUnit
            );
            EmitFixedBitEquality(ByteMatrixWidth, value);
            if (tail is int register)
            {
                EmitByteTailOperands(register, register, BitSyntaxDefaults.NumericUnit);
            }
        }

        private void EmitScanSuffix(
            int context,
            int destination,
            int live,
            int tag = YRegisterTag
        )
        {
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(tag, destination);
            owner.Operand(BeamWire.UnsignedTag, live);
        }

        private void ResumeAtScanPosition(
            int context,
            int position,
            int failure,
            AlignedScanResume plan
        )
        {
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            EmitBitMatchHeader(
                context,
                failure,
                2,
                0,
                null
            );
            EmitScanResume(plan, context);
        }

        private static (byte[] Prefix, Erlang.Pattern.Variable Tail)? ReadAlignedPrefix(Pattern pattern)
        {
            if (pattern is not BitPattern { Segments: [.., var last] } bits
                || ReadBinaryTailBinding(last) is not { } tail
                || ReadBinaryLiteral(bits with { Segments = bits.Segments.SkipLast(1).ToArray() }) is not { } prefix)
            {
                return null;
            }

            return (prefix, tail);
        }

        private bool TryEmitResumableApplyScanner(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                var limit, var empty,
                {
                    Guard: null, Patterns: [
                        AliasPattern alias, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable method, Erlang.Pattern.Variable args] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable key,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom special }], Body: Expr.Call extend },
                        { Guard: null, Patterns: [var wildcard], Body: Expr.Call simple }]
                    }
                },
                var partial,
                {
                    Guard: null,
                    Patterns: [BitPattern { Segments: [var bytePart, var tailPart] }, Erlang.Pattern.Variable state,
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable next],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable suffix, Expr.Call { Arguments: [Expr.Variable previous, var amount] } update,
                        Expr.Variable kept, Expr.Variable more]
                    } recur
                }]
                || ReadScanLimit(limit) is not { } limitPlan || ReadScanResume(empty) is not { Prefix.Length: 0 } blank
                || !TryReadPatternAlias(alias, out var input, out var shape)
                || ReadAlignedPrefix(shape) is not ([var first, var second], var tail)
                || !DistinctBindings(
                    input,
                    a,
                    b,
                    module,
                    method,
                    args
                )
                || !(IsWildcard(tail) || DistinctBindings(
                    input,
                    a,
                    b,
                    module,
                    method,
                    args,
                    tail
                ))
                || key.Name != method.Name || !IsEffectWildcard(wildcard)
                || ReadFixedApply(extend) is not (Expr.Variable receiver, var selected, [
                    Expr.List
                {
                    Items: [Expr.Variable data], Tail: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable original,
                        Right: Expr.List { Items: var values, Tail: null }
                    } append
                }])
                || receiver.Name != module.Name || data.Name != input.Name || original.Name != args.Name
                || !(selected is Expr.Variable variable && variable.Name == method.Name
                    || selected is Expr.Literal { Value: Atom atom } && atom.Name == special.Name)
                || !MatchesVariables(values, a, b)
                || ReadFixedApply(simple) is not (Expr.Variable mod, Expr.Variable member, [
                    Expr.List { Items: [Expr.Variable payload], Tail: Expr.Variable arguments }])
                || mod.Name != module.Name || member.Name != method.Name || payload.Name != input.Name || arguments.Name != args.Name
                || ReadScanResume(partial) is not { Prefix: [var start] } interrupted || start != first
                || !IsByte(bytePart.Specification) || bytePart.Value is not Erlang.Pattern.Variable ignored
                || ReadBinaryTailBinding(tailPart) is not { } rest || !DistinctBindings(
                    rest,
                    state,
                    context,
                    next
                )
                || !IsWildcard(ignored) && !DistinctBindings(
                    ignored,
                    rest,
                    state,
                    context,
                    next
                )
                || suffix.Name != rest.Name || previous.Name != state.Name || kept.Name != context.Name || more.Name != next.Name
                || !TryResolveOrdinaryCallTarget(update, out var target) || !TryFoldSourceConstant(amount, out var delta)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || !HasAlignedScannerCallers(function))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            EmitScanLimit(limitPlan);
            EmitScanEntry(4, blank, failure);
            int ordinary = Label();
            int restore = Label();
            int advance = Label();
            EmitScanKey(5, first, advance);
            EmitScanByteMatch(4, second, restore);
            owner.EmitTupleCheck(3, 3, restore);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 5);
            owner.EmitTuplePart(3, 2, 3);
            owner.EmitAtomTest(5, special.Name, ordinary);
            EmitFrameAllocation(5, 2, 2 * ConsHeapWords);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(0, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.MoveToX0(XRegisterTag, 3);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            owner.EmitConstant(special, 2);
            ReloadOutgoingY(0, 1);
            EmitPreparedApply(
                extend,
                1,
                2,
                at
            );

            Mark(ordinary);
            EmitFrameAllocation(6, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 3, 0);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            EmitPreparedApply(
                simple,
                1,
                0,
                location
            );
            Mark(restore);
            ResumeAtScanPosition(
                4,
                6,
                advance,
                interrupted
            );
            Mark(advance);
            EmitFrameAllocation(5, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            EmitScanSuffix(4, 0, 5);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(delta, 1);
            at = EmitBranchCall(update with { Module = target }, location);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                recur,
                null,
                [],
                []
            ), at, 3);

            return true;
        }
    }
}
