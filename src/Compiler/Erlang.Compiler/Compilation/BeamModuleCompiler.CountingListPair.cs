using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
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
            Expression(decision.Value);
            owner.EmitNonemptyList(0, notCons);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = location;
            owner.EmitArithmeticLine(increment.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(addend);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Op(PutList, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(listHead);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            Save(0, secondSlot);
            Save(1, firstSlot);
            JumpTo(joined);

            Mark(notCons);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            StoreConstant(emptySecond, secondSlot);
            StoreConstant(emptyFirst, firstSlot);
            JumpTo(joined);

            Mark(invalid);
            if (CaseSourceLocation(decision) is { } sourceLocation)
            {
                owner.EmitLine(sourceLocation);
            }
            owner.Op(CaseEnd, XRegisterTag, 0);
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
