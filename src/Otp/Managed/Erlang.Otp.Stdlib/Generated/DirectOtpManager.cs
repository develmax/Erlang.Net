namespace Erlang;

internal static class DirectOtpManager
{
    // A failing numeric conversion belongs to the caller's source line.
    // The multiplication BIF has not run at this point.
    internal static void RequireFloat(ProcessContext context, CollectionFrame caller, Term count)
    {
        if (count is Integer value && !value.TryToDouble(out _))
            throw caller.Error(context, Term.A(ErlangErrorReasons.BadArithmetic));
    }

    // For a list-guarded recursive effect, each nested list suspends
    // both the enclosing function and the current comprehension. Keep
    // those frames in Erlang order without growing the native call stack.
    internal static async ValueTask Visit(
        ProcessContext context,
        Term remaining,
        CollectionFrame caller,
        CollectionFrame iteration,
        ErlangFunction invoke
    )
    {
        var pending = new Stack<(Term Tail, IDisposable Iteration, IDisposable Caller)>();
        using var outer = caller.Enter(context);
        try
        {
            while (true)
            {
                while (remaining is Cons cell)
                {
                    await context.ChargeAsync(1);
                    remaining = cell.Tail;
                    if (cell.Head is Cons or Nil)
                    {
                        await context.ChargeAsync(1);
                        pending.Push((remaining, iteration.Enter(context), caller.Enter(context)));
                        remaining = cell.Head;
                    }
                    else
                    {
                        using var suspended = iteration.Enter(context);
                        _ = await invoke(context, [cell.Head]);
                    }
                }
                if (remaining is not Nil)
                    throw iteration.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), remaining));
                if (!pending.TryPop(out var frame))
                    return;
                frame.Caller.Dispose();
                frame.Iteration.Dispose();
                remaining = frame.Tail;
            }
        }
        finally
        {
            while (pending.TryPop(out var frame))
            {
                frame.Caller.Dispose();
                frame.Iteration.Dispose();
            }
        }
    }
}
