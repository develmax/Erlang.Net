using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedConsApplyRecursion(FunctionDefinition function, int functionInfo)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 1
                || function.Clauses is not [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Guard: { } guard,
                    Body: Expr.List { Items: [Expr.Variable element], Tail: Expr.Call first }
                },
                {
                    Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable module, Pattern.Variable argument] }],
                        Tail: Pattern.Variable rest
                    }],
                    Guard: { } moduleGuard,
                    Body: Expr.List { Items: [Expr.Call invocation], Tail: Expr.Call second }
                },
                { Guard: null, Patterns: [Pattern.List { Items.Count: 0, Tail: null }], Body: var empty }
                ]
                || !DistinctBindings(head, tail) || !DistinctBindings(module, argument, rest)
                || element.Name != head.Name || !RecursesOn(first, tail) || !RecursesOn(second, rest)
                || ReadForwardGuard(moduleGuard, ["", "", "", module.Name]) is not ForwardGuard.Test { Opcode: IsAtom } checkedModule
                || ReadFixedApply(invocation) is not
                {
                    Module: Expr.Variable target,
                    Function: Expr.Literal { Value: Atom member },
                    Arguments: [Expr.Variable value]
                }
                || target.Name != module.Name || value.Name != argument.Name
                || !AttributeLiteral.TryNormalizeConstant(empty, out Term constant) || constant is not Nil
                || !entries.TryGetValue((function.Name, 1), out int self))
            {
                return false;
            }

            ForwardGuard? headGuard = guard is Expr.GuardAlternatives { Items: [var left, var right] }
                && ReadForwardGuard(left, ["", head.Name]) is ForwardGuard.Test leftTest
                && ReadForwardGuard(right, ["", head.Name]) is ForwardGuard.Test rightTest
                ? new ForwardGuard.Disjunction(leftTest, rightTest)
                : ReadForwardGuard(guard, ["", head.Name]);
            if (headGuard is not (ForwardGuard.Test { Tag: null }
                or ForwardGuard.Disjunction { Left: ForwardGuard.Test { Tag: null }, Right: ForwardGuard.Test { Tag: null } }))
            {
                return false;
            }

            int nil = Label();
            int convert = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitForwardGuard(headGuard, convert);
            EmitFrameAllocation(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 2);
            EmitTailMapping(first, location);

            Mark(convert);
            owner.Op(IsTuple, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 0, 3);
            EmitForwardGuard(checkedModule, functionInfo);
            EmitFrameAllocation(4, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitConstant(member, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(invocation, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitTailMapping(second, CallLocation(invocation, location));

            Mark(nil);
            owner.Op(IsNil, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool RecursesOn(Expr.Call call, Pattern.Variable value) =>
                call.Module is null && !call.DynamicRemote && call.Function == function.Name
                && call.Arguments is [Expr.Variable input] && input.Name == value.Name;

            void EmitTailMapping(Expr.Call call, BeamSourceLocation previous)
            {
                owner.EmitCallLine(call, previous);
                owner.Op(LocalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, self);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Op(PutList, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Deallocate, BeamWire.UnsignedTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
