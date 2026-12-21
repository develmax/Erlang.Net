namespace Erlang;

// The map/node graph owns this token. The owner's directory holds only a row
// without term payload or the token; weak-map collection can really retire it.
internal sealed class HamtHashLeases(HamtHashLeaseRow row) : IDisposable
{
    internal HamtHashLeaseRow Row => row;

    public void Dispose()
    {
        try
        {
            row.BeginRelease().GetAwaiter().GetResult();
        }
        finally
        {
            GC.SuppressFinalize(this);
        }
    }

    ~HamtHashLeases()
    {
        // No waiting and no thrown finalizer. Explicit owner Close joins the
        // exact same row completion, including a concurrent finalizer release.
        try
        {
            _ = row.BeginRelease();
        }
        catch (Exception error)
        {
            row.RecordUnexpectedFailure(error);
        }
    }
}
