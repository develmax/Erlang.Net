using System.ComponentModel;
using System.Text;

namespace Erlang;

// Typed at native loading and ABI symbol-lookup sites; authorization, hashing and cleanup remain host failures.
internal sealed class NifNativeLoadStageException(string category, Exception failure)
    : InvalidOperationException(failure.Message, failure)
{
    internal string Category { get; } = category;

    internal string Format(ReadOnlySpan<byte> stem)
    {
        string detail = Describe(InnerException!);
        if (Category == NifNativeDefaultLoaderNames.BadLibrary)
            return WithDescription(NifNativeLoadReasonText.MissingInitializer, detail);

        return OpenFailure(stem, detail);
    }

    internal static string OpenFailure(ReadOnlySpan<byte> stem, string detail)
    {
        // load_nif_error builds a list of bytes. A binary filename can contain
        // arbitrary nonzero bytes and the native loader may already have named it.
        string requested = Encoding.Latin1.GetString(stem);
        string prefix = NifNativeLoadReasonText.OpenFailure;
        if (!detail.Contains(requested, StringComparison.Ordinal))
            prefix += " " + requested;

        return WithDescription(prefix, detail);
    }

    private static string WithDescription(string prefix, string detail) =>
        prefix + NifNativeLoadReasonText.DescriptionPrefix + detail + NifNativeLoadReasonText.DescriptionSuffix;

    private static string Describe(Exception failure)
    {
        if (OperatingSystem.IsWindows())
        {
            // The admission file read precedes LoadLibraryExW. A missing file
            // or parent directory has the same public loader error in ERTS.
            uint? code = failure switch
            {
                FileNotFoundException or DirectoryNotFoundException => NifNativeWindowsLoaderNames.ModuleNotFound,
                EntryPointNotFoundException => NifNativeWindowsLoaderNames.ProcedureNotFound,
                DllNotFoundException { InnerException: Win32Exception native } => unchecked((uint)native.NativeErrorCode),
                _ => null
            };
            if (code.HasValue)
                return Encoding.Latin1.GetString(DdllErrorWindows.SystemMessage(code.Value));
        }

        return Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(failure.Message));
    }
}
