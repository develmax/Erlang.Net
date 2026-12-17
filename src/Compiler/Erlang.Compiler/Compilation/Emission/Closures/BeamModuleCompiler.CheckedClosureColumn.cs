using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasOptionalUnaryCallback(FunctionDefinition target, int index, Atom sentinel) =>
            HasClosedRelayedInputs(
                target,
                index,
                (caller, call, column) =>
                HasKnownArgumentBinding(
                    caller,
                    call,
                    column,
                    expr => expr is Expr.Literal atom && atom.Value.Equals(sentinel)
                        || expr is Expr.Fun callback && callback.Clauses.Count > 0
                            && callback.Clauses.All(clause => clause.Patterns.Count == 1)
                )
            );

        private bool TryEmitCheckedClosureColumn(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (recursiveClosure is { CaptureCount: 1, SelfName: null, EntryPatternFailure: true, GuardFailure: not null }
                && function.Clauses is [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] },
                            Erlang.Pattern.Variable capture],
                    Body: Expr.Call { Arguments: [Expr.Variable data, Expr.Variable environment, ..] } pass
                }
                ] && DistinctBindings(field, capture) && data.Name == field.Name && environment.Name == capture.Name
                && HasOrdinaryClosedTryTarget(pass) && ReadConstantArguments(pass.Arguments.Skip(2)) is { } constants)
            {
                int failure = Label();
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                for (int i = constants.Length - 1; i >= 0; i--)
                {
                    owner.EmitConstant(constants[i], i + 2);
                }
                EmitPreparedTail(pass, location);
                Mark(failure);
                EmitClosureFailureCall(1);

                return true;
            }

            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Literal { Value: Atom sentinel }],
                    Body: Expr.Variable unchanged
                },
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable argument, Erlang.Pattern.Variable closure],
                    Body: Expr.Apply { Function: Expr.Variable target, Arguments: [Expr.Variable actual] } apply
                }
            ] && !IsWildcard(item) && unchanged.Name == item.Name && DistinctBindings(argument, closure)
                && target.Name == closure.Name && argument.Name == actual.Name
                && IsDirectStateBif(guard, AutoImportNames.IsFunction, closure.Name)
                && HasOptionalUnaryCallback(function, 1, sentinel))
            {
                int invoke = Label();
                owner.EmitAtomTest(
                    1,
                    sentinel.Name,
                    invoke,
                    AtomTypeBits | FunTypeBits
                );
                owner.instructions.WriteByte(Return);
                Mark(invoke);
                EmitFrameAllocation(2, 0);
                var previous = location;
                owner.EmitArithmeticLine(apply.SourceLine, ref previous);
                owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
                owner.EmitFrameReturn(0);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, Erlang.Pattern.Variable ignored],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable tested, Clauses: [_, _, ..,
                        { Guard: { } type, Patterns: [Erlang.Pattern.Variable number], Body: Expr.Variable result }]
                    } choice
                }]
                || !DistinctBindings(original, number) || !IndependentVariables([original, number, ignored])
                || tested.Name != original.Name || number.Name != result.Name
                || !IsDirectStateBif(type, AutoImportNames.IsInteger, number.Name))
            {
                return false;
            }
            var keys = new HashSet<Atom>();
            foreach (var branch in choice.Clauses.SkipLast(1))
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }], Body: Expr.Literal identity
                    } || !atom.Equals(identity.Value) || !keys.Add(atom))
                {
                    return false;
                }
            }
            int accept = Label();
            int integer = Label();
            int reject = Label();
            owner.EmitMembershipSelect(0, integer, keys.OrderBy(k => k, MapKeyOrder).Select(k => ((Term)k, accept)));
            Mark(accept);
            owner.instructions.WriteByte(Return);
            Mark(integer);
            owner.Op(IsInteger, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(choice, reject, 0);

            return true;
        }
    }
}
