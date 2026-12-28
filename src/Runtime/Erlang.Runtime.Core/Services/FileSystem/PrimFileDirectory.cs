// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 prim_file.erl list_dir_1/2, read_link_1/2 and make_dir/1.
using System.Runtime.InteropServices;

namespace Erlang;

internal static class PrimFileDirectory
{
    internal const string List = "list_dir";
    private const string ListAll = "list_dir_all";
    private const string Link = "read_link";
    private const string LinkAll = "read_link_all";
    private const string Make = "make_dir";
    internal const string MissingSupport = "Directory operations require StartDirectoryServer and matching file and prim_file exports";

    internal static string[] Operations(bool allowCreation)
        => allowCreation ? [List, ListAll, Link, LinkAll, Make] : [List, ListAll, Link, LinkAll];

    internal static async ValueTask<Term> Invoke(ProcessContext context, string operation, Term name)
    {
        try
        {
            var encoding = new PrimFileEncodingWork(context);
            var path = await encoding.Run(PrimFileEncodingNames.ToNative, name);
            if (operation == Make)
                return MakeDirectory(path, context.Cancellation);
            bool listing = operation is List or ListAll;
            var result = listing
                ? PrimFilePlatformOperations.ListDir(path, context.Cancellation)
                : PrimFileReadLink.Read(path, context.Cancellation);
            if (result is not TupleTerm { Items: [Atom { Name: CommonAtomNames.Ok }, var raw] })
                return result;
            if (!listing)
            {
                var target = await encoding.Run(PrimFileEncodingNames.FromNative, raw);

                return target is Cons or Nil ? Ok(target)
                    : operation == LinkAll ? Ok(raw) : Error(PrimFileDeleteNames.Invalid);
            }

            Term entries = Nil.Value;
            foreach (var bytes in Cons.Items(raw))
            {
                var decoded = await encoding.Run(PrimFileEncodingNames.FromNative, bytes);
                if (decoded is Cons or Nil)
                    entries = new Cons(decoded, entries);
                else if (operation == ListAll)
                    entries = new Cons(bytes, entries);
            }

            return Ok(entries);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
            && error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
        {
            return Error(ErlangErrorReasons.BadArgument);
        }
    }

    private static Term MakeDirectory(Term name, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
            return PrimFilePosixOperations.PathOperation(PrimFileBuiltinNames.MakeDirectory, name, null);
        if (!PrimFileWindowsPaths.Marshal(name, out var path, out var error))
            return Error(error);

        return PrimFileDataNative.MakeDirectory(path)
            ? Term.A(CommonAtomNames.Ok) : PrimFileWindowsErrors.Last(Marshal.GetLastPInvokeError());
    }

    private static Term Ok(Term value) => Term.Tuple(Term.A(CommonAtomNames.Ok), value);

    private static Term Error(string reason) => Term.Tuple(Term.A(CommonAtomNames.Error), Term.A(reason));
}
