// Native file operations needed by pinned OTP DETS; derived from prim_file_nif.c,
// Apache-2.0, Ericsson AB. Erlang library wrappers remain unchanged.
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Erlang;

internal sealed partial class PrimFileBuiltinOwner
{
    private readonly List<WeakReference<PrimFileDataResource>> fileResources = new();

    private IEnumerable<KeyValuePair<(string Name, int Arity), ErlangFunction>> StorageBindings()
    {
        foreach (var signature in PrimFileBuiltinNames.StorageSignatures)
        {
            string operation = signature.Name;
            yield return new(signature, (context, arguments) => Invoke(context, () =>
                PrimFileStorage.Invoke(
                    context,
                    operation,
                    arguments,
                    Remember
                )));
        }
    }

    private void Remember(PrimFileDataResource resource)
    {
        lock (fileResources)
        {
            fileResources.RemoveAll(weak => !weak.TryGetTarget(out _));
            fileResources.Add(new(resource));
        }
    }
}

// Shared platform operations for direct C# selection and existing VM bindings.
internal static class PrimFileStorage
{
    internal static Term Invoke(
        ProcessContext context,
        string operation,
        IReadOnlyList<Term> arguments,
        Action<PrimFileDataResource>? remember = null
    )
    {
        var runtime = context.Runtime;
        runtime.ThrowIfHalted();
        context.Cancellation.ThrowIfCancellationRequested();
        try
        {
            if (operation == PrimFileBuiltinNames.Delete)
            {
                return PrimFileDeleteOperations.Delete(arguments[0], context.Cancellation);
            }
            if (!OperatingSystem.IsWindows())
            {
                if (operation == PrimFileBuiltinNames.Open)
                {
                    if (!PrimFilePosixOperations.Open(
                        arguments[0],
                        arguments[1],
                        out var resource,
                        out Term result
                    )) return result;
                    runtime.RegisterRawFile(context, resource!);
                    remember?.Invoke(resource!);

                    return Term.Tuple(Term.A(CommonAtomNames.Ok), runtime.ReferenceResources.CreateFile(resource!));
                }
                if (operation is PrimFileBuiltinNames.Rename or PrimFileBuiltinNames.MakeDirectory or PrimFileBuiltinNames.RemoveDirectory)
                    return PrimFilePosixOperations.PathOperation(operation, arguments[0], operation == PrimFileBuiltinNames.Rename ? arguments[1] : null);
            }
            if (operation is PrimFileBuiltinNames.Rename or PrimFileBuiltinNames.MakeDirectory or PrimFileBuiltinNames.RemoveDirectory)
            {
                if (!PrimFileWindowsPaths.Marshal(arguments[0], out string path, out string error))
                {
                    return PrimFileWindowsErrors.Tuple(error);
                }
                if (operation is PrimFileBuiltinNames.MakeDirectory or PrimFileBuiltinNames.RemoveDirectory)
                {
                    bool success = operation == PrimFileBuiltinNames.MakeDirectory
                        ? PrimFileDataNative.MakeDirectory(path) : PrimFileDataNative.DeleteDirectory(path);

                    if (success) return Term.A(CommonAtomNames.Ok);
                    int last = Marshal.GetLastPInvokeError();

                    return operation == PrimFileBuiltinNames.RemoveDirectory && last == PrimFileWindowsLimits.ErrorDirectory
                        ? PrimFileWindowsErrors.Tuple(PrimFileWindowsErrors.NotDirectory) : PrimFileWindowsErrors.Last(last);
                }
                if (!PrimFileWindowsPaths.Marshal(arguments[1], out string target, out error))
                {
                    return PrimFileWindowsErrors.Tuple(error);
                }

                return PrimFileDataNative.Rename(path, target);
            }
            if (operation == PrimFileBuiltinNames.Open)
            {
                if (!PrimFileWindowsPaths.Marshal(arguments[0], out string path, out string error))
                {
                    return PrimFileWindowsErrors.Tuple(error);
                }
                Term[] modes = Cons.Items(arguments[1]).ToArray();
                if (Has(LocalFileNames.Directory))
                    return OpenDirectory(context, path, remember);
                if (Directory.Exists(path))
                {
                    return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.IsDirectory);
                }

                bool Has(string name) => modes.Any(term => term is Atom atom && atom.Name == name);
                bool write = Has(PrimFileBuiltinNames.WriteMode) || Has(PrimFileBuiltinNames.AppendMode) || Has(PrimFileBuiltinNames.ExclusiveMode);
                bool read = Has(PrimFileBuiltinNames.ReadMode) || !write;
                FileAccess access = read && write ? FileAccess.ReadWrite : write ? FileAccess.Write : FileAccess.Read;
                FileMode mode = Has(PrimFileBuiltinNames.ExclusiveMode) ? FileMode.CreateNew : read && !write ? FileMode.Open
                    : Has(PrimFileBuiltinNames.AppendMode) || read ? FileMode.OpenOrCreate : FileMode.Create;
                var stream = new FileStream(
                    path,
                    mode,
                    access,
                    FileShare.ReadWrite | FileShare.Delete,
                    bufferSize: 1,
                    options: Has(PrimFilePosixNames.SyncMode) ? FileOptions.WriteThrough : FileOptions.None
                );
                var resource = new PrimFileDataResource(stream, path, Has(PrimFileBuiltinNames.AppendMode));
                runtime.RegisterRawFile(context, resource);
                remember?.Invoke(resource);

                return PrimFileWindowsErrors.Ok(runtime.ReferenceResources.CreateFile(resource));
            }
            if (arguments[0] is not ReferenceTerm reference)
            {
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
            using var lease = runtime.ReferenceResources.AcquireFile(reference);
            if (lease is null)
            {
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
            var file = lease.Value;
            lock (file.Gate)
            {
                if (file.Closed || file.IsClosing)
                {
                    return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);
                }
                if (!OperatingSystem.IsWindows()) return PrimFilePosixOperations.Storage(file, operation, arguments);
                if (file.IsDirectory && operation is PrimFileBuiltinNames.Read or PrimFileBuiltinNames.Pread or PrimFileBuiltinNames.Indirect)
                    return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);
                var stream = file.Stream;
                switch (operation)
                {
                    case PrimFileBuiltinNames.Close:
                    case PrimFileBuiltinNames.DelayedClose:
                        file.Dispose();

                        return Term.A(CommonAtomNames.Ok);
                    case PrimFileBuiltinNames.Seek:
                        long offset = Long(arguments[2]);
                        SeekOrigin origin = arguments[1] switch
                        {
                            Atom { Name: PrimFileBuiltinNames.Beginning } => SeekOrigin.Begin,
                            Atom { Name: PrimFileBuiltinNames.Current } => SeekOrigin.Current,
                            Atom { Name: PrimFileBuiltinNames.EndOfFile } => SeekOrigin.End,
                            _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
                        };

                        if (offset < -(origin is SeekOrigin.Begin ? 0 : origin is SeekOrigin.Current ? stream.Position : stream.Length))
                            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);

                        return PrimFileWindowsErrors.Ok(Term.I(stream.Seek(offset, origin)));
                    case PrimFileBuiltinNames.Sync:
                        _ = Long(arguments[1]);
                        if (!stream.CanWrite)
                            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
                        stream.Flush(flushToDisk: true);

                        return Term.A(CommonAtomNames.Ok);
                    case PrimFileBuiltinNames.Truncate:
                        return RuntimeFileOperations.TruncateFile(stream);
                    case PrimFileBuiltinNames.Read:
                        return Read(stream, Size(arguments[1]));
                    case PrimFileBuiltinNames.Pread:
                        {
                            long at = Long(arguments[1]);
                            int count = Size(arguments[2]);

                            return ReadAt(stream, at, count);
                        }
                    case PrimFileBuiltinNames.Write:
                    case PrimFileBuiltinNames.Pwrite:
                        {
                            bool positioned = operation == PrimFileBuiltinNames.Pwrite;
                            long at = positioned ? Long(arguments[1]) : 0;
                            if (at < 0) return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);
                            bool seeking = positioned;
                            foreach (BitString bytes in ErlangIoData.Segments(arguments[positioned ? 2 : 1], false, false))
                            {
                                if (bytes.BitLength == 0) continue;
                                if (!stream.CanWrite) return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
                                if (seeking)
                                {
                                    stream.Position = at;
                                    seeking = false;
                                }
                                if (file.Append && !positioned)
                                {
                                    int error = PrimFileDataNative.Append(stream, bytes.ByteSpan);
                                    if (error != 0)
                                    {
                                        return PrimFileWindowsErrors.Last(error);
                                    }
                                }
                                else
                                {
                                    stream.Write(bytes.ByteSpan);
                                }
                            }

                            return Term.A(CommonAtomNames.Ok);


                        }
                    case PrimFileBuiltinNames.Indirect:
                        {
                            long pointer = Long(arguments[1]);
                            long max = Long(arguments[2]);
                            if (pointer < 0 || max >= PrimFileStorageLayout.MaximumIndirectReadBytes)
                            {
                                return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);
                            }
                            var first = ReadAt(stream, pointer, PrimFileStorageLayout.IndirectHeaderBytes);
                            if (first is not TupleTerm { Items: [Atom { Name: CommonAtomNames.Ok }, BitString header] })
                                return first;
                            if (header.ByteSpan.Length != PrimFileStorageLayout.IndirectHeaderBytes)
                                return Term.A(PrimFileBuiltinNames.EndOfFile);
                            uint size = BinaryPrimitives.ReadUInt32BigEndian(header.ByteSpan);
                            uint address = BinaryPrimitives.ReadUInt32BigEndian(header.ByteSpan[PrimFileStorageLayout.IndirectPointerOffset..]);
                            if (size > max) return Term.A(PrimFileBuiltinNames.EndOfFile);
                            var data = ReadAt(stream, address, checked((int)size));
                            if (data is TupleTerm { Items: [Atom { Name: CommonAtomNames.Error }, _] }) return data;
                            Term payload = data is TupleTerm pair ? pair.Items[1] : data;

                            return PrimFileWindowsErrors.Ok(Term.Tuple(Term.I(size), Term.I(address), payload));
                        }
                    case PrimFileBuiltinNames.HandleInfo:
                        return PrimFileWindowsInfo.ReadHandle(stream.SafeFileHandle, file.Path, context.Cancellation);
                    case PrimFileBuiltinNames.Handle:
                        return new BitString(BitConverter.GetBytes(stream.SafeFileHandle.DangerousGetHandle().ToInt64()));
                    default: throw new ErlangException(ErlangErrorReasons.BadArgument);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OverflowException)
        {
            return PrimFileWindowsErrors.Tuple(error is UnauthorizedAccessException ? PrimFileWindowsNames.Denied
                : error is ArgumentException or OverflowException ? PrimFileWindowsNames.Invalid
                : error is NotSupportedException ? PrimFileWindowsErrors.BadDescriptor
                : PrimFileWindowsErrors.Map(error.HResult & PrimFileBuiltinNames.Win32ErrorCodeMask));
        }
    }

    private static Term OpenDirectory(ProcessContext context, string path, Action<PrimFileDataResource>? remember)
    {
        var handle = PrimFileWindowsNative.Open(
            path,
            PrimFileWindowsNames.GenericRead,
            PrimFileWindowsNames.ShareAll,
            IntPtr.Zero,
            PrimFileWindowsNames.OpenExisting,
            PrimFileWindowsNames.BackupSemantics,
            IntPtr.Zero
        );
        int error = Marshal.GetLastPInvokeError();
        try
        {
            if (handle.IsInvalid) return PrimFileWindowsErrors.Last(error);
            if (!PrimFileWindowsNative.Information(handle, out var info))
                return PrimFileWindowsErrors.Last(Marshal.GetLastPInvokeError());
            if ((info.Attributes & PrimFileWindowsNames.DirectoryAttribute) == 0)
                return PrimFileWindowsErrors.Tuple(PrimFileWindowsErrors.NotDirectory);
            var stream = new FileStream(
                handle,
                FileAccess.Read,
                1,
                false
            );
            var resource = new PrimFileDataResource(stream, path, false) { IsDirectory = true };
            handle = null;
            context.Runtime.RegisterRawFile(context, resource);
            remember?.Invoke(resource);

            return PrimFileWindowsErrors.Ok(context.Runtime.ReferenceResources.CreateFile(resource));
        }
        finally
        {
            handle?.Dispose();
        }
    }

    private static long Long(Term term) => term is Integer value && value.Value >= long.MinValue && value.Value <= long.MaxValue
        ? (long)value.Value : throw new ErlangException(ErlangErrorReasons.BadArgument);

    private static int Size(Term term)
    {
        long value = Long(term);
        if (value < 0 || value > int.MaxValue)
        {
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }

        return (int)value;
    }

    // The synchronous Win32 handle advances after a successful OVERLAPPED
    // read, retaining its old cursor on EOF. An indirect read uses it twice.
    private static Term ReadAt(FileStream stream, long offset, int count)
    {
        if (offset < 0) return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Invalid);
        if (!stream.CanRead) return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
        if (count == 0 || offset >= stream.Length) return Term.A(PrimFileBuiltinNames.EndOfFile);
        stream.Position = offset;

        return Read(stream, count);
    }

    private static Term Read(FileStream stream, int count)
    {
        if (!stream.CanRead)
        {
            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.Denied);
        }
        if (stream.CanSeek)
            count = (int)Math.Min(count, Math.Max(0, stream.Length - stream.Position));
        if (count > int.MaxValue / BitStringLayout.BitsPerByte)
            return PrimFileWindowsErrors.Tuple(PrimFileWindowsNames.NoMemory);
        var bytes = new byte[count];
        int read = stream.ReadAtLeast(bytes, count, throwOnEndOfStream: false);
        if (read == 0)
        {
            return Term.A(PrimFileBuiltinNames.EndOfFile);
        }

        return PrimFileWindowsErrors.Ok(new BitString(bytes.AsSpan(0, read)));
    }
}
