using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? OrderIndependentListJoins(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(GetList)
            || !code.Span.Contains(GetTupleElement)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int start = 1; start + 10 < body.Count; start++)
        {
            if (body[start].Definition.Opcode != Move || ReadIndependentListJoin(body, start) is not { } join)
            {
                continue;
            }

            // After physical block placement, both arms fall through or
            // jump to the same join. Its independent Y definitions can be
            // ordered by slot without changing any input to either copy.
            Exchange(start);
            if (join.Swap)
            {
                Exchange(join.Nonempty);
                Exchange(join.Empty);
            }

            start = join.Empty + 1;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void Exchange(int index)
        {
            output.Write(code.Span[copied..body[index].Offset]);
            output.Write(code.Span[body[index + 1].Offset..body[index + 2].Offset]);
            output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
            copied = body[index + 2].Offset;
        }
    }

    private static (int Nonempty, int Empty, bool Swap)? ReadIndependentListJoin(
        IReadOnlyList<BeamInstruction> body, int save)
    {
        if (save == 0 || save + 10 >= body.Count
            || body[save - 1].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[save] is not
            {
                Definition.Opcode: Move, Operands: [
                { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true } result,
                { Kind: BeamOperandParameters.Y, TypeIndex: null } destination]
            }
            || body[save + 1] is not
            {
                Definition.Opcode: GetTupleElement, Operands: [
                { Kind: BeamOperandParameters.Y, TypeIndex: null } tuple, _,
                { Kind: BeamOperandParameters.X, TypeIndex: null } cursor]
            }
            || destination == tuple || cursor == result
            || body[save + 2] is not { Definition.Opcode: IsNonemptyList, Operands: [var empty, var tested] }
            || tested != cursor || body[save + 3] is not { Definition.Opcode: GetList, Operands: [var source, var head, var tail] }
            || source != cursor || head != result || tail != cursor)
        {
            return null;
        }

        int first = save + 4;
        while (first < body.Count && body[first].Definition.Opcode is Line or GcBifTwo or TestHeap or PutList)
        {
            first++;
        }

        int second = first + 5;
        if (second + 2 >= body.Count
            || body[first] is not { Definition.Opcode: Move, Operands: [var x, { Kind: BeamOperandParameters.Y } a] }
            || body[first + 1] is not { Definition.Opcode: Move, Operands: [var y, { Kind: BeamOperandParameters.Y } b] }
            || x != head || y != tail || a.Value == b.Value
            || body[first + 2] is not { Definition.Opcode: Jump, Operands: [var join] }
            || body[first + 3] is not { Definition.Opcode: Label, Operands: [var alternative] }
            || alternative.Value != empty.Value
            || body[first + 4] is not { Definition.Opcode: IsNil, Operands: [_, var checkedTail] }
            || checkedTail != cursor
            || body[second] is not { Definition.Opcode: Move, Operands: [var left, var otherA] }
            || body[second + 1] is not { Definition.Opcode: Move, Operands: [var right, var otherB] }
            || a != otherA || b != otherB || left.Kind == BeamOperandParameters.Y || right.Kind == BeamOperandParameters.Y
            || body[second + 2] is not { Definition.Opcode: Label, Operands: [var merged] }
            || join.Value != merged.Value)
        {
            return null;
        }

        return (first, second, a.Value > b.Value);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCountingListPair(Expr.Case decision, int firstSlot, int secondSlot)
        {
            if (owner.receiveScratchRegisters is not null
                || decision.Value is not Expr.Variable && !CanUseCheckedRecordListPairSelector(decision)
                || ReadListPairSelectorBindings(decision) is not { } pair
                || variables.ContainsKey(pair.Head.Name) || variables.ContainsKey(pair.Tail.Name)
                || deferredPairMembers.ContainsKey(pair.Head.Name) || deferredPairMembers.ContainsKey(pair.Tail.Name)
                || !AttributeLiteral.TryNormalizeConstant(decision.Clauses[0].Body, out Term empty)
                || empty is not TupleTerm { Items: [var emptyFirst, var emptySecond] }
                || decision.Clauses[1].Body is not Expr.Tuple
                {
                    Items:
                    [
                        Expr.Variable first,
                        Expr.List
                    {
                        Items:
                            [
                                var prefix,
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable source, Right: Expr.Literal { Value: Integer addend }
                            } increment
                            ],
                        Tail: Expr.Variable tail
                    }
                    ]
                }
                || first.Name != pair.Head.Name || source.Name != pair.Head.Name || tail.Name != pair.Tail.Name
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term listHead))
            {
                return false;
            }

            int notCons = Label();
            int invalid = Label();
            int joined = Label();
            // The checked record can supply the selector independently of
            // the preceding call result in X0. Reuse the selector for the tail.
            int cursor = 0;
            if (decision.Value is Expr.RecordAccess access
                && CheckedRecordSlot(access.Value, access.Name, access.Arity) is int slot)
            {
                cursor = 1;
                EmitSavedRecordField(slot, access.Index, cursor);
            }
            else
            {
                Expression(decision.Value);
            }

            int head = 1 - cursor;
            owner.EmitNonemptyList(cursor, notCons);
            owner.EmitListParts(
                cursor,
                XRegisterTag,
                head,
                XRegisterTag,
                cursor
            );
            var at = location;
            owner.EmitArithmeticLine(increment.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
            owner.Operand(XRegisterTag, head);
            owner.LiteralOperand(addend);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Op(PutList, XRegisterTag, 2);
            owner.Operand(XRegisterTag, cursor);
            owner.Operand(XRegisterTag, cursor);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(listHead);
            owner.Operand(XRegisterTag, cursor);
            owner.Operand(XRegisterTag, cursor);
            Save(cursor, secondSlot);
            Save(head, firstSlot);
            JumpTo(joined);

            Mark(notCons);
            owner.EmitNilTest(XRegisterTag, cursor, invalid);
            StoreConstant(emptySecond, secondSlot);
            StoreConstant(emptyFirst, firstSlot);
            JumpTo(joined);

            Mark(invalid);
            if (CaseSourceLocation(decision) is { } sourceLocation)
            {
                owner.EmitLine(sourceLocation);
            }
            owner.Op(CaseEnd, XRegisterTag, cursor);
            Mark(joined);

            return true;

            void Save(int register, int slot) => owner.MoveRegister(
                XRegisterTag,
                register,
                YRegisterTag,
                slot
            );

            void StoreConstant(Term value, int slot)
            {
                owner.instructions.WriteByte(Move);
                owner.LiteralOperand(value);
                owner.Operand(YRegisterTag, slot);
            }
        }
    }
}
