namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Only synchronous operations on the real actor turn of an MFA spawn.
    // Portable values never confer guest ownership or VM entry privileges.
    internal bool CanMaterializeCallback(ProcessContext context)
        => RuntimeActorExecutionTurn.IsOwnedBy(context) && context.VmStorageBackingEnabled
            && !context.OwnedExecutionEnabled683 && !Volatile.Read(ref context.Terminated)
            && context.InitialCall is TupleTerm { Items: [Atom, Atom, Integer] }
            && !context.Mailbox.DeferredGateHeld && !System.Threading.Monitor.IsEntered(gate);

    private bool TrySendCallbackMessage(Pid target, Term message)
    {
        if (message is not (TupleTerm or Cons)
            || RuntimeActorExecutionTurn.CurrentLiteralContext801(this) is not { } actor
            || !CanMaterializeCallback(actor) || !TryGetConstructionWords(message, out ulong words))
            return TrySendBackedLocalAsync(target, message).GetAwaiter().GetResult();

        // The registered C# function constructed an immutable portable
        // value. Give its constructors real sender storage, keep it rooted
        // across the receiver copy and return only the host value to Send.
        CheckBeamHeap(actor, words, implicitContinuation: false);
        using var frame = actor.TermHeap506.Enter();
        var owned = frame.AdoptExpression511(message);

        return TrySendBackedLocalAsync(target, owned).GetAwaiter().GetResult();
    }

    private static bool TryGetConstructionWords(Term message, out ulong words)
    {
        words = 0;
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Term>();
        pending.Push(message);
        while (pending.TryPop(out var value))
        {
            if (!seen.Add(value)) continue;
            if (ProcessTermHeap.Storage(value) is not null) return false;
            switch (value)
            {
                case Atom or Nil:
                case Integer when ProcessTermHeap.IsImmediateInteger559(value):
                    break;
                case TupleTerm tuple:
                    if (tuple.Items.Count == 0) break;
                    words += (ulong)tuple.Items.Count + 1;
                    foreach (var child in tuple.Items) pending.Push(child);
                    break;
                case Cons list:
                    words += 2;
                    pending.Push(list.Head);
                    pending.Push(list.Tail);
                    break;
                default:
                    return false;
            }
        }

        return words != 0;
    }
}
