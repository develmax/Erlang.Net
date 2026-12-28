// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 prim_file.erl and file_server.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using System.Text;

namespace Erlang;

internal sealed class VmDirectorySnapshot
{
    private readonly string directory;
    private readonly Dictionary<char, string> drives;
    private readonly byte[] prefix;

    internal VmDirectorySnapshot(string path, VmDirectorySnapshot? previous)
    {
        directory = path;
        drives = previous is null ? [] : new Dictionary<char, string>(previous.drives);
        if (OperatingSystem.IsWindows())
        {
            if (HasDrive(path)) drives[char.ToLowerInvariant(path[0])] = path;
            prefix = [];
        }
        else
        {
            prefix = Encoding.UTF8.GetBytes(path.EndsWith('/') ? path : path + '/');
        }
    }

    internal Term Read(char? drive, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string current = directory;
        if (drive.HasValue && !drives.TryGetValue(char.ToLowerInvariant(drive.Value), out current!))
            return PrimFileWindowsOperations.GetDeviceCwd(drive.Value, cancellation);
        if (OperatingSystem.IsWindows() && current.Length >= PrimFileWindowsNames.MaxPath)
            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
        var bytes = OperatingSystem.IsWindows() ? PrimFileWindowsPaths.Bytes(current) : Encoding.UTF8.GetBytes(current);

        return PrimFileWindowsErrors.Ok(new BitString(bytes));
    }

    internal bool IsCurrent(Term path)
        => OperatingSystem.IsWindows() && PrimFileWindowsPaths.Marshal(path, out string absolute, out _)
            && StringComparer.OrdinalIgnoreCase.Equals(directory, PrimFileWindowsPaths.NormalizeResult(absolute));

    internal Term Resolve(Term native)
    {
        if (OperatingSystem.IsWindows()) return WindowsPath(native);

        // Unix file names can be arbitrary byte strings. Preserve them
        // verbatim and retain the existing platform validation of NULs.
        if (native is not BitString { IsBinary: true } binary || binary.ByteLength == 0
            || binary.ByteSpan[0] is 0 or (byte)'/') return native;
        var path = new byte[prefix.Length + binary.ByteLength];
        prefix.CopyTo(path, 0);
        binary.ByteSpan.CopyTo(path.AsSpan(prefix.Length));

        return new BitString(path);
    }

    private Term WindowsPath(Term native)
    {
        if (!PrimFileWindowsPaths.Decode(native, out var name) || name.Length == 0 || Path.IsPathFullyQualified(name))
            return native;
        string anchor = directory;
        if (HasDrive(name))
        {
            if (!drives.TryGetValue(char.ToLowerInvariant(name[0]), out anchor!))
                return native;
            name = name[2..];
        }
        else if (PrimFileWindowsPaths.Slash(name[0]))
        {
            anchor = Path.GetPathRoot(directory)!;
            name = name[1..];
        }

        string absolute = name.Length == 0 ? anchor : anchor.EndsWith('/') || anchor.EndsWith('\\')
            ? anchor + name : anchor + '/' + name;

        return new BitString(PrimFileWindowsPaths.Bytes(absolute + '\0'));
    }

    private static bool HasDrive(string name)
        => name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':';
}
