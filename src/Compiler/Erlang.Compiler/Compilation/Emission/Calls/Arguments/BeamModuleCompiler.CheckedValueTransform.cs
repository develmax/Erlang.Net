using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Expr.Call Call, Term Key)? ReadCallEquality(Expr expression) => expression switch
        {
            Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Literal key, Right: Expr.Call call } => (call, key.Value),
            Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Call call, Right: Expr.Literal key } => (call, key.Value),
            _ => null
        };

        private bool TryEmitCheckedValueTransform(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary { Operator: ErlangOperators.OrElse, Left: var condition, Right: var first },
                        Expr.Binary { Operator: ErlangOperators.OrElse, Left: Expr.Call validate, Right: var second },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected,
                            Value: Expr.Case
                            {
                                Value: Expr.Call test,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal target],
                                    Body: Expr.Call
                                    {
                                        Arguments: [
                                            Expr.Call
                                        {
                                            DynamicRemote: false, Function: AutoImportNames.Hd or AutoImportNames.Tl,
                                            Arguments: [Expr.Call split]
                                        } project
                                        ]
                                    } join
                                },
                                { Guard: null, Patterns: [var ignored], Body: Expr.Variable same }
                                ]
                            }
                        },
                        Expr.Case
                        {
                            Value: Expr.Call combine,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal rejected], Body: var third },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Call finish }
                            ]
                        }
                    ]
                    }
                }
            ]
                || !DistinctBindings(
                    input,
                    context,
                    selected,
                    result
                ) || !IsEffectWildcard(ignored)
                || ReadCallEquality(condition) is not { } proof || !MatchesVariables(proof.Call.Arguments, context)
                || !MatchesVariables(validate.Arguments, context) || !MatchesVariables(test.Arguments, input)
                || !MatchesVariables(split.Arguments, input) || !owner.ResolvesErlangBif(project) || same.Name != input.Name
                || !MatchesVariables(combine.Arguments, selected, context) || !MatchesVariables(finish.Arguments, context, result)
                || !TryResolveOrdinaryCallTarget(proof.Call, out var checkModule) || !TryResolveOrdinaryCallTarget(validate, out var predicate)
                || !TryResolveOrdinaryCallTarget(test, out var selector) || !TryResolveOrdinaryCallTarget(split, out var from)
                || !TryResolveOrdinaryCallTarget(join, out var rebuilt) || !TryResolveOrdinaryCallTarget(combine, out var combineModule)
                || !TryResolveOrdinaryCallTarget(finish, out var final)
                || ReadLiteralRejection(first) is not { } mismatch || ReadLiteralRejection(second) is not { } negative
                || ReadLiteralRejection(third) is not { } failed)
            {
                return false;
            }

            int proceed = Label();
            int direct = Label();
            int merge = Label();
            int accept = Label();
            int refused = Label();
            int malformed = Label();
            int invalid = Label();
            EmitBranchFrame(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(proof.Call with { Module = checkModule }, location);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(proof.Key);
            ReloadOutgoingY(0, 0);
            var checkedAt = EmitBranchCall(validate with { Module = predicate }, at);
            EmitAtomMatrixSelection(0, malformed, [
                (Term.A(ErlangBooleanAtoms.False), refused), (Term.A(ErlangBooleanAtoms.True), proceed)
            ]);

            Mark(proceed);
            ReloadOutgoingY(1, 0);
            var decision = EmitBranchCall(test with { Module = selector }, checkedAt);
            owner.Op(ExactEqualTest, LabelTag, direct);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(target.Value);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            var conversion = EmitBranchCall(split with { Module = from }, decision);
            owner.EmitCallLine(project, conversion);
            EmitUnaryGuardInstruction(project.Function, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(join with { Module = rebuilt }, CallLocation(project, conversion));
            JumpTo(merge);

            Mark(direct);
            ReloadOutgoingY(1, 0);
            Mark(merge);
            ReloadOutgoingY(0, 1);
            var combined = EmitBranchCall(combine with { Module = combineModule }, decision);
            owner.Op(ExactEqualTest, LabelTag, accept);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(rejected.Value);
            EmitLiteralRejection(failed, combined, 2);

            Mark(accept);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                final,
                [],
                []
            ), combined, 2);

            Mark(refused);
            EmitLiteralRejection(negative, checkedAt, 2);
            Mark(malformed);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(Term.A(ErlangErrorReasons.BadArgument), 0);
            owner.EmitLine(checkedAt);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 2);
            Mark(invalid);
            EmitLiteralRejection(mismatch, at, 2);

            return true;
        }
    }
}
