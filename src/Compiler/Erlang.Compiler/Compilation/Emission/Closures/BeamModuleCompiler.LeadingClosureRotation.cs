using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Forwarding a prefix after a newly created closure is a parallel
        // copy. Preserve the prefix from X2 onward before make_fun3, then
        // rotate the first three registers with the normal cycle resolver.
        private bool TryEmitLeadingClosureRotation(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || parentFunction is null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || recursiveClosure is { GuardFailure: not null }
                || function.Clauses is not [{ Guard: null } row]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var arguments = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(arguments))
            {
                return false;
            }

            Atom? wrap = null;
            Expr body = row.Body;
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call producer },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom marker }, Expr.Variable result] }
                    ]
                } && value.Name == result.Name && DistinctBindings([.. arguments, value]))
            {
                wrap = marker;
                body = producer;
            }

            if (body is not Expr.Call { Arguments: [var operand, _, _, ..] } call
                || call.Arguments.Count >= FirstReservedXRegister || call.Arguments.Count > BeamWire.MaximumArity
                || !TryResolveOrdinaryCallTarget(call, out var module) || module == ErlangModuleNames.Module)
            {
                return false;
            }

            int forwarded = call.Arguments.Count - 1;
            if (forwarded > arguments.Length || forwarded > 2 && forwarded != arguments.Length || !MatchesVariables(call.Arguments.Skip(1).ToArray(), arguments[..forwarded]))
            {
                return false;
            }

            int captures;
            Action make;
            if (operand is Expr.Fun { Clauses.Count: > 0 } fun && recursiveClosure?.SelfName is null
                && !arguments.Any(p => p.Name == fun.SelfName))
            {
                var registers = arguments.Select((parameter, register) => (parameter.Name, register))
                    .ToDictionary(pair => pair.Name, pair => pair.register, StringComparer.Ordinal);
                var bindings = registers.ToDictionary(pair => pair.Key, _ => (Term)Nil.Value, StringComparer.Ordinal);
                captures = ClosureCaptures.Capture(fun, bindings).Count;
                if (captures + fun.Clauses[0].Patterns.Count > BeamWire.MaximumArity)
                {
                    return false;
                }

                for (int i = 3; i < forwarded; i++)
                {
                    registers[arguments[i].Name] = i + 1;
                }

                make = () => EmitGeneralClosure(
                    fun,
                    heapChecked: true,
                    destination: 2,
                    captureRegisters: registers
                );
            }
            else if (operand is Expr.Variable reference && recursiveClosure is { SelfName: { } self, RequiresSelfValue: true } recursive
                && self == reference.Name && arguments.All(p => p.Name != self) && recursive.CaptureCount == arguments.Length && forwarded == arguments.Length)
            {
                // Nullary recursive functions receive their environment as
                // the entire register prefix. Reuse the existing FunT entry.
                captures = recursive.CaptureCount;
                make = () =>
                {
                    owner.Op(MakeFun, BeamWire.UnsignedTag, recursiveClosureIndex);
                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, captures);
                    for (int register = 0; register < captures; register++)
                    {
                        owner.Operand(XRegisterTag, register >= 3 ? register + 1 : register);
                    }
                };
            }
            else
            {
                return false;
            }

            if (wrap is null)
            {
                owner.EmitClosureAllocation(captures, function.Arity, 1);
            }
            else
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                owner.EmitClosureHeap(captures, function.Arity, 1);
            }

            // For a longer prefix the shift overwrites later captures.
            // Remap them before creating the closure.
            for (int i = forwarded - 1; i >= 2; i--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    XRegisterTag,
                    i + 1
                );
            }
            make();
            owner.EmitOrderedTailMoves([(0, 2), (1, 0), (2, 1)], []);
            var target = call with { Module = module };
            if (wrap is null)
            {
                EmitRegisterTailTarget(target, call.Arguments.Count);
            }
            else
            {
                EmitBranchCall(target, location);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(wrap, 0);
                owner.EmitFrameReturn(0);
            }

            return true;
        }
    }
}
