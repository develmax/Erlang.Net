using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAcquiredPairConfirmations(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable subject, Erlang.Pattern.Variable option, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence { Items: [var begin, Expr.Case open] }
                }
                ]
                || !DistinctBindings(
                    subject,
                    option,
                    first,
                    second
                ))
            {
                return false;
            }

            if (begin is Expr.Match ignored && IsEffectWildcard(ignored.Pattern))
            {
                begin = ignored.Value;
            }

            var bound = new HashSet<string>([subject.Name, option.Name, first.Name, second.Name], StringComparer.Ordinal);
            if (begin is not Expr.Call { Arguments: [] } start || !TryResolveOrdinaryCallTarget(start, out var sm)
                || ReadPairInspection(open, bound) is not
                {
                    Read.Arguments: [Expr.Variable key, Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable parameter] }],
                        Tail: null
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call confirm,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom done }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom same }, Expr.Variable returned] }
                        },
                            var inner
                        ]
                    } decision
                } pair
                || key.Name != subject.Name || parameter.Name != option.Name
                || !MatchesVariables(
                    confirm.Arguments,
                    pair.Value,
                    first,
                    second
                )
                || !TryResolveOrdinaryCallTarget(confirm, out var cm)
                || returned.Name != pair.Value.Name || !pair.Tag.Equals(same)
                || ReadFailure(pair.Otherwise) is not { } external || external.Key.Equals(pair.Tag)
                || ReadFailure(inner) is not { } rejected)
            {
                return false;
            }

            int success = Label();
            int accepted = Label();
            int refused = Label();
            int invalid = Label();
            int unknown = Label();
            EmitBranchFrame(4, 0);
            var at = EmitBranchCall(start with { Module = sm }, location);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            ReloadOutgoingY(3, 0);
            owner.EmitSlotKills([2, 3]);
            at = EmitBranchCall(pair.Read, at);

            // Save the entire result. Rebuilding {Tag,Payload} on success
            // would allocate the same tuple again and extend payload lifetime.
            SaveOutgoingX(0, 3);
            EmitTupleArityGuard(0, 2, unknown);
            owner.EmitTuplePart(0, 0, 0);
            EmitSavedRecordField(3, 1, 1);
            EmitAtomMatrixSelection(0, unknown,
                new[] { (pair.Tag, success), (external.Key, refused) }.OrderBy(item => item.Item1, AtomDispatchOrder));
            Mark(success);
            ReloadOutgoingY(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([0, 1]);
            at = EmitBranchCall(confirm with { Module = cm }, at);
            EmitCheckedPairSelector(rejected.Key, accepted, invalid);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitWrappingPair(rejected.Inner, 0);
            EmitWrappingPair(rejected.Outer, 0);
            owner.EmitFrameReturn(4);

            Mark(accepted);
            owner.EmitAtomTest(0, done.Name, invalid);
            ReloadOutgoingY(3, 0);
            owner.EmitFrameReturn(4);
            Mark(refused);
            EmitNestedTagResult((external.Outer, external.Inner), 1, 4);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision) == at ? null : CaseSourceLocation(decision));
            Mark(unknown);
            if (CaseSourceLocation(open) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, YRegisterTag, 3);

            return true;

            (Atom Key, Atom Outer, Atom Inner)? ReadFailure(Clause branch)
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable reason] }],
                        Body: Expr.Tuple
                        {
                            Items: [
                                Expr.Literal { Value: Atom outer },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom kind }, Expr.Variable payload] }
                            ]
                        }
                    }
                    || !DistinctBindings(reason) || bound.Contains(reason.Name) || reason.Name != payload.Name)
                {
                    return null;
                }

                return (marker, outer, kind);
            }
        }

        private bool TryEmitReportedPairAcquisition(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.Variable context,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] }
                        ],
                    Body: Expr.Case choice
                }
                ]
                || !DistinctBindings(
                    context,
                    a,
                    b,
                    c,
                    d
                ))
            {
                return false;
            }

            var names = new HashSet<string>([context.Name, a.Name, b.Name, c.Name, d.Name], StringComparer.Ordinal);
            if (ReadPairInspection(choice, names) is not
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                            var action,
                            Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom success }, Expr.Variable passed,
                                    Expr.RecordConstruction { Wildcard: null } create]
                        }
                        ]
                    },
                    Otherwise: { Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }
                } pair
                || !MatchesVariables(
                    pair.Read.Arguments,
                    a,
                    b,
                    c,
                    d
                ) || !HasFixedTupleCallResult(pair.Read, 2)
                || !BindOnce(names, other) || other.Name != identity.Name || passed.Name != pair.Value.Name
                || ReadNestedNotice(action) is not
                {
                    Input: Expr.Variable original,
                    Items: [
                        Expr.Variable left, Expr.Variable right,
                        Expr.Call { Arguments: [Expr.Call measure, var extra] } format
                    ]
                } notice
                || original.Name != context.Name || left.Name != a.Name || right.Name != c.Name
                || !MatchesVariables(measure.Arguments, d) || !TryResolveOrdinaryCallTarget(measure, out var mm)
                || !AttributeLiteral.TryNormalizeConstant(extra, out var literal) || !TryResolveOrdinaryCallTarget(format, out var fm))
            {
                return false;
            }

            var fields = new List<Action>();
            foreach (var field in RecordExpressions.Create(create).Items)
            {
                if (field is Expr.Variable variable && variable.Name == pair.Value.Name)
                {
                    fields.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (field is Expr.Variable retained && retained.Name == context.Name)
                {
                    fields.Add(() => owner.Operand(YRegisterTag, 1));
                }
                else if (AttributeLiteral.TryNormalizeConstant(field, out var value))
                {
                    fields.Add(() => owner.LiteralOperand(value));
                }
                else
                {
                    return false;
                }
            }

            int failure = owner.nextLabel - 2;
            int miss = Label();
            EmitTupleArityGuard(1, 2, failure);
            EmitTupleArityGuard(2, 2, failure);
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 4);
            EmitRangeProjection(2, 0, 3);
            EmitRangeProjection(2, 1, 2);
            EmitRangeProjection(1, 0, 1);
            owner.EmitTuplePart(1, 1, 1);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(pair.Read, location);
            SaveOutgoingX(0, 0);
            EmitProvenTupleTag(
                0,
                pair.Tag,
                2,
                miss
            );
            ReloadOutgoingY(4, 1);
            at = EmitNoticeHeader(notice, at);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(measure with { Module = mm }, at);
            owner.EmitConstant(literal, 1);
            at = EmitBranchCall(format with { Module = fm }, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 2);
            owner.EmitConstant(notice.Format, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 2);
            EmitBranchCall(notice.Sink, at);
            EmitOwnedRecordHeap(fields.Count + 5, 0);
            EmitSavedRecordField(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
            foreach (var emit in fields)
            {
                emit();
            }
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(success);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(miss);
            owner.EmitFrameReturn(5);

            return true;
        }
    }
}
