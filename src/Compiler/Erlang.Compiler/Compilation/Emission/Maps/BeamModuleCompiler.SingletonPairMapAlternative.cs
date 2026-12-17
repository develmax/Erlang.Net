using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSingletonPairMapAlternative(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable context],
                        Body: Expr.Case
                        {
                            Value: Expr.Call choice,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom accepted },
                                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }]
                                }],
                                Body: Expr.Call direct
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom rejected },
                                            Erlang.Pattern.Literal { Value: Atom cause }]
                                }],
                                Body: Expr.Call { Arguments: [var option, Expr.Map { Base: null } map] } other
                            }]
                        }
                    }]
                || !DistinctBindings(
                    item,
                    context,
                    first,
                    second
                ) || !MatchesVariables(choice.Arguments, item)
                || !MatchesVariables(
                    direct.Arguments,
                    first,
                    second,
                    context
                ) || !BindActionCall(ref direct)
                || !TryFoldSourceConstant(option, out var literal) || !BindActionCall(ref other)
                || ReadSingletonPairChoice(choice) is not { Width: 2 } exits
                || !accepted.Equals(exits.Accepted) || !rejected.Equals(exits.Rejected)
                || !(cause.Equals(exits.Empty) || cause.Equals(exits.Many)))
            {
                return false;
            }

            var parameters = new Dictionary<string, (int Tag, int Register)>(StringComparer.Ordinal)
            {
                [item.Name] = (YRegisterTag, 0),
                [context.Name] = (YRegisterTag, 1)
            };
            if (PlanConstructedMap(
                map,
                2,
                parameters,
                new(StringComparer.Ordinal),
                1,
                allowSiblings: true
            ) is not { } plan)
            {
                return false;
            }

            int alternative = Label();
            int unhandled = Label();
            EmitBranchFrame(2, 0);
            var at = EmitBranchCall(choice, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, accepted.Name, alternative);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(2, 1, 1);
            ReloadOutgoingY(0, 2);
            EmitPreparedFrameTail(new EntryCall(
                direct,
                direct.Module,
                [],
                []
            ), at, 2);
            Mark(alternative);
            // All other exits carry the rejected tag but only one of
            // them matches the selected cause. Retain X0 until then.
            owner.EmitAtomTest(
                2,
                cause.Name,
                unhandled,
                AtomTypeBits
            );
            EmitOwnedRecordHeap(plan.Words, 0);
            plan.Emit();
            owner.EmitConstant(literal, 0);
            EmitPreparedFrameTail(new EntryCall(
                other,
                other.Module,
                [],
                []
            ), at, 2);
            EmitBooleanCaseFailure(unhandled, at);

            return true;
        }
    }
}
