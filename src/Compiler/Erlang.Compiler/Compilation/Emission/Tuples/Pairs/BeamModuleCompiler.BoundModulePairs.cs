using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundModulePair(
            EntryCall[] Load,
            Expr.Call Tail,
            Atom Method,
            Expr.Match? Check,
            Expr.Case? Choice,
            Atom? Mode,
            EntryCall? Direct,
            Expr.Match? Transform,
            Expr.Call? Apply,
            Atom? Unary,
            Atom? Accepted
        );

        private BoundModulePair? ReadBoundModulePair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Body: var body }]
                || !DistinctBindings(first, second))
            {
                return null;
            }

            if (body is Expr.Case
                {
                    Value: var selector,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom mode }, Erlang.Pattern.Variable option]
                        }], Body: Expr.Call direct
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Variable module, Erlang.Pattern.Variable other]
                        }], Body: Expr.Call dynamicTail
                    }]
                } choice && DistinctBindings(first, second, option) && DistinctBindings(
                    first,
                    second,
                    module,
                    other
                )
                && ReadProjectionChain(selector, second.Name) is { } select
                && MatchesVariables(direct.Arguments, first, option) && TryResolveOrdinaryCallTarget(direct, out var target)
                && ReadPairMethod(
                    dynamicTail,
                    module,
                    first,
                    other
                ) is { } method)
            {
                return new(
                    select,
                    dynamicTail,
                    method,
                    null,
                    choice,
                    mode,
                    new EntryCall(
                        direct,
                        target,
                        [],
                        []
                    ),
                    null,
                    null,
                    null,
                    null
                );
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable payload]
                        }, Value: var input
                    } check, .., Expr.Call tail]
                } sequence
                || !DistinctBindings(
                    first,
                    second,
                    receiver,
                    payload
                )
                || ReadProjectionChain(input, second.Name) is not { } load)
            {
                return null;
            }

            var middle = sequence.Items.Skip(1).SkipLast(1).ToArray();
            if (middle.Length == 0 && ReadPairMethod(
                tail,
                receiver,
                first,
                payload
            ) is { } member)
            {
                return new(
                    load,
                    tail,
                    member,
                    check,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                );
            }

            if (middle is not [Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable converted]
                    }, Value: Expr.Call apply
                } transform]
                || !DistinctBindings(
                    first,
                    second,
                    receiver,
                    payload,
                    converted
                )
                || ReadFixedApply(apply) is not (Expr.Variable source, Expr.Literal { Value: Atom unary }, var args)
                || source.Name != receiver.Name || !MatchesVariables(args, first)
                || ReadPairMethod(
                    tail,
                    receiver,
                    converted,
                    payload
                ) is not { } final)
            {
                return null;
            }

            return new(
                load,
                tail,
                final,
                check,
                null,
                null,
                null,
                transform,
                apply,
                unary,
                accepted
            );

            Atom? ReadPairMethod(
                Expr.Call call,
                Erlang.Pattern.Variable expected,
                Erlang.Pattern.Variable arg,
                Erlang.Pattern.Variable data
            ) =>
                ReadFixedApply(call) is (Expr.Variable field, Expr.Literal { Value: Atom name }, var arguments)
                && field.Name == expected.Name && MatchesVariables(arguments, arg, data) ? name : null;
        }

        private bool TryEmitBoundModulePairs(FunctionDefinition function)
        {
            if (ReadBoundModulePair(function) is not { } plan)
            {
                return false;
            }

            int alternate = plan.Direct is null ? 0 : Label();
            int rejected = plan.Transform is null ? 0 : Label();
            int bad = Label();
            int frame = plan.Transform is null ? 1 : 3;
            EmitFrameAllocation(2, frame);
            EmitFrameInitialization(0, frame - 1);
            SaveOutgoingX(0, frame - 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitProjectionChain(plan.Load);
            owner.EmitTupleCheck(0, 2, bad);

            if (plan.Transform is { } convert)
            {
                EmitRangeProjection(0, 0, 1);
                EmitRangeProjection(0, 1, 0);
                ReloadOutgoingY(1, 1);
                owner.EmitConstant(plan.Unary!, 2);
                ReloadOutgoingY(2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 2);
                at = EmitPreparedApply(
                    plan.Apply!,
                    1,
                    null,
                    at
                );
                owner.EmitRecordTest(
                    rejected,
                    XRegisterTag,
                    0,
                    plan.Accepted!,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                ReloadOutgoingY(0, 2);
                owner.EmitConstant(plan.Method, 3);
                ReloadOutgoingY(1, 1);
                EmitPreparedApply(
                    plan.Tail,
                    2,
                    2,
                    at
                );
                Mark(rejected);
                Reject(convert);
            }
            else
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                if (plan.Direct is { } fast)
                {
                    owner.EmitAtomTest(1, plan.Mode!.Name, alternate);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    EmitPreparedFrameTail(fast, at, 1);
                    Mark(alternate);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(plan.Method, 3);
                ReloadOutgoingY(0, 0);
                EmitPreparedApply(
                    plan.Tail,
                    2,
                    1,
                    at
                );
            }

            Mark(bad);
            if (plan.Check is { } match)
            {
                Reject(match);
            }
            else
            {
                EmitCaseEnd(CaseSourceLocation(plan.Choice!));
            }

            return true;

            void Reject(Expr.Match match)
            {
                if (match.SourceLine != 0)
                {
                    owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 0);
            }
        }
    }
}
