// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 erts/preloaded/src/prim_file.erl.
// Copyright Ericsson AB 2000-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.LocalFileNames;

namespace Erlang;

internal sealed partial class ManagedPrimFile(ProcessContext context, bool writable)
{
    private readonly record struct DescriptorData(Term Handle, Term? Buffer, Term? Ahead);

    internal static void Register(ModuleRegistry registry, bool writable)
    {
        (string Name, int Arity)[] signatures = [.. Paths, .. Operations, (Open, 2), (ReadInfo, 1), (Copy, 3)];
        registry.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in signatures)
                target.RegisterReviewedManagedLibrary789(
                    Module,
                    name,
                    arity,
                    (context, args) => new ManagedPrimFile(context, writable).Invoke(name, args)
                );
        });
    }

    private static Term Failure(string name) => Term.Tuple(Term.A(Error), Term.A(name));

    private static Term Success(Term value) => Term.Tuple(Term.A(Ok), value);

    private Term Storage(string operation, params Term[] args) => PrimFileStorage.Invoke(context, operation, args);

    private ValueTask<Term> BufferCall(string operation, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            LocalFileNames.Buffer,
            operation,
            args
        );

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        try
        {
            if (name == Open) return await OpenFile(args[0], args[1]);
            if (Paths.Contains((name, args.Count))) return await PathOperation(name, args);
            if (name == Copy)
                return await context.Runtime.Modules.Call(
                    context,
                    FileNameEncodingNames.Module,
                    CopyOpened,
                    args[0],
                    args[1],
                    args[2]
                );
            var data = GetData(args[0]);
            if (!writable && name is Write or Pwrite or Truncate or Allocate) return Failure(Denied);
            switch (name)
            {
                case Close:
                    return Storage(PrimFileBuiltinNames.Close, data.Handle);
                case Read:
                    return await ReadBytes(data, args[1]);
                case ReadLine:
                    return await ReadNextLine(data);
                case Write:
                case Truncate:
                    if (data.Buffer is { } buffer && await Size(buffer) != 0)
                        _ = await Position(data, Term.A(PrimFileBuiltinNames.Current));

                    return name == Truncate ? Storage(PrimFileBuiltinNames.Truncate, data.Handle)
                        : Storage(PrimFileBuiltinNames.Write, data.Handle, ErlangIoData.Iovec(args[1]));
                case Sync:
                case DataSync:
                    return Storage(PrimFileBuiltinNames.Sync, data.Handle, Term.I(name == Sync ? 0 : 1));
                case Seek:
                    return await Position(data, args[1]);
                case Pread:
                case Pwrite:
                    return await Positioned(data, name == Pwrite, args);
                case ReadInfo:
                    return await PrimFileMetadata.Read(context, name,
                        args.Count == 1 ? [data.Handle] : [data.Handle, args[1]]);
                case Indirect:
                    return Storage(
                        PrimFileBuiltinNames.Indirect,
                        data.Handle,
                        args[1],
                        args[2] is Atom ? Term.I(int.MaxValue) : args[2]
                    );
                case Allocate:
                case Advise:
                    return Advice(data.Handle, name, args);
                default:
                    throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
            }
        }
        catch (ErlangException error) when (error.ExceptionClass == Error && (name == ReadInfo || error.Reason is Atom { Name: Bad }))
        {
            return Failure(Bad);
        }
    }

    private Term Advice(Term handle, string name, IReadOnlyList<Term> args)
    {
        if (handle is not ReferenceTerm reference) return Failure(Bad);
        using var lease = context.Runtime.ReferenceResources.AcquireFile(reference);
        if (lease is null) return Failure(Bad);
        if (lease.Value.IsClosing) return Failure(Invalid);
        if (!OperatingSystem.IsWindows())
            throw new NotSupportedException(UnsupportedAdvice);
        if (args[1] is not Integer offset || args[2] is not Integer length)
            return Failure(Bad);
        if (offset.Value < 0 || length.Value < 0 || offset.Value > long.MaxValue || length.Value > long.MaxValue)
            return Failure(Invalid);
        if (name == Advise && args[3] is not Atom { Name: "normal" or "random" or "sequential" or "will_need" or "dont_need" or "no_reuse" })
            return Failure(Invalid);

        return name == Allocate ? Failure(Unsupported) : Term.A(Ok);
    }

    private DescriptorData GetData(Term fd)
    {
        if (fd is not TupleTerm { Items: [Atom { Name: Descriptor }, _, var payload] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        if (payload is not MapTerm data || !data.TryGet(Term.A(Owner), out var actor))
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), payload));
        if (!context.Self.Equals(actor)) throw new ErlangException(NotOwner);
        if (!data.TryGet(Term.A(Handle), out var handle))
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), payload));
        _ = data.TryGet(Term.A(Cache), out var cache);
        _ = data.TryGet(Term.A(AheadSize), out var ahead);

        return new DescriptorData(handle!, cache, ahead);
    }

    private async ValueTask<Term> OpenFile(Term name, Term modes)
    {
        bool writes = false, reads = false, explicitWrite = false;
        Term ahead = Term.I(0);
        foreach (var item in Cons.Items(modes))
        {
            switch (item)
            {
                case Atom { Name: Read }:
                    reads = true;
                    break;
                case Atom { Name: Write }:
                    writes = explicitWrite = true;
                    break;
                case Atom { Name: PrimFileBuiltinNames.AppendMode or PrimFileBuiltinNames.ExclusiveMode }:
                    writes = true;
                    break;
                case Atom { Name: ReadAhead }:
                    ahead = Term.I(DefaultAhead);
                    break;
                case TupleTerm { Items: [Atom { Name: ReadAhead }, var size] }:
                    ahead = size;
                    break;
                case Atom { Name: LocalFileNames.Directory } when !OperatingSystem.IsWindows():
                    throw new NotSupportedException(UnsupportedDirectory);
            }
        }
        if (!writable && writes) return Failure(Denied);
        var path = await new PrimFileEncodingWork(context).FilePath(name);
        var open = Storage(PrimFileBuiltinNames.Open, path, modes);
        if (open is not TupleTerm { Items: [Atom { Name: Ok }, var handle] }) return open;
        try
        {
            var fields = new Dictionary<Term, Term>
            {
                [Term.A(Handle)] = handle,
                [Term.A(Owner)] = context.Self
            };
            if (reads || !explicitWrite)
            {
                fields[Term.A(AheadSize)] = ahead;
                fields[Term.A(Cache)] = await BufferCall(PrimBufferBuiltinNames.New);
            }

            return Success(Term.Tuple(Term.A(Descriptor), Term.A(Module), new MapTerm(fields)));
        }
        catch
        {
            if (!context.Cancellation.IsCancellationRequested) _ = Storage(PrimFileBuiltinNames.Close, handle);
            throw;
        }
    }

    private async ValueTask<Term> PathOperation(string name, IReadOnlyList<Term> args)
    {
        if (name != ReadFile && !writable) return Failure(Denied);
        if (name == WriteInfo) return await PrimFileMetadata.Write(context, args);
        if (name == WriteFile)
        {
            Term modes = new Cons(Term.A(Write), new Cons(Term.A(Binary), Nil.Value));
            var opened = await OpenFile(args[0], modes);
            if (opened is not TupleTerm { Items: [Atom { Name: Ok }, var fd] }) return opened;
            try
            {
                return await Invoke(Write, [fd, args[1]]);
            }
            finally
            {
                if (!context.Cancellation.IsCancellationRequested) _ = await Invoke(Close, [fd]);
            }
        }
        var encoding = new PrimFileEncodingWork(context);
        var directory = context.Runtime.FileDirectory?.Current;
        var path = await encoding.FilePath(args[0], directory);

        return name switch
        {
            ReadFile => PrimFilePlatformOperations.ReadFile(path, context.Cancellation),
            Delete => Storage(PrimFileBuiltinNames.Delete, path),
            DelDir when directory?.IsCurrent(path) == true => Failure(Denied),
            DelDir => Storage(PrimFileBuiltinNames.RemoveDirectory, path),
            Rename => Storage(PrimFileBuiltinNames.Rename, path, await encoding.FilePath(args[1], directory)),
            _ => throw new ErlangException(ErlangErrorReasons.UndefinedFunction)
        };
    }
}
