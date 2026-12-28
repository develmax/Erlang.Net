using System.Numerics;

namespace Erlang;

internal static class ListSequenceExecution
{
    internal static async ValueTask<Term> Run(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        bool actor = RuntimeActorExecutionTurn.IsOwnedBy(context);
        if (actor)
            await context.ExecutionCheckpoint();
        var owned = actor && context.CurrentOwned506 is
        { IsDisposed: false, CanBorrow507: true, BindingKind507: OwnedBindingKind.ReviewedManagedLibrary } active
            && ReferenceEquals(OwnedTermInvocation.Active, active) && ReferenceEquals(active.Arguments, arguments)
            && active.OwnsContext507(context) ? active : null;

        // A direct managed MFA has no borrowed destination. Keep the live
        // accumulator on its actual process heap and detach before returning.
        using var callback = actor && owned is null && context.Runtime.CanMaterializeCallback(context)
            ? context.TermHeap506.Enter() : null;
        var frame = owned?.Frame ?? callback;
        int[]? boxes = null;
        Func<BigInteger, Integer>? box = frame is null ? null : value => frame.CreateArithmeticIntegerInto(Slot(0), value);
        ListSequencePlan plan;
        try
        {
            plan = arguments.Count == 2
                ? ListSequencePlan.Create(arguments[0], arguments[1], box)
                : ListSequencePlan.Create(
                    arguments[0],
                    arguments[1],
                    arguments[2],
                    box,
                    frame is null ? null : (left, right) => frame.DivideIntegerInto(
                        Slot(0),
                        left,
                        right,
                        false
                    )
                );
        }
        catch (ErlangException error) when (error.Reason is Atom { Name: ErlangErrorReasons.FunctionClause or ErlangErrorReasons.BadArgument })
        {
            using var tail = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.Sequence);
            throw RuntimeExceptionCapture.Call(
                context,
                error,
                context.CaptureExecutionChain(),
                ListModuleNames.Module,
                ListModuleNames.Sequence,
                arguments,
                false,
                ListSequenceSource.Location(arguments.Count)
            );
        }
        if (!actor)
            return plan.Portable();

        int resultSlot = owned?.ResultSlot507 ?? callback?.Reserve() ?? -1;
        var heads = new Integer[ListSequenceSource.GroupWidth];
        Integer current = plan.Last;
        if (frame is not null && (boxes is not null || !ProcessTermHeap.IsImmediateInteger559(current)))
            current = (Integer)frame.AdoptGuestInto507(Slot(0), current);
        Term result = Nil.Value;
        int left = plan.Count;
        while (true)
        {
            // seq_loop/3,4 tail-call after a group or pair, including the
            // final call with zero remaining. seq(Same,Same,0) returns directly.
            if (!plan.Step.IsZero)
                await context.ExecutionCheckpoint();
            if (left == 0)
                break;
            RequireOwner();

            int width = left >= ListSequenceSource.GroupWidth ? ListSequenceSource.GroupWidth
                : left >= ListSequenceSource.PairWidth ? ListSequenceSource.PairWidth : 1;
            heads[0] = current;
            Integer next = current;
            if (width > 1)
            {
                BigInteger value = current.Value;
                if (plan.UnitLoop)
                {
                    // lists.erl:483,485 evaluates X-N before X-(N-1)..X-1.
                    next = Number(value - width, width);
                    for (int i = width - 1; i > 0; --i)
                        heads[i] = Number(value - i, i);
                }
                else
                {
                    // lists.erl:545-549 subtracts D in the opposite order.
                    for (int i = 1; i < width; ++i)
                        heads[i] = Number(value -= plan.Step, i);
                    next = Number(value - plan.Step, width);
                }
            }

            // Each OTP test_heap admits only the imminent put_list group.
            // Every published cell is a genuine root even across the next GC.
            if (frame is not null)
                context.Runtime.CheckBeamHeap(context, (ulong)(width * ListSequenceSource.WordsPerCell));
            for (int i = 0; i < width; ++i)
                result = frame is null ? new Cons(heads[i], result) : frame.CreateConsInto507(resultSlot, heads[i], result);
            if (width == 1)
                break;
            if (boxes is not null)
            {
                frame!.SetLocalGraph507(boxes[0], next);
                for (int i = 1; i <= width; ++i)
                    frame.Clear(boxes[i]);
            }
            current = next;
            left -= width;
        }

        // As in BEAM, entry and the one final return are charged separately
        // from the tail calls. Keep the destination live across this yield.
        await context.ExecutionCheckpoint();
        RequireOwner();

        return callback is null ? result : context.TermHeap506.Export(callback, result);

        void RequireOwner()
        {
            if (frame is not null && (!RuntimeActorExecutionTurn.IsOwnedBy(context) ||
                (owned is not null && (owned.IsDisposed || !ReferenceEquals(owned, context.CurrentOwned506) ||
                    !ReferenceEquals(owned, OwnedTermInvocation.Active)))))
                throw new InvalidOperationException(OwnedBoundaryNames.PublicationChanged);
        }

        Integer Number(BigInteger value, int index)
        {
            var number = new Integer(value);
            if (frame is null || ProcessTermHeap.IsImmediateInteger559(number))
                return number;

            return frame.CreateArithmeticIntegerInto(Slot(index), value);
        }

        int Slot(int index)
        {
            if (boxes is null)
            {
                // At most four elements plus the next X are live at test_heap.
                boxes = new int[ListSequenceSource.GroupWidth + 1];
                for (int i = 0; i < boxes.Length; ++i)
                    boxes[i] = frame!.Reserve();
            }

            return boxes[index];
        }
    }
}
