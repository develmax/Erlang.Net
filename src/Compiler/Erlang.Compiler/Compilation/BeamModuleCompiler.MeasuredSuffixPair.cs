using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitPartInstruction(int live, int failure = 0)
        {
            owner.Op(GcBifThree, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.BinaryPart, 3));
        }

        private bool TryEmitMeasuredSuffixPair(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom input }, Erlang.Pattern.Variable arg]
                    }, var first],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom firstTag }, Expr.Call direct] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, var second],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom secondTag }, Expr.Call
                        {
                            Arguments: [
                            Expr.Variable state, Expr.List
                            {
                                Tail: null, Items: [var prefix,
                                Expr.Call
                                {
                                    Function: AutoImportNames.BinaryPart, Arguments: [
                                    Expr.Variable value, Expr.Literal { Value: Integer offset },
                                    Expr.Binary
                                    {
                                        Operator: ErlangOperators.Minus, Left: Expr.Call { Function: AutoImportNames.ByteSize } size,
                                        Right: Expr.Literal { Value: Integer decrement }
                                    } sub]
                                } suffix]
                            }]
                        } append]
                    }
                }]
                || ReadNestedState(first) is not { Alias: null } a || ReadNestedState(second) is not { Alias: { } binding } b
                || a.Width != b.Width || !a.Tag.Equals(b.Tag) || !DistinctBindings(a.Value, arg) || !DistinctBindings(source, binding, b.Value)
                || !MatchesVariables(direct.Arguments, a.Value, arg) || b.Value.Name != state.Name || value.Name != source.Name
                || !MatchesVariables(size.Arguments, source) || !owner.ResolvesErlangBif(size) || !owner.ResolvesErlangBif(suffix)
                || TermOrderLowerBound(decrement) is not long amount || amount < 0
                || ReadDynamicFields(prefix) is not { Parts: [{ Kind: BitSegmentTypes.Integer, Value: Expr.RecordAccess read }] } bits
                || !b.Owns(read) || !TryResolveOrdinaryCallTarget(direct, out _) || !TryResolveOrdinaryCallTarget(append, out _)
                || !HasProvenRecordInput(
                    function,
                    1,
                    a.Tag.Name,
                    a.Width
                ))
            {
                return false;
            }
            int other = Label();
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                0,
                input,
                2
            );
            owner.EmitTuplePart(1, a.Index, 2);
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                2,
                a.Key,
                2
            );
            EmitFrameAllocation(3, 0);
            owner.EmitTuplePart(2, 1, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(direct, location);
            EmitPairResult(firstTag, 0);

            Mark(other);
            owner.EmitTuplePart(1, b.Index, 2);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                b.Key,
                2
            );
            owner.EmitTuplePart(1, read.Index, 1);
            var at = EmitDynamicFields(
                bits,
                3,
                1,
                0,
                location,
                _ => owner.Operand(XRegisterTag, 1)
            );
            owner.EmitCallLine(size, at);
            at = CallLocation(size, at);
            EmitSizeInstruction(size.Function, 0, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.EmitArithmeticLine(sub.SourceLine, ref at);
            EmitCheckedArithmetic(sub.Operator, 4);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.LiteralOperand(decrement);
            owner.Operand(XRegisterTag, 3);
            owner.EmitCallLine(suffix, at);
            at = CallLocation(suffix, at);
            EmitPartInstruction(4);
            owner.EmitTypedRegister(0, MatchableTypeBits);
            owner.LiteralOperand(offset);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                -amount,
                MaximumBitSize - amount
            );
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(3, 0, 2 * ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.EmitTuplePart(2, 1, 0);
            EmitBranchCall(append, at);
            EmitPairResult(secondTag, 0);

            return true;
        }

        private bool TryEmitConditionalPacket(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [_, Erlang.Pattern.Variable tested, _, _] arguments, Guard: Expr.GuardAlternatives
                    {
                        Items: [
                        Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable one, Right: Expr.Literal { Value: Integer first } },
                        Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable two, Right: Expr.Literal { Value: Integer second } }]
                    },
                    Body: var immediate
                },
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable code, Erlang.Pattern.Variable value, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [var left, var right,
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.RecordAccess read },
                            Expr.Match { Pattern: Erlang.Pattern.Variable measured, Value: Expr.Call { Function: AutoImportNames.ByteSize } size },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable initial, Expr.If
                                {
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.RecordAccess check, Right: Expr.Literal limit },
                                        Body: Expr.List
                                        {
                                            Tail: null, Items: [
                                            Expr.Call encode, .., Expr.Call { Arguments: [Expr.Call prepare] } convert, var wide, Expr.Variable tail]
                                        } list
                                    },
                                    { Guard: var otherwise, Body: var narrow }]
                                }]
                            } append
                        },
                            Expr.Call finish]
                    }
                }]
                || !IndependentVariables(arguments) || IsWildcard(tested) || tested.Name != one.Name || tested.Name != two.Name
                || !TryFoldSourceConstant(immediate, out var constant) || ReadNestedState(pattern) is not { Alias: { } state } nested
                || !nested.Owns(read) || !nested.Owns(check) || !IsDefaultGuard(otherwise)
                || ReadProjectedFields(
                    left,
                    state.Name,
                    nested.Tag.Name,
                    nested.Width
                ) is not { } a
                || ReadProjectedFields(
                    right,
                    state.Name,
                    nested.Tag.Name,
                    nested.Width
                ) is not { } b
                || !DistinctBindings(
                    state,
                    nested.Value,
                    code,
                    value,
                    data,
                    bound,
                    measured,
                    result,
                    a.First,
                    b.First,
                    b.Last
                )
                || !IndependentVariables(
                    [a.Last],
                    state,
                    nested.Value,
                    code,
                    value,
                    data,
                    bound,
                    measured,
                    result,
                    a.First,
                    b.First,
                    b.Last
                )
                || !MatchesVariables(size.Arguments, data) || !owner.ResolvesErlangBif(size) || initial.Name != nested.Value.Name
                || !MatchesVariables(encode.Arguments, a.First) || !MatchesVariables(prepare.Arguments, b.First) || tail.Name != data.Name
                || !MatchesVariables(finish.Arguments, result, b.Last)
                || new[] { encode, prepare, convert, append, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadDynamicFields(wide) is not { } full || ReadDynamicFields(narrow) is not { } small
                || !HasProvenRecordInput(
                    function,
                    0,
                    nested.Tag.Name,
                    nested.Width
                ))
            {
                return false;
            }

            var fields = new Dictionary<string, int> { [bound.Name] = 0, [measured.Name] = 1, [code.Name] = 7, [value.Name] = 6 };
            if (full.Parts.Any(part => part.Kind != BitSegmentTypes.Integer || part.Value is not Expr.Variable item || !fields.ContainsKey(item.Name))
                || small.Parts.Any(part => part.Kind != BitSegmentTypes.Integer || part.Value is not Expr.Variable item
                    || item.Name != bound.Name && item.Name != value.Name))
            {
                return false;
            }
            var constants = new List<Term>();
            foreach (var item in list.Items.Skip(1).SkipLast(3))
            {
                if (!TryFoldSourceConstant(item, out var literal))
                {
                    return false;
                }
                constants.Add(literal);
            }

            int immediatePath = Label();
            int process = Label();
            int brief = Label();
            int join = Label();
            int secondBad = Label();
            int firstBad = Label();
            owner.Op(NumericNotEqualTest, LabelTag, immediatePath);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(first);
            owner.Op(NumericEqualTest, LabelTag, process);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(second);
            Mark(immediatePath);
            owner.EmitLiteralReturn(constant);
            Mark(process);
            owner.EmitTuplePart(0, nested.Index, 4);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                4,
                nested.Key,
                2
            );
            owner.EmitTuplePart(0, a.Read.Index, 5);
            owner.EmitTupleCheck(5, 2, firstBad);
            owner.EmitTuplePart(0, b.Read.Index, 6);
            owner.EmitTupleCheck(6, 2, secondBad);
            owner.EmitTuplePart(6, 1, 7);
            owner.EmitCallLine(size, location);
            EmitSizeInstruction(size.Function, 0, 8);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 8);
            EmitFrameAllocation(9, 8);
            int[] saved = [8, 7, 6, 4, 3, 2, 1];
            for (int i = 0; i < saved.Length; ++i)
            {
                SaveOutgoingX(saved[i], i + 1);
            }
            EmitSavedTupleField(
                XRegisterTag,
                0,
                read.Index,
                0
            );
            owner.EmitTuplePart(0, check.Index, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, brief);
            owner.LiteralOperand(limit.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(5, 0, 0);
            var before = CallLocation(size, location);
            var at = EmitBranchCall(encode, before);
            owner.EmitTuplePart(
                3,
                0,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(prepare, at);
            at = EmitBranchCall(convert, at);
            EmitDynamicFields(
                full,
                1,
                1,
                list.Items.Count * ConsHeapWords,
                at,
                i =>
            {
                int slot = fields[((Expr.Variable)full.Parts[i].Value).Name];
                if (slot == 1)
                {
                    owner.EmitTypedRegister(
                        slot,
                        IntegerTypeBits,
                        0,
                        MaximumBitSize,
                        registerTag: YRegisterTag
                    );
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }
            }
            );
            EmitBranchCons(() => owner.Operand(YRegisterTag, 5), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            foreach (var literal in constants.AsEnumerable().Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(literal), 0, 0);
            }
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 0, 1);
            JumpTo(join);
            Mark(brief);
            EmitDynamicFields(
                small,
                3,
                1,
                0,
                before,
                i =>
            {
                if (((Expr.Variable)small.Parts[i].Value).Name == value.Name)
                {
                    owner.Operand(XRegisterTag, 2);
                }
                else
                {
                    owner.Operand(YRegisterTag, 0);
                }
            }
            );
            Mark(join);
            owner.EmitTuplePart(
                4,
                1,
                0,
                YRegisterTag
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                7
            );
            EmitRangeTrim(7, 1);
            at = EmitBranchCall(append, location);
            ReloadOutgoingY(0, 1);
            EmitRetiredBranch(finish, 1, at);
            EmitProjectedFailure(secondBad, b, 6);
            EmitProjectedFailure(firstBad, a, 5);

            return true;
        }
    }
}
