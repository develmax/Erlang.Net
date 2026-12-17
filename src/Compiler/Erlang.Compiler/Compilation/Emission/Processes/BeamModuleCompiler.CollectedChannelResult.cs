using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCollectedChannelResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context,
                        Erlang.Pattern.Variable mode], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable collector, Value: Expr.Call { Arguments: [] } start },
                    Expr.Call { Arguments: [Expr.Variable receiver, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self] } install,
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call execute },
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable channel, Erlang.Pattern.Variable raw] },
                                Value: Expr.Call read
                            } match,
                    Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: Expr.Call convert },
                    Expr.Case { Value: Expr.Tuple decision } choice]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    context,
                    mode,
                    collector,
                    result,
                    channel,
                    raw,
                    output
                )
                || collector.Name != receiver.Name || !owner.ResolvesErlangBif(self) || !MatchesVariables(execute.Arguments, input, context)
                || !MatchesVariables(read.Arguments, collector) || !MatchesVariables(convert.Arguments, raw, mode)
                || !MatchesVariables(decision.Items, result, channel)
                || !new[] { start, execute, read, convert }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryResolveOrdinaryCallTarget(install, out _) && !(install.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(install)))
                return false;

            var names = new[] { input, context, mode, collector, result, channel, raw, output }
                .Select(binding => binding.Name).ToHashSet(StringComparer.Ordinal);
            Atom? plain = null;
            Atom? boxed = null;
            var simple = new Dictionary<Atom, Action<BeamSourceLocation>>();
            var detailed = new Dictionary<Atom, Action<BeamSourceLocation>>();
            foreach (var arm in choice.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var pattern, Erlang.Pattern.Literal { Value: Atom key }] }] })
                    return false;

                if (pattern is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    plain ??= atom;
                    if (!plain.Equals(atom) || ReadChannelResult(
                        arm.Body,
                        names,
                        output,
                        mode,
                        null
                    ) is not { } emit || !simple.TryAdd(key, emit))
                        return false;
                }
                else if (pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable error] })
                {
                    boxed ??= tag;
                    if (!boxed.Equals(tag) || ReadChannelResult(
                        arm.Body,
                        names,
                        output,
                        mode,
                        error
                    ) is not { } emit || !detailed.TryAdd(key, emit))
                        return false;
                }
                else
                    return false;
            }

            if (plain is null || boxed is null || simple.Count < 2 || detailed.Count < 2)
                return false;

            int bad = Label();
            int failed = Label();
            int atomic = Label();
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            var at = EmitBranchCall(start, location);
            EmitReceiverSelf(1);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(install, at);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            ClearDetailSlots(2, 3);
            at = EmitBranchCall(execute, at);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 0);
            ClearDetailSlots(0);
            at = EmitBranchCall(read, at);
            EmitTupleArityGuard(0, 2, bad);
            SaveRequestField(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(1, 1);
            at = EmitBranchCall(convert, at);
            SaveOutgoingX(0, 0);
            owner.Op(IsTuple, LabelTag, atomic);
            owner.Operand(YRegisterTag, 3);
            owner.Op(IsTaggedTuple, LabelTag, failed);
            owner.EmitTypedRegister(3, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(boxed);
            EmitSavedRecordField(3, 1, 0);
            EmitChannels(detailed);
            Mark(atomic);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(plain);
            EmitChannels(simple);
            Mark(failed);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 3), (YRegisterTag, 2));
            EmitCaseEnd(CaseSourceLocation(choice));
            EmitBinaryDetailBadMatch(bad, match, read);

            return true;

            void EmitChannels(Dictionary<Atom, Action<BeamSourceLocation>> rows)
            {
                var arms = rows.Keys.Order(Comparer<Atom>.Create(CompareAtoms)).Select(key => (Key: (Term)key, Target: Label())).ToArray();
                owner.Op(SelectValue, YRegisterTag, 2);
                owner.EmitMembershipSelectTable(failed, arms);
                foreach (var arm in arms.Reverse())
                {
                    Mark(arm.Target);
                    rows[(Atom)arm.Key](at);
                }
            }
        }

        private Action<BeamSourceLocation>? ReadChannelResult(
            Expr body,
            HashSet<string> scope,
            Erlang.Pattern.Variable output,
            Erlang.Pattern.Variable mode,
            Erlang.Pattern.Variable? payload
        )
        {
            var bound = new HashSet<string>(scope, StringComparer.Ordinal);
            Expr.Call? convert = null;
            string? register = null;
            Expr.Bits? binary = null;
            List<BinaryConstructionSegment>? segments = null;
            if (payload is not null)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call call }, .., var last]
                    } sequence
                    || !BindOnce(bound, payload, first) || !MatchesVariables(call.Arguments, payload, mode) || !TryResolveOrdinaryCallTarget(call, out _))
                    return null;

                body = last;
                convert = call;
                register = first.Name;
                if (sequence.Items.Count != 2)
                {
                    if (sequence.Items is not [_, Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Bits bits }, _]
                        || !BindOnce(bound, second) || ReadBinaryConstruction(bits) is not [
                        { Kind: BinaryAppendSegment, Value: Expr.Variable left, Size: Expr.Literal },
                        { Kind: BitSegmentTypes.Integer, Value: Expr.Variable right, Size: Expr.Literal { Value: Integer { Value.Sign: > 0 } } }] parts
                        || left.Name != first.Name || right.Name != output.Name)
                        return null;

                    binary = bits;
                    segments = parts;
                    register = second.Name;
                }
            }

            if (body is not Expr.Tuple result || result.Items.Count == 0)
                return null;

            var operands = new List<Action>();
            foreach (var item in result.Items)
            {
                if (item is Expr.Variable value && value.Name == register)
                    operands.Add(() => owner.Operand(XRegisterTag, 0));
                else if (item is Expr.Variable captured && captured.Name == output.Name)
                    operands.Add(() => owner.Operand(YRegisterTag, 0));
                else if (TryFoldSourceConstant(item, out var literal))
                    operands.Add(() => owner.LiteralOperand(literal));
                else
                    return null;
            }

            return at =>
            {
                if (convert is not null)
                {
                    ReloadOutgoingY(1, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        3
                    );
                    EmitRangeTrim(3, 1);
                    at = EmitBranchCall(convert, at);
                }

                int words = operands.Count + 1;
                if (binary is null || segments is null)
                    EmitOwnedRecordHeap(words, convert is null ? 0 : 1);
                else
                {
                    owner.EmitArithmeticLine(binary.SourceLine, ref at);
                    var unit = System.Numerics.BigInteger.Max(BinaryConstructionResultUnit(segments), segments[0].Unit);
                    owner.BeginBinaryConstruction(
                        0,
                        1,
                        unit,
                        0,
                        segments.Count,
                        words
                    );
                    foreach (var part in segments)
                    {
                        owner.EmitBinarySegmentPrefix(
                            part.Kind,
                            part.Number,
                            part.Unit,
                            part.Endian
                        );
                        owner.Operand(part.Kind == BinaryAppendSegment ? XRegisterTag : YRegisterTag, 0);
                        owner.LiteralOperand(((Expr.Literal)part.Size).Value);
                    }
                }

                owner.EmitTupleHeader(XRegisterTag, operands.Count);
                foreach (var emit in operands)
                    emit();

                owner.EmitFrameReturn(convert is null ? 4 : 1);
            };
        }
    }
}
