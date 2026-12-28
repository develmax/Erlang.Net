// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 prim_file.erl and file_server.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using System.Text;
using static Erlang.WorkingDirectoryNames;

namespace Erlang;

// The managed local filesystem may keep its own current directory. Capturing
// one snapshot per operation also keeps both sides of a rename on one base.
internal sealed class VmDirectory
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly object gate = new();
    private VmDirectorySnapshot current;

    private VmDirectory(string path) => current = new VmDirectorySnapshot(path, null);

    internal VmDirectorySnapshot Current => Volatile.Read(ref current);

    internal static VmDirectory Capture(CancellationToken cancellation)
    {
        if (!OperatingSystem.IsWindows()) PrimFilePosixOperations.Admit();
        var initial = PrimFilePlatformOperations.GetCwd(cancellation);
        if (initial is not TupleTerm { Items: [Atom { Name: Success }, BitString name] })
            throw new InvalidOperationException(InitialError);
        var encoding = OperatingSystem.IsWindows() ? Encoding.Unicode : Utf8;

        return new VmDirectory(encoding.GetString(name.ByteSpan));
    }

    internal static void Register(ModuleRegistry registry, bool allowChanges)
        => registry.InstallSourceWrappers(target =>
        {
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Module,
                Request,
                0,
                (context, _) => ValueTask.FromResult(RuntimeWorkingDirectoryServer.Read(context, null))
            );
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Module,
                Request,
                1,
                (context, args) => ValueTask.FromResult(RuntimeWorkingDirectoryServer.Read(context, args[0]))
            );
            if (!allowChanges) return;
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Module,
                Change,
                1,
                (context, args) => ChangeAsync(context, args[0])
            );
        });

    private static async ValueTask<Term> ChangeAsync(ProcessContext context, Term requested)
    {
        var directory = context.Runtime.FileDirectory ?? throw new InvalidOperationException(NeedLocalDirectory);
        var encoding = new PrimFileEncodingWork(context);
        try
        {
            if (requested is not (Nil or Cons)
                && await encoding.Run(PrimFileEncodingNames.Translatable, requested) is Atom { Name: ErlangBooleanAtoms.False })
                return PrimFileWindowsErrors.Tuple(NoTranslation);
            var native = await encoding.Run(PrimFileEncodingNames.ToNative, requested);

            return directory.ChangeTo(native, context.Cancellation);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
            && error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
        {
            return PrimFileWindowsErrors.Tuple(ErlangErrorReasons.BadArgument);
        }
    }

    private Term ChangeTo(Term native, CancellationToken cancellation)
    {
        lock (gate)
        {
            cancellation.ThrowIfCancellationRequested();
            var previous = current;
            var path = previous.Resolve(native);
            var info = PrimFilePlatformOperations.ReadInfo(path, Term.I(1), cancellation);
            if (info is TupleTerm { Items: [Atom { Name: Error }, _] }) return info;
            if (info is not TupleTerm { Items: [_, _, Atom { Name: LocalFileNames.Directory }, ..] })
                return PrimFileWindowsErrors.Tuple(OperatingSystem.IsWindows() ? PrimFileWindowsErrors.Io : PrimFileWindowsErrors.NotDirectory);

            string resolved;
            if (OperatingSystem.IsWindows())
            {
                if (!PrimFileWindowsPaths.Marshal(path, out var full, out var reason))
                    return PrimFileWindowsErrors.Tuple(reason);
                resolved = PrimFileWindowsPaths.NormalizeResult(full);
            }
            else
            {
                var raw = PrimFileUnixPaths.Marshal(path);
                if (raw == null) return PrimFileWindowsErrors.Tuple(ErlangErrorReasons.BadArgument);
                try
                {
                    resolved = PhysicalDirectory(Utf8.GetString(raw, 0, Array.IndexOf(raw, (byte)0)), cancellation);
                }
                catch (UnauthorizedAccessException)
                {
                    return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
                }
                catch (IOException)
                {
                    return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Missing);
                }
            }

            Volatile.Write(ref current, new VmDirectorySnapshot(resolved, previous));

            return Term.A(Success);
        }
    }

    private static string PhysicalDirectory(string absolute, CancellationToken cancellation)
    {
        // Follow a directory link before consuming any later ".." component.
        string path = Path.DirectorySeparatorChar.ToString();
        foreach (string part in absolute.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            cancellation.ThrowIfCancellationRequested();
            if (part == CurrentName) continue;
            if (part == Parent)
            {
                path = Path.GetDirectoryName(path) ?? path;
                continue;
            }

            var info = new DirectoryInfo(Path.Combine(path, part));
            path = info.LinkTarget == null ? info.FullName
                : info.ResolveLinkTarget(true)?.FullName ?? throw new DirectoryNotFoundException();
        }

        return path;
    }
}
