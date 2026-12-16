using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPackedListPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity < 2
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var fields,
                        Body: Expr.Tuple
                        {
                            Items: [var tag, Expr.Call
                            {
                                Arguments: [
                        var left, var right, Expr.List { Tail: null } arguments]
                            } call]
                        }
                    }]
                || !IndependentVariables(fields) || !MatchesVariables(arguments.Items, fields.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryFoldSourceConstant(tag, out var header) || !BindActionCall(ref call)
                || !TryFoldSourceConstant(left, out var first) || !TryFoldSourceConstant(right, out var second))
            {
                return false;
            }

            EmitFrameAllocation(fields.Count, 0, 2 * fields.Count);
            for (int index = fields.Count - 1; index >= 0; index--)
            {
                EmitFormatCons(
                    XRegisterTag,
                    index,
                    index + 1 == fields.Count ? null : XRegisterTag,
                    index + 1,
                    index == 0 ? 2 : index
                );
            }

            owner.EmitConstant(second, 1);
            owner.EmitConstant(first, 0);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(header, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private Action? ReadConditionalPublication(
            Expr.Case branch,
            Erlang.Pattern.Variable bundle,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right
        )
        {
            if (branch is not
                {
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.Get, DynamicRemote: false,
                        Arguments: [Expr.Literal key]
                    } get, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable head, Value: Expr.Call { Arguments: [] } start },
                    Expr.Match { Pattern: Erlang.Pattern.Variable rest, Value: Expr.Call { Arguments: [] } next },
                    Expr.Call { Arguments: [var first, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }] } insert,
                    Expr.Call { Arguments: [var second, Expr.Tuple { Items: [var a, var b, Expr.Variable source] }] } publish]
                        }
                    },
                    { Guard: null, Patterns: [var ignored], Body: var skipped }]
                }
                || !owner.ResolvesErlangBif(get) || !DistinctBindings(
                    bundle,
                    left,
                    right,
                    head,
                    rest
                )
                || item.Name != head.Name || tail.Name != rest.Name || source.Name != bundle.Name
                || !IsEffectWildcard(ignored) || !TryFoldSourceConstant(skipped, out _)
                || !BindActionCall(ref start) || !BindActionCall(ref next) || !BindActionCall(ref insert) || !BindActionCall(ref publish)
                || !TryFoldSourceConstant(first, out var before) || !TryFoldSourceConstant(second, out var after)
                || !TryFoldSourceConstant(a, out var tag) || !TryFoldSourceConstant(b, out var role))
            {
                return null;
            }

            return () =>
            {
                int resume = Label();
                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, get.Function, 1));
                owner.LiteralOperand(key.Value);
                owner.Operand(XRegisterTag, 0);
                EmitColumnComparison(0, missing.Value, resume);
                var at = EmitBranchCall(start, location);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(next, at);
                EmitOwnedRecordHeap(2, 1);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0,
                    1
                );
                EmitFrameInitialization(0, 1);
                owner.EmitConstant(before, 0);
                at = EmitBranchCall(insert, at);
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(role);
                owner.Operand(YRegisterTag, 3);
                EmitFrameInitialization(3, 4);
                owner.EmitConstant(after, 0);
                EmitBranchCall(publish, at);
                Mark(resume);
            };
        }

        private bool TryEmitPublishedPairSetup(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Case publication, Expr.Case
                            {
                                Value: Expr.Call invoke, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal accept], Body: Expr.Sequence
                                    {
                                        Items: [
                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable captured]
                                            },
                                            Value: Expr.Call { Arguments: [Expr.Call self, var property] } read
                                        } match,
                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                            {
                                                Arguments: [var a, var b,
                                Expr.List { Tail: null, Items: [Expr.Variable operand, Expr.Call me] }]
                                            } run
                                        },
                            Expr.Tuple { Items: [var yes, Expr.RecordConstruction { Wildcard: null } built] }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable reason],
                                    Body: Expr.Tuple { Items: [var no, Expr.Variable rejected] }
                                }]
                            }]
                        }
                    }]
                || !TryReadPatternAlias(alias, out var bundle, out var pair)
                || pair is not Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }
                || !DistinctBindings(
                    bundle,
                    first,
                    second,
                    captured,
                    result
                ) || !DistinctBindings(
                    bundle,
                    first,
                    second,
                    reason
                )
                || ReadConditionalPublication(
                    publication,
                    bundle,
                    first,
                    second
                ) is not { } publish
                || !MatchesVariables(invoke.Arguments, first, second) || !BindActionCall(ref invoke)
                || !IsReceiverSelf(self) || !IsReceiverSelf(me) || !TryFoldSourceConstant(property, out var query)
                || !BindActionCall(ref run) || operand.Name != captured.Name || rejected.Name != reason.Name
                || !TryFoldSourceConstant(a, out var left) || !TryFoldSourceConstant(b, out var right)
                || !TryFoldSourceConstant(yes, out var success) || !TryFoldSourceConstant(no, out var decline)
                || RecordExpressions.Create(built).Items is not [Expr.Literal header, Expr.Variable worker, Expr.Variable back, Expr.Variable front]
                || worker.Name != result.Name || back.Name != second.Name || front.Name != first.Name)
            {
                return false;
            }

            if (read is { Function: AutoImportNames.ProcessInfo, DynamicRemote: false } && owner.ResolvesErlangBif(read))
            {
                read = read with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindActionCall(ref read))
            {
                return false;
            }

            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            publish();
            int denied = Label();
            int invalid = Label();
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(invoke, owner.lastEmittedLine);
            EmitColumnComparison(0, accept.Value, denied);
            EmitReceiverSelf(0);
            owner.EmitConstant(query, 1);
            at = EmitBranchCall(read, at);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                tag,
                2
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitReceiverSelf(1);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                1
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                2
            );
            owner.EmitConstant(right, 1);
            owner.EmitConstant(left, 0);
            EmitBranchCall(run, at);
            EmitOwnedRecordHeap(8, 1);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(header.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            EmitMatchedPair(success, 0);
            owner.EmitFrameReturn(4);
            Mark(denied);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(decline, 0);
            owner.EmitFrameReturn(4);
            EmitBinaryDetailBadMatch(invalid, match, read);

            return true;
        }
    }
}
