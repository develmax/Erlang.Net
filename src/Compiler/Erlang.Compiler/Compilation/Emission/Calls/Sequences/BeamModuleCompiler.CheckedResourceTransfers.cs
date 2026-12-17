using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Both input shapes keep source and destination alive until an
        // optional final transfer. A read can lose its badmatch only when
        // every finite local return proves exactly the requested pair.
        private bool TryEmitConditionalPairTransfer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable dest, .., Erlang.Pattern.Variable flags],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var value] },
                            Value: Expr.Call initial
                        } check, ..,
                            Expr.Case
                        {
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: ListModuleNames.Module,
                                Function: ListModuleNames.Member, Arguments: [var key, Expr.Variable list]
                            } member,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                Erlang.Pattern.Literal { Value: Atom valid }, Erlang.Pattern.Variable field]
                                        },
                                        Value: Expr.Call read
                                    } verify, Expr.Call transfer]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                Body: var terminal
                            }]
                        }]
                    } body
                } row]
                || !HasUnconditionalParameters(row) || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), field])
                || !TryResolveOrdinaryCallTarget(initial, out var target)
                || list.Name != flags.Name || !TryFoldSourceConstant(key, out var sought)
                || !MatchesVariables(read.Arguments, source) || !TryResolveOrdinaryCallTarget(read, out var reader)
                || !MatchesVariables(transfer.Arguments, dest, field) || !TryResolveOrdinaryCallTarget(transfer, out var writer)
                || !TryFoldSourceConstant(terminal, out var result))
            {
                return false;
            }

            int width = function.Arity;
            Expr.Call? transform = null;
            Expr.Call? publish = null;
            if (width == 4 && row.Patterns[2] is Erlang.Pattern.Variable option && value is Erlang.Pattern.Variable payload
                && body.Items is [_, Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call project }, Expr.Call save, _]
                && DistinctBindings(
                    source,
                    dest,
                    option,
                    flags,
                    payload,
                    converted,
                    field
                )
                && MatchesVariables(initial.Arguments, source) && ProvesPairTags(initial, tag, tag)
                && MatchesVariables(project.Arguments, payload, option) && TryResolveOrdinaryCallTarget(project, out var projector)
                && MatchesVariables(save.Arguments, dest, converted) && TryResolveOrdinaryCallTarget(save, out var sink))
            {
                transform = project with { Module = projector };
                publish = save with { Module = sink };
            }
            else if (width != 3 || body.Items.Count != 2 || !IsEffectWildcard(value) || !MatchesVariables(initial.Arguments, source, dest))
            {
                return false;
            }

            int skip = Label();
            int bad = Label();
            int failed = transform is null ? Label() : 0;
            EmitBranchFrame(width, 0);
            var first = EmitBranchCall(initial with { Module = target }, location);
            var at = first;
            if (transform is null)
            {
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
            }
            else
            {
                owner.EmitTuplePart(0, 1, 0);
                ReloadOutgoingY(1, 1);
                EmitFrameInitialization(1, 2);
                at = EmitBranchCall(transform, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(width - 2, 0);
                at = EmitBranchCall(publish!, at);
            }

            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(sought, 0);
            at = EmitBranchCall(member, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skip);
            ReloadOutgoingY(width - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                width - 2,
                YRegisterTag,
                width - 1
            );
            EmitRangeTrim(width - 1, 1);
            at = EmitBranchCall(read with { Module = reader }, at);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                valid,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                transfer,
                writer,
                [],
                []
            ), at, 1);

            Mark(skip);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(width);
            EmitTaggedCallMatchFailure(
                verify,
                bad,
                at,
                CallLocation(transfer, at),
                forceLine: true
            );
            if (transform is null)
            {
                EmitTaggedCallMatchFailure(
                    check,
                    failed,
                    first,
                    at,
                    forceLine: true
                );
            }

            return true;
        }

        private bool TryEmitRetainedPairTransfer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable config, Value: Expr.Call { Arguments.Count: 0 } fetch },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable bound] },
                            Value: Expr.Call { Arguments: [Expr.Variable input, var option] } open
                        } check,
                            Expr.Call { Arguments: [Expr.Variable key, Expr.Call { Arguments: [Expr.Variable data, ..] } project] } send,
                            Expr.Call done]
                    }
                }]
                || !DistinctBindings(
                    first,
                    second,
                    config,
                    bound
                ) || input.Name != first.Name || key.Name != bound.Name
                || data.Name != second.Name || !MatchesVariables(done.Arguments, bound) || !TryFoldSourceConstant(option, out var literal)
                || project.Arguments.Count < 2 || project.Arguments.Skip(1).Any(arg => arg is not Expr.Variable value || value.Name != config.Name)
                || !TryResolveOrdinaryCallTarget(fetch, out var provider) || !TryResolveOrdinaryCallTarget(open, out var query)
                || !TryResolveOrdinaryCallTarget(project, out var converter) || !TryResolveOrdinaryCallTarget(send, out var target)
                || !TryResolveOrdinaryCallTarget(done, out var cleanup))
            {
                return false;
            }

            int failure = Label();
            EmitBranchFrame(2, 1);
            var at = EmitBranchCall(fetch with { Module = provider }, location);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(literal, 1);
            var pair = EmitBranchCall(open with { Module = query }, at);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                2
            );
            for (int i = project.Arguments.Count - 1; i > 0; i--)
            {
                ReloadOutgoingY(2, i);
            }

            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 3);
            at = EmitBranchCall(project with { Module = converter }, pair);
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitRangeTrim(2, 1);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(send with { Module = target }, at);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                done,
                cleanup,
                [],
                []
            ), at, 1);
            EmitTaggedCallMatchFailure(
                check,
                failure,
                pair,
                at,
                forceLine: true
            );

            return true;
        }
    }
}
