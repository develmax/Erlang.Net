using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosedSeedTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable original],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 2 }, ..] } closure,
                                var seed, Expr.Variable source]
                        } apply
                    }]
                || IsWildcard(original) || original.Name != source.Name || !TryFoldSourceConstant(seed, out var initial)
                || initial is not MapTerm || !BindActionCall(ref apply) || !HasNoLiveCaptures(closure, [original]))
            {
                return false;
            }

            // The closure is independent of the forwarded input. Its
            // temporary register can become the literal accumulator slot.
            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(closure, heapChecked: true, destination: 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(initial, 1);
            EmitRegisterTailTarget(apply, 3);

            return true;
        }

        private bool TryEmitKeyMapActions(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || owner.OnLoadFunction is not null
                || recursiveClosure is not (null or { SelfName: null, GuardFailure: null, CaptureCount: 0 })
                || owner.receiveScratchRegisters is not null || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] },
                            Erlang.Pattern.Variable basis],
                    Body: Expr.Map
                    {
                        Base: Expr.Variable table,
                        Fields: [{ Exact: false, Key: Expr.Variable field, Value: Expr.Variable payload }]
                    } pair
                },
                {
                    Guard: var check,
                    Patterns: [Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable state],
                    Body: Expr.Call { Arguments: [Expr.Call projection, Expr.Variable saved] } action
                },
                {
                    Guard: Expr.Call atom,
                    Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable target],
                    Body: Expr.Map
                    {
                        Base: Expr.Variable input,
                        Fields: [{ Exact: false, Key: Expr.Variable id, Value: var constant }]
                    } shorthand
                },
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable last], Body: Expr.Variable current
                } fallback]
                || !DistinctBindings(key, value, basis) || table.Name != basis.Name || field.Name != key.Name
                || payload.Name != value.Name || !DistinctBindings(tuple, state) || saved.Name != state.Name
                || !IsTupleKeySize(check, tuple.Name) || !IsFirstTupleKey(projection, tuple.Name) || !BindActionCall(ref action)
                || !DistinctBindings(item, target) || !IsTypeCheck(atom, AutoImportNames.IsAtom, item.Name)
                || input.Name != target.Name || id.Name != item.Name || !TryFoldSourceConstant(constant, out var marker)
                || !(IsEffectWildcard(ignored) || HasUnconditionalParameters(fallback)) || IsWildcard(last) || current.Name != last.Name)
            {
                return false;
            }

            int next = Label();
            EmitProjectionTest(IsTuple, 0, next);
            owner.Op(TestArity, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitAssociation(pair, null);
            Mark(next);
            int symbol = Label();
            EmitTupleKeySize(0, 2, symbol);
            owner.EmitCallLine(projection, location);
            EmitFirstTupleKey(0, 0, 0);
            EmitRegisterTailTarget(action, 2, CallLocation(projection, location));
            Mark(symbol);
            int skip = Label();
            EmitProjectionTest(IsAtom, 0, skip);
            EmitAssociation(shorthand, marker);
            Mark(skip);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitAssociation(Expr.Map map, Term? literal)
            {
                // An ordinary callback can be invoked with any state,
                // even if one call path has a map as its initial value.
                int bad = Label();
                EmitProjectionTest(IsMap, 1, bad);
                if (literal is null)
                {
                    owner.EmitTuplePart(0, 0, 2);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitMapInstruction(
                        false,
                        0,
                        1,
                        3,
                        1
                    );
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    EmitMapInstruction(
                        false,
                        0,
                        1,
                        2,
                        1
                    );
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(literal);
                }

                owner.instructions.WriteByte(Return);
                Mark(bad);
                EmitIndexedBadMap(
                    1,
                    null,
                    map.FailureSourceLine > 0
                    ? new BeamSourceLocation(map.FailureSourceFile ?? location.File, map.FailureSourceLine) : location
                );
            }
        }
    }
}
