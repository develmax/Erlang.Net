using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private ProductResultPlan? ReadMergedProductResult(
            ActionShape request,
            ActionShape root,
            ProjectedExit exit,
            Expr body,
            Expr handler,
            Erlang.Pattern.Variable reason
        )
        {
            if (request is not { Alias: { } input, Members.Length: 0 }
                || root is not
                {
                    Alias: { } state, Members: [{ Shape: Erlang.Pattern.Variable context } original,
                    { Shape: Erlang.Pattern.Variable settings } options, var parent, var record, { Shape: Erlang.Pattern.Variable previous } last]
                }
                || parent.Index != exit.Column || ReadActionShape(parent.Shape) is not
                {
                    Alias: { } shared, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, var skip] } } pair,
                    { Shape: Erlang.Pattern.Variable current } source]
                } basis
                || !IsWildcard(skip) || !SameActionTag(basis, exit.Test)
                || ReadActionShape(record.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable key } lookup] } saved
                || body is not Expr.Case
                {
                    Value: Expr.Call call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: var args }],
                        Body: Expr.Sequence { Items: [Expr.Call release, Expr.Call complete] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal first, Erlang.Pattern.Literal second,
                             Erlang.Pattern.Variable version, Erlang.Pattern.Variable update]
                        }],
                        Body: Expr.Tuple
                        {
                            Items: [var a, var b, Expr.RecordUpdate secondUpdate,
                                Expr.List
                            {
                                Tail: null, Items: [var choice,
                                    Expr.Tuple { Items: [var c, var d, Expr.Variable message] }]
                            }]
                        }
                    }
                    ]
                } decision
                || !MatchesVariables(call.Arguments, [input, settings, previous, flag, key]) || !TryResolveOrdinaryCallTarget(call, out var module)
                || args.Count != 6 || args.Any(arg => arg is not Erlang.Pattern.Variable)
                || !MatchesVariables(release.Arguments, [state]) || !TryResolveOrdinaryCallTarget(release, out var releaseModule)
                || !TryResolveOrdinaryCallTarget(complete, out var completeModule)
                || complete.Arguments is not [Expr.Variable requestArg, _, _, _, _, _, Expr.RecordUpdate firstUpdate]
                || requestArg.Name != input.Name || !MatchesVariables(complete.Arguments.Skip(1).Take(5).ToArray(), args.Take(5).Cast<Erlang.Pattern.Variable>().ToArray())
                || !root.Matches(firstUpdate) || firstUpdate.Fields.Count != 1
                || !root.Matches(secondUpdate) || secondUpdate.Fields.Count != 2
                || secondUpdate.Fields.SingleOrDefault(field => field.Index == original.Index)?.Value is not Expr.RecordUpdate
                { Fields: [{ Value: Expr.Variable replacement } newField] } patched
                || !IsEventUpdate(patched, context) || replacement.Name != version.Name
                || !TryFoldSourceConstant(a, out var tag) || !TryFoldSourceConstant(b, out var target)
                || !TryFoldSourceConstant(choice, out var prefix) || !TryFoldSourceConstant(c, out var action)
                || !TryFoldSourceConstant(d, out var mode) || message.Name != input.Name
                || handler is not Expr.Call { Arguments: [Expr.Variable error, var locationValue, Expr.Variable retained] } recover
                || error.Name != reason.Name || retained.Name != state.Name
                || ReadCheckedEventConstant(locationValue) is not { } locationTag
                || !TryResolveOrdinaryCallTarget(recover, out var recoveryModule)
                || !DistinctBindings(
                    input,
                    state,
                    context,
                    settings,
                    previous,
                    shared,
                    flag,
                    current,
                    key,
                    reason
                )
                || !DistinctBindings([input, state, context, settings, previous, shared, flag, current, key, .. args.Cast<Erlang.Pattern.Variable>()])
                || !DistinctBindings(
                    input,
                    state,
                    context,
                    settings,
                    previous,
                    shared,
                    flag,
                    current,
                    key,
                    version,
                    update
                )
                || ReadMerge(firstUpdate, (Erlang.Pattern.Variable)args[^1]) is not { } merge
                || ReadMerge(secondUpdate, update) is not { } final)
            {
                return null;
            }

            return new(Emit, BadInput, BadOutput);

            Expr.Call? ReadMerge(Expr.RecordUpdate product, Erlang.Pattern.Variable arg) =>
                product.Fields.SingleOrDefault(field => field.Index == parent.Index)?.Value is Expr.RecordUpdate
                { Fields: [{ Value: Expr.Call { Module: MapModuleNames.Module, DynamicRemote: false, Function: MapModuleNames.Merge } combine } field] } edit
                && basis.Matches(edit) && field.Index == source.Index && MatchesVariables(combine.Arguments, [current, arg]) ? combine : null;

            void Emit(MergedEventLabels labels)
            {
                owner.EmitTuplePart(3, pair.Index, 4);
                owner.EmitTupleCheck(4, 2, labels.Miss);
                owner.EmitTuplePart(2, record.Index, 5);
                saved.Check(this, 5, labels.Miss);
                owner.EmitTuplePart(5, lookup.Index, 0);
                owner.EmitTuplePart(4, 0, 4);
                owner.EmitTuplePart(2, options.Index, 5);
                owner.EmitTuplePart(2, last.Index, 6);
                EmitFrameAllocation(7, 7);
                EmitFrameInitialization(0, 3);
                SaveOutgoingX(3, 3);
                SaveOutgoingX(2, 4);
                SaveOutgoingX(1, 5);
                owner.Op(TryEnter, YRegisterTag, 6);
                owner.Operand(LabelTag, labels.Caught);
                owner.EmitOrderedTailMoves([(3, 4), (2, 6), (4, 0), (0, 1), (1, 5)], []);
                var at = EmitBranchCall(call with
                {
                    Module = module
                }, location);
                SaveOutgoingX(0, 2);
                int large = labels.Large;
                // Both branches read the same saved field. Its carrier was
                // checked before the frame and survives the protected call.
                owner.EmitTupleArityDispatch(labels.BadOutput, [(4, labels.Alternate), (6, large)],
                    project: () => EmitStackProjection(3, source.Index, 1));
                Mark(large);
                ReloadOutgoingY(4, 0);
                at = EmitBranchCall(release with
                {
                    Module = releaseModule
                }, at);
                owner.EmitTuplePart(
                    2,
                    5,
                    1,
                    YRegisterTag
                );
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1]);
                at = EmitBranchCall(merge, at);
                EmitOwnedRecordHeap(root.Width + basis.Width + 2, 1);
                EmitStackRecordUpdateTo(
                    basis.Width,
                    3,
                    0,
                    true,
                    (source.Index, XRegisterTag, 0, MapTypeBits)
                );
                EmitStackRecordUpdateTo(
                    root.Width,
                    4,
                    6,
                    true,
                    (parent.Index, XRegisterTag, 0, TupleTypeBits)
                );
                for (int index = 0; index < 5; index++)
                {
                    owner.EmitTuplePart(
                        2,
                        index,
                        index + 1,
                        YRegisterTag
                    );
                }

                ReloadOutgoingY(5, 0);
                owner.EmitSlotKills([2, 3, 5]);
                at = EmitBranchCall(complete with
                {
                    Module = completeModule
                }, at);
                owner.Op(Jump, LabelTag, labels.Join);
                Mark(labels.Alternate);
                owner.EmitTuplePart(0, 0, 0);
                EmitStackProjection(2, 2, 0);
                Test(first.Value);
                owner.EmitTuplePart(
                    2,
                    1,
                    0,
                    YRegisterTag
                );
                Test(second.Value);
                owner.EmitTuplePart(
                    2,
                    3,
                    1,
                    YRegisterTag
                );
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1, 2]);
                at = EmitBranchCall(final, at);
                EmitOwnedRecordHeap(basis.Width + 1, 1);
                EmitStackRecordUpdateTo(
                    basis.Width,
                    3,
                    0,
                    true,
                    (source.Index, XRegisterTag, 0, MapTypeBits)
                );
                owner.EmitTuplePart(
                    4,
                    original.Index,
                    1,
                    YRegisterTag
                );
                EmitDetailRecordTest(
                    1,
                    patched.Arity,
                    Term.A(patched.Name),
                    labels.BadInput
                );
                EmitOwnedRecordHeap(patched.Arity + root.Width + 15, 2);
                EmitOwnedRecordUpdate(
                    patched.Arity,
                    XRegisterTag,
                    1,
                    1,
                    [(newField.Index, YRegisterTag, 0, null)]
                );
                EmitStackRecordUpdateTo(
                    root.Width,
                    4,
                    0,
                    false,
                    (original.Index, XRegisterTag, 1, TupleTypeBits),
                    (parent.Index, XRegisterTag, 0, TupleTypeBits)
                );
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(action);
                owner.LiteralOperand(mode);
                owner.Operand(YRegisterTag, 5);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.LiteralOperand(prefix), 1, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(target);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                Mark(labels.Join);
                owner.Op(TryEnd, YRegisterTag, 6);
                owner.EmitFrameReturn(7);
                Mark(labels.Caught);
                EmitCaughtClass(6, labels.Category, labels.Propagate);
                labels.Failure.Check(this, 1, labels.Propagate);
                ReloadOutgoingY(4, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitConstant(locationTag, 1);
                EmitPreparedFrameTail(new EntryCall(
                    recover,
                    recoveryModule,
                    [],
                    []
                ), at, 7);
                EmitPropagatedCatch(labels.Propagate);

                void Test(Term constant)
                {
                    owner.Op(ExactEqualTest, LabelTag, labels.BadOutput);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(constant);
                }
            }

            void BadInput()
            {
                owner.EmitLine(new(patched.FailureSourceFile ?? location.File, patched.FailureSourceLine));
                owner.Op(BadRecord, XRegisterTag, 1);
            }

            void BadOutput()
            {
                if (CaseSourceLocation(decision) is { } line)
                {
                    owner.EmitLine(line);
                }

                owner.Op(CaseEnd, YRegisterTag, 2);
            }
        }
    }
}
