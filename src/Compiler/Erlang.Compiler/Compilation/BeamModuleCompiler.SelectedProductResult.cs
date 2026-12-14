using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private ProductResultPlan? ReadSelectedProductResult(
            ActionShape request,
            ActionShape root,
            Expr body,
            Expr handler,
            Erlang.Pattern.Variable reason
        )
        {
            if (request is not { Alias: { } input, Members: [{ Shape: Erlang.Pattern.Variable source } attribute] }
                || root is not { Alias: { } original, Members: [{ Shape: Erlang.Pattern.Variable child } member] }
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: var shape, Value: Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call prepare } } match,
                    Expr.Case
                    {
                        Value: Expr.Call selector,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom test }],
                            Body: Expr.Tuple
                            {
                                Items: [var first, var path, Expr.Variable key,
                                    Expr.List { Tail: null, Items: [var prefix, Expr.Tuple { Items: [var a, var b, Expr.Variable forwarded] }] }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable lhs, Erlang.Pattern.Variable rhs,
                                        Erlang.Pattern.Variable rest]
                                    }, Value: Expr.Call consume
                                },
                                    Expr.Tuple
                                {
                                    Items: [var next, var target, Expr.Variable last,
                                        Expr.List
                                    {
                                        Tail: null, Items: [Expr.Tuple
                                        {
                                            Items: [var c, var d, Expr.Tuple
                                            { Items: [var e, Expr.Variable right, Expr.Variable left] }]
                                        }]
                                    }]
                                }
                                ]
                            }
                        }
                        ]
                    }
                ]
                }
                || ReadActionShape(shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable field } column] } product
                || !MatchesVariables(prepare.Arguments, [original, input]) || !TryResolveOrdinaryCallTarget(prepare, out var module)
                || !MatchesVariables(selector.Arguments, [field, input]) || DirectiveTarget(selector) is not { } choice
                || !MatchesVariables(consume.Arguments, [input, saved]) || DirectiveTarget(consume) is not { } build
                || !HasFixedTupleResult(build, 3)
                || choice.Clauses is not [{ Body: Expr.Case { Clauses: [var yes, var no] } }, var fail]
                || !Returns(yes, test) || !Returns(no, other) || !Returns(fail, other) || other.Equals(test)
                || !SameActionTag(root, product) || key.Name != saved.Name || forwarded.Name != input.Name
                || left.Name != lhs.Name || right.Name != rhs.Name || last.Name != rest.Name
                || !TryFoldSourceConstant(first, out var tag) || !TryFoldSourceConstant(path, out var initial)
                || !TryFoldSourceConstant(prefix, out var head) || !TryFoldSourceConstant(a, out var action)
                || !TryFoldSourceConstant(b, out var mode) || !TryFoldSourceConstant(next, out var result)
                || ReadCheckedEventConstant(target) is not { } resume
                || !TryFoldSourceConstant(c, out var kind) || !TryFoldSourceConstant(d, out var keyValue)
                || !TryFoldSourceConstant(e, out var marker)
                || handler is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate
                        { Fields: [{ Value: Expr.Variable replacement } update] } edit
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordUpdate
                        { Fields: [{ Value: Expr.Variable updatedChild } undo] } modify
                    },
                    Expr.Call { Arguments: [Expr.Variable why, var returnTo, Expr.Variable returned] } recovery
                ]
                }
                || !IsEventUpdate(edit, child) || !root.Matches(modify) || undo.Index != member.Index
                || updatedChild.Name != changed.Name || replacement.Name != source.Name
                || returned.Name != updated.Name || why.Name != reason.Name || ReadCheckedEventConstant(returnTo) is not { } restored
                || !TryResolveOrdinaryCallTarget(recovery, out var recoveryModule)
                || !DistinctBindings(
                    input,
                    original,
                    source,
                    child,
                    reason,
                    saved,
                    field,
                    lhs,
                    rhs,
                    rest,
                    changed,
                    updated
                ))
            {
                return null;
            }

            owner.exhaustedAtomSelections.Add((owner.nextLabel - 1, selector.Function, selector.Arguments.Count));

            return new(Emit, BadInput, BadOutput);

            static bool Returns(Clause clause, Atom value) => clause.Body is Expr.Literal literal && literal.Value.Equals(value);

            void Emit(MergedEventLabels labels)
            {
                EmitFrameAllocation(3, 4);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                owner.Op(TryEnter, YRegisterTag, 3);
                owner.Operand(LabelTag, labels.Caught);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                var at = EmitBranchCall(prepare with
                {
                    Module = module
                }, location);
                SaveOutgoingX(0, 0);
                product.Check(this, 0, labels.BadInput);
                owner.EmitTuplePart(0, column.Index, 0);
                ReloadOutgoingY(2, 1);
                at = EmitBranchCall(selector, at);
                owner.EmitAtomTest(0, test.Name, labels.Alternate);
                EmitOwnedRecordHeap(13, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(action);
                owner.LiteralOperand(mode);
                owner.Operand(YRegisterTag, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(initial);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Jump, LabelTag, labels.Join);
                Mark(labels.Alternate);
                ReloadOutgoingY(0, 1);
                owner.EmitSlotKills([0]);
                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(consume, at);
                EmitOwnedRecordHeap(15, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 0);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(kind);
                owner.LiteralOperand(keyValue);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(result);
                owner.LiteralOperand(resume);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                Mark(labels.Join);
                owner.Op(TryEnd, YRegisterTag, 3);
                owner.EmitFrameReturn(4);

                Mark(labels.Caught);
                EmitCaughtClass(3, labels.Category, labels.Propagate);
                labels.Failure.Check(this, 1, labels.Propagate);
                owner.EmitTuplePart(
                    1,
                    member.Index,
                    0,
                    YRegisterTag
                );
                EmitDetailRecordTest(
                    0,
                    edit.Arity,
                    Term.A(edit.Name),
                    labels.BadOutput
                );
                EmitOwnedRecordHeap(edit.Arity + root.Width + 2, 2);
                owner.EmitTuplePart(
                    2,
                    attribute.Index,
                    2,
                    YRegisterTag
                );
                EmitOwnedRecordUpdate(
                    edit.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(update.Index, XRegisterTag, 2, null)]
                );
                EmitOwnedRecordUpdate(
                    root.Width,
                    YRegisterTag,
                    1,
                    2,
                    [(member.Index, XRegisterTag, 0, null)],
                    operandType: TupleTypeBits
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitConstant(restored, 1);
                EmitPreparedFrameTail(new EntryCall(
                    recovery,
                    recoveryModule,
                    [],
                    []
                ), at, 4);
                EmitPropagatedCatch(labels.Propagate);
            }

            void BadInput()
            {
                owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            void BadOutput()
            {
                owner.EmitLine(new(edit.FailureSourceFile ?? location.File, edit.FailureSourceLine));
                owner.Op(BadRecord, XRegisterTag, 0);
            }
        }
    }
}
