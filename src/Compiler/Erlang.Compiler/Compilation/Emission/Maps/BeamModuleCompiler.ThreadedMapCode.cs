using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitThreadedMapCalls(FunctionDefinition function, int failure)
        {
            if (function.Arity != 6
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || !CanEmitClosedTryTuple(function))
            {
                return false;
            }

            var cursor = function;
            bool walking = function.Clauses.Count == 3;
            if (!walking)
            {
                if (function.Clauses is not [{ Body: Expr.Sequence { Items: [.., Expr.Case { Value: Expr.Call recurse }] } }]
                    || recurse.Arguments.Count != function.Arity || !HasOrdinaryClosedTryTarget(recurse))
                {
                    return false;
                }
                cursor = localFunctions[(recurse.Function, recurse.Arguments.Count)];
            }

            if (cursor.IsInlineFailure || !CanEmitClosedTryTuple(cursor) || ReadThreadedWalk(cursor) is not { } plan)
            {
                return false;
            }

            var visitor = localFunctions[(plan.Visit.Function, plan.Visit.Arguments.Count)];
            if (visitor.IsInlineFailure || !CanEmitClosedTryTuple(visitor)
                || !walking && (visitor.Name != function.Name || visitor.Arity != function.Arity)
                || ReadThreadedVisit(visitor, cursor, plan) is not { } next
                || !HasClosedThreadColumns(
                    cursor,
                    visitor,
                    plan,
                    next
                )
                || !HasCompleteResponseAlternatives(plan.Visit, (4, plan.Completed), (3, plan.Failed)))
            {
                return false;
            }

            if (walking)
            {
                EmitThreadedWalk(plan, failure);
            }
            else
            {
                EmitThreadedVisit(plan, next);
            }

            return true;
        }

        private static int ThreadSlot(int frame, int column) => frame - column;

        private void EmitThreadProduct(
            Atom tag,
            (int Source, int Value) map,
            (int Source, int Value) pending,
            (int Source, int Value) data,
            int? frame
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 4, 0);
            owner.LiteralOperand(tag);
            owner.Operand(map.Source, map.Value);
            owner.Operand(pending.Source, pending.Value);
            owner.Operand(data.Source, data.Value);
            if (frame is int size)
            {
                owner.EmitFrameReturn(size);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        private void EmitPairedFailure(
            Atom tag,
            int item,
            int reasonTag,
            int retained,
            int frame
        )
        {
            EmitOwnedRecordHeap(3 + 4, reasonTag == XRegisterTag ? 1 : 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, item), (reasonTag, 0));
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, retained);
            owner.EmitFrameReturn(frame);
        }

        private void EmitThreadedWalk(ThreadedWalk plan, int failure)
        {
            int count = plan.Seen.Arguments.Count;
            int head = count;
            int tail = count + 1;
            int frame = count + 2;
            int fresh = Label();
            int load = Label();
            int accepted = Label();
            int propagate = Label();
            int rejected = Label();
            int skip = Label();
            int bad = Label();
            int empty = Label();
            int invalidResult = Label();
            int invalidTest = Label();

            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                tail
            );
            owner.Op(HasMapFields, LabelTag, fresh);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, head);
            EmitOwnedRecordHeap(ConsHeapWords, frame);
            EmitBranchCons(() => owner.Operand(XRegisterTag, head), 3, 3);
            owner.MoveToX0(XRegisterTag, tail);
            EmitPreparedTail(plan.Seen, location);

            Mark(fresh);
            EmitProjectionTest(IsAtom, head, failure);
            EmitFrameAllocation(frame, frame);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(head, 1);
            SaveOutgoingX(tail, 2);
            for (int i = count - 1; i > 0; i--)
            {
                SaveOutgoingX(i, ThreadSlot(frame, i));
            }
            owner.MoveToX0(XRegisterTag, head);
            var checkedAt = EmitBranchCall(plan.Test, location);
            owner.EmitAtomSelection(
                0,
                invalidTest,
                ErlangBooleanAtoms.False,
                load,
                ErlangBooleanAtoms.True,
                skip
            );
            Mark(load);
            Load(1);
            var resolvedAt = EmitBranchCall(plan.Resolve, checkedAt);
            EmitTupleArityGuard(0, 2, invalidResult);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 0);
            EmitLiteralBranches(
                1,
                invalidResult,
                (plan.Loaded, accepted),
                (plan.Rejected, rejected)
            );

            Mark(accepted);
            Load(1, 1);
            for (int i = count - 1; i >= 2; i--)
            {
                Load(ThreadSlot(frame, i), i);
            }
            Load(0);
            owner.EmitSlotKills([0, 1, ThreadSlot(frame, 4), ThreadSlot(frame, 3), ThreadSlot(frame, 2)]);
            var visitedAt = EmitBranchCall(plan.Visit, resolvedAt);
            owner.Op(TestArity, LabelTag, propagate);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            for (int column = 2; column <= 4; column++)
            {
                owner.EmitTuplePart(0, column - 1, column);
            }
            ReloadCursor(true);
            EmitRetiredBranch(plan.Resume, frame, visitedAt);
            Mark(propagate);
            owner.EmitFrameReturn(frame);

            // The aliased reason stays whole on failure. Only the confirmed
            // detail arm may call member/2, whose true edge joins the skip.
            Mark(rejected);
            EmitTupleShapeTest(
                YRegisterTag,
                0,
                plan.DetailWidth,
                bad
            );
            EmitSavedRecordField(0, 0, 0);
            EmitColumnComparison(0, plan.Detail, bad);
            Load(ThreadSlot(frame, 1), 1);
            Load(1);
            var checkedMember = EmitBranchCall(plan.Contains, resolvedAt);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, bad);
            Mark(skip);
            ReloadCursor(false);
            EmitRetiredBranch(plan.Skip, frame, checkedMember);
            Mark(bad);
            EmitPairedFailure(
                plan.Failed,
                1,
                YRegisterTag,
                ThreadSlot(frame, 4),
                frame
            );

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitOwnedRecordHeap(5, 5);
            EmitThreadProduct(
                plan.Completed,
                (XRegisterTag, 2),
                (XRegisterTag, 3),
                (XRegisterTag, 4),
                null
            );
            EmitBooleanCaseFailure(invalidResult, resolvedAt);
            EmitBooleanCaseFailure(invalidTest, checkedAt);

            void ReloadCursor(bool updated)
            {
                for (int i = count - 1; i > 0; i--)
                {
                    if (!updated || i is < 2 or > 4)
                    {
                        Load(ThreadSlot(frame, i), i);
                    }
                }
                Load(2);
            }
        }

        private void EmitThreadedVisit(ThreadedWalk plan, ThreadedVisit visit)
        {
            int count = visit.Children.Arguments.Count;
            int frame = count + 4;

            int Slot(int column) => frame - 1 - column;
            int start = Label();
            int failed = Label();
            int atom = Label();
            int defer = Label();
            int propagate = Label();
            int invalid = Label();
            int[] badRead = visit.Reads.Select(_ => Label()).ToArray();
            int badOptions = Label();

            EmitKnownMapFields(
                XRegisterTag,
                5,
                badOptions,
                (visit.Options[0].Key, XRegisterTag, count),
                (visit.Options[1].Key, XRegisterTag, count + 1)
            );
            EmitFrameAllocation(count + 2, frame);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(count, 2);
            SaveOutgoingX(count + 1, 3);
            for (int i = count - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, Slot(i));
            }

            int[] targets = [1, 0, Slot(0)];
            var at = location;
            for (int i = 0; i < visit.Reads.Length; i++)
            {
                var read = visit.Reads[i];
                owner.EmitConstant(read.Selector, 1);
                if (i != 0)
                {
                    Load(Slot(0));
                }
                if (i == visit.Reads.Length - 1)
                {
                    owner.EmitSlotKills([Slot(0)]);
                }
                at = EmitBranchCall(read.Call, at);
                SaveOutgoingX(0, targets[i]);
                owner.EmitCatchTagTest(0, read.Tag.Name, badRead[i]);
            }

            EmitSavedRecordField(0, 1, 1);
            EmitSavedRecordField(1, 1, 0);
            var loads = Enumerable.Range(2, count - 2).Where(i => i != 3)
                .Select(i => (Destination: i, Source: Slot(i))).ToList();
            owner.EmitOrderedTailMoves([], [(3, Nil.Value)], loads);
            owner.EmitSlotKills(loads.Select(move => move.Source).Append(0).Append(1).Order().ToArray());
            at = EmitBranchCall(visit.Children, at);

            owner.Op(TestArity, LabelTag, propagate);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            SaveRequestField(0, 1, Slot(2));
            owner.EmitTuplePart(0, 2, 1);
            SaveRequestField(0, 3, Slot(4));
            owner.Op(IsNil, LabelTag, defer);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            EmitColumnComparison(
                visit.Gate + 2,
                visit.Immediate,
                start,
                ExactNotEqualTest,
                YRegisterTag
            );
            EmitSavedRecordField(Slot(0), 1, 0);
            owner.EmitNilTest(XRegisterTag, 0, defer);

            Mark(start);
            Load(3 - visit.Gate, 1);
            owner.EmitSlotKills([2, 3, Slot(0)]);
            Load(Slot(1));
            EmitBranchCall(visit.Action, at);
            EmitProjectionTest(IsTuple, 0, atom);
            EmitDetailRecordTest(
                0,
                2,
                visit.Rejected,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitCatchTagTest(0, visit.Duplicate.Name, failed);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(Slot(1), AtomTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(5, 0);
            EmitThreadProduct(
                plan.Completed,
                (YRegisterTag, Slot(2)),
                (YRegisterTag, Slot(3)),
                (YRegisterTag, Slot(4)),
                frame
            );
            Mark(failed);
            EmitPairedFailure(
                plan.Failed,
                Slot(1),
                XRegisterTag,
                Slot(4),
                frame
            );

            Mark(atom);
            owner.EmitAtomTest(0, visit.Ready.Name, invalid);
            EmitOwnedRecordHeap(5 + ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, Slot(1));
            owner.Operand(YRegisterTag, Slot(4));
            owner.Operand(XRegisterTag, 0);
            EmitThreadProduct(
                plan.Completed,
                (YRegisterTag, Slot(2)),
                (YRegisterTag, Slot(3)),
                (XRegisterTag, 0),
                frame
            );

            Mark(defer);
            EmitMapInstruction(
                false,
                0,
                Slot(2),
                2,
                1,
                sourceTag: YRegisterTag
            );
            owner.Operand(YRegisterTag, Slot(1));
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(5 + ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, Slot(1));
            owner.Operand(YRegisterTag, Slot(3));
            owner.Operand(XRegisterTag, 1);
            EmitThreadProduct(
                plan.Completed,
                (XRegisterTag, 0),
                (XRegisterTag, 1),
                (YRegisterTag, Slot(4)),
                frame
            );

            Mark(propagate);
            owner.EmitFrameReturn(frame);
            EmitBooleanCaseFailure(invalid, null);
            for (int i = visit.Reads.Length - 1; i >= 0; i--)
            {
                EmitColumnMatchFailure(
                    badRead[i],
                    visit.Reads[i].Match,
                    XRegisterTag,
                    0
                );
            }
            EmitColumnMatchFailure(
                badOptions,
                visit.Match,
                XRegisterTag,
                5
            );
        }
    }
}
