// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 prim_file.erl write_file_info_1/3 and win_prim_file.c.
using System.Text;

namespace Erlang;

internal static partial class PrimFileMetadata
{
    private const int ModeIndex = 7;
    private const int UserIndex = 12;
    private const int GroupIndex = 13;
    private const int UnixPermissionMask = 4095;
    private const string Undefined = "undefined";

    internal static async ValueTask<Term> Write(ProcessContext context, IReadOnlyList<Term> args)
    {
        var time = TimeType(args.Count == 2 ? Nil.Value : args[2]);
        if (args[1] is not TupleTerm { Items.Count: PrimFileWindowsNames.FileInfoArity } record
            || record.Items[0] is not Atom { Name: PrimFileWindowsNames.FileInfo })
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), args[1]));
        var values = record.Items;
        try
        {
            var accessed = await ToTime(
                context,
                values[AccessTime],
                time,
                null
            );
            var modified = await ToTime(
                context,
                values[AccessTime + 1],
                time,
                accessed
            );
            var created = await ToTime(
                context,
                values[ChangeTime],
                time,
                modified
            );
            var encoded = await new PrimFileEncodingWork(context).FilePath(args[0]);
            string path;
            if (OperatingSystem.IsWindows())
            {
                if (!PrimFileWindowsPaths.Marshal(encoded, out path, out string failure))
                    return PrimFileWindowsErrors.Tuple(failure);
            }
            else
            {
                var raw = PrimFileUnixPaths.Marshal(encoded);
                if (raw == null) return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);
                path = new UTF8Encoding(false, true).GetString(raw, 0, Array.IndexOf(raw, (byte)0));
            }

            foreach (var index in new[] { UserIndex, GroupIndex })
            {
                if (values[index] is Atom { Name: Undefined }) continue;
                if (values[index] is not Integer id || id.Value < int.MinValue || id.Value > int.MaxValue)
                    return PrimFileWindowsErrors.Tuple(ErlangErrorReasons.BadArgument);
                // efile_set_owner has no effect on Windows. No Unix ownership
                // changes are made by this provider.
                if (!OperatingSystem.IsWindows()) return PrimFileWindowsErrors.Tuple(PrimFileWindowsErrors.Unsupported);
            }
            var attributes = File.GetAttributes(path);
            if (values[ModeIndex] is not Atom { Name: Undefined })
            {
                if (values[ModeIndex] is not Integer mode || mode.Value < 0 || mode.Value > uint.MaxValue)
                    return PrimFileWindowsErrors.Tuple(ErlangErrorReasons.BadArgument);
                if (OperatingSystem.IsWindows())
                {
                    attributes = ((uint)mode.Value & PrimFileWindowsNames.OwnerWrite) != 0
                        ? attributes & ~FileAttributes.ReadOnly : attributes | FileAttributes.ReadOnly;
                    File.SetAttributes(path, attributes);
                }
                else File.SetUnixFileMode(path, (UnixFileMode)(int)(mode.Value & UnixPermissionMask));
            }
            bool restore = OperatingSystem.IsWindows() && attributes.HasFlag(FileAttributes.ReadOnly);
            if (restore) File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            try
            {
                // Directory timestamps on Windows require a handle opened for a directory.
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    if (OperatingSystem.IsWindows()) Directory.SetCreationTimeUtc(path, created);
                    Directory.SetLastAccessTimeUtc(path, accessed);
                    Directory.SetLastWriteTimeUtc(path, modified);
                }
                else
                {
                    if (OperatingSystem.IsWindows()) File.SetCreationTimeUtc(path, created);
                    File.SetLastAccessTimeUtc(path, accessed);
                    File.SetLastWriteTimeUtc(path, modified);
                }
            }
            finally
            {
                if (restore) File.SetAttributes(path, attributes);
            }

            return Term.A(Ok);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException or ErlangException or ArgumentException)
        {
            return PrimFileWindowsErrors.Tuple(failure switch
            {
                UnauthorizedAccessException => PrimFileWindowsNames.Denied,
                FileNotFoundException or DirectoryNotFoundException => PrimFileWindowsNames.Missing,
                IOException => OperatingSystem.IsWindows()
                    ? PrimFileWindowsErrors.Map(failure.HResult & PrimFileBuiltinNames.Win32ErrorCodeMask)
                    : PrimFileWindowsErrors.Io,
                _ => ErlangErrorReasons.BadArgument
            });
        }
    }

    private static async ValueTask<DateTime> ToTime(
        ProcessContext context,
        Term value,
        Term kind,
        DateTime? fallback
    )
    {
        if (kind is not Atom { Name: Local or Universal or Posix })
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (value is Atom { Name: Undefined })
            return fallback ?? DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).UtcDateTime;
        if (kind is Atom { Name: Local })
            value = await context.Runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ErlangCalendarNames.LocalToUniversal,
                value
            );
        if (kind is not Atom { Name: Posix })
            value = await context.Runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ErlangCalendarNames.UniversalToEpoch,
                value
            );
        if (value is not Integer number || number.Value < long.MinValue || number.Value > long.MaxValue)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return DateTimeOffset.FromUnixTimeSeconds((long)number.Value).UtcDateTime;
    }
}
