using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSelectedAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable mode, Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable tail],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call seed },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable choice, Value: Expr.Case
                            {
                                Value: Expr.Variable variable,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom a }], Body: Expr.Literal yes },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom b }], Body: Expr.Literal no }]
                            }
                        },
                        var result]
                    }
                }]
                || !DistinctBindings(
                    mode,
                    prefix,
                    tail,
                    first,
                    choice
                ) || mode.Name != variable.Name || a.Equals(b)
                || !TryResolveOrdinaryCallTarget(seed, out _) || ReadConstantArguments(seed.Arguments) is not { } args
                || ReadFiniteAtomArguments(function, 0, requireInferredAtomType: false) is not { } domain
                || !domain.SetEquals([a, b]))
            {
                return false;
            }

            // Fold constant cons prefixes before walking the remaining ++ calls from right to left.
            var slots = new Dictionary<string, int> { [first.Name] = 0, [prefix.Name] = 2, [choice.Name] = 3 };
            var operands = new List<(int Slot, Term? Literal, int Line)>();
            while (result is Expr.Binary { Operator: ErlangOperators.Append } append)
            {
                if (append.Left is Expr.Variable part && slots.Remove(part.Name, out int slot))
                {
                    operands.Add((slot, null, append.SourceLine));
                }
                else if (append.Left is Expr.Literal literal)
                {
                    operands.Add((-1, literal.Value, append.SourceLine));
                }
                else
                {
                    return false;
                }

                result = append.Right;
            }

            if (slots.Count != 0 || result is not Expr.Variable rest || rest.Name != tail.Name
                || operands is not [{ Slot: 0 }, .., { Slot: 2 }, { Literal: Cons { Tail: Nil } cell }])
            {
                return false;
            }

            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            for (int i = 2; i >= 0; i--)
            {
                SaveOutgoingX(i, 3 - i);
            }

            var at = EmitLiteralInvocation(seed, args, location);
            SaveOutgoingX(0, 0);
            int other = Label();
            int join = Label();
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(a);
            owner.EmitConstant(yes.Value, 3, YRegisterTag);
            JumpTo(join);
            Mark(other);
            owner.EmitConstant(no.Value, 3, YRegisterTag);
            Mark(join);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(cell.Head);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            for (int i = operands.Count - 2; i >= 0; --i)
            {
                var operand = operands[i];
                if (i != operands.Count - 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                if (operand.Literal is { } constant)
                {
                    owner.EmitConstant(constant, 0);
                }
                else
                {
                    Load(operand.Slot);
                    if (operand.Slot != 0)
                    {
                        EmitFrameInitialization(operand.Slot == 2 ? 1 : operand.Slot, operand.Slot + 1);
                    }
                }

                owner.EmitArithmeticLine(operand.Line, ref at);
                if (i == 0)
                {
                    EmitAppendTail(4);
                }
                else
                {
                    Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                }
            }

            return true;
        }

        private BeamSourceLocation EmitLiteralInvocation(Expr.Call call, Term[] args, BeamSourceLocation previous)
        {
            for (int i = args.Length - 1; i >= 0; --i)
            {
                owner.EmitConstant(args[i], i);
            }

            return EmitBranchCall(call, previous);
        }
    }
}
