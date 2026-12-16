using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProvenTupleContinuation(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || !function.HasProvenRecursiveTupleInput
                || function.IsRecursiveListMapper || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 1 || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                        }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } next
                }
                || !DistinctBindings(first, second, tail) || !MatchesVariables(
                    next.Arguments,
                    first,
                    tail,
                    second
                )
                || !entries.TryGetValue((next.Function, 3), out int entry))
                return false;

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitNestedTail(3, entry);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
