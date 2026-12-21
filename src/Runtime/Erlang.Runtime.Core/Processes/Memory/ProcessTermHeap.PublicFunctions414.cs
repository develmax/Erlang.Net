namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal PreparedTermTransfer PreparePublicFunctions414(ProcessTermFrame caller, Term value, PublicReceiverFunction receiver)
    {
        ProcessTermBorrow borrow = Borrow(caller, value);
        try
        {
            Term portable = OwnedTermDetachedCopy.CopyPublicFunctions414(runtime, borrow.Value, receiver);

            return new(borrow, portable);
        }
        catch (Exception original)
        {
            try
            {
                borrow.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }
}
