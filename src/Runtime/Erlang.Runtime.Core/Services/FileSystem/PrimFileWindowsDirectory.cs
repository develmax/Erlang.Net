using System.Runtime.InteropServices;

namespace Erlang;

internal static class PrimFileWindowsDirectory
{
    internal static Term Run(Term term, CancellationToken cancellation)
    {
        PrimFileWindowsOperations.Require(cancellation);
        if (!PrimFileWindowsPaths.Marshal(term, out string path, out string error))
            return PrimFileWindowsErrors.Tuple(error);
        IntPtr search = PrimFileWindowsNative.First(path + PrimFileWindowsNames.SearchSuffix, out var entry);
        int last = Marshal.GetLastPInvokeError();
        if (search == new IntPtr(-1)) return PrimFileWindowsErrors.Last(last);
        try
        {
            Term result = Nil.Value;
            do
            {
                cancellation.ThrowIfCancellationRequested();
                if (entry.Name != PrimFileWindowsNames.Dot && entry.Name != PrimFileWindowsNames.DotDot)
                    result = new Cons(new BitString(PrimFileWindowsPaths.Bytes(entry.Name)), result);
            } while (PrimFileWindowsNative.Next(search, out entry));

            // Pinned efile_list_dir intentionally ignores terminal FindNext error.
            return PrimFileWindowsErrors.Ok(result);
        }
        finally
        {
            _ = PrimFileWindowsNative.CloseSearch(search);
        }
    }
}
