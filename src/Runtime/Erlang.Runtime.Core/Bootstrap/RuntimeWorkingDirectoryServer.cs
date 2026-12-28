// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 file_server.erl cwd, metadata and opt-in directory clauses.
using static Erlang.WorkingDirectoryNames;

namespace Erlang;

internal static class RuntimeWorkingDirectoryServer
{
    internal static void Start(ProcessRuntime runtime, RuntimeLibraryStartupOptions options)
    {
        bool metadata = options.StartFileMetadataServer || options.StartDirectoryServer || options.StartLocalFileServer;
        var operations = options.StartDirectoryServer || options.StartLocalFileServer
            ? PrimFileDirectory.Operations(options.AllowDirectoryCreation) : Array.Empty<string>();

        bool Has(string name, string function, int arity) => runtime.LibrarySelection.Modules.Any(
            module => module.Module == name && module.Exports.Any(mfa => mfa.Name == function && mfa.Arity == arity));

        if (!Has(FileNameEncodingNames.Module, Request, 0) || !Has(FileNameEncodingNames.Module, Request, 1)
            || !Has(GenServerLibraryNames.Module, Invoke, 3) || !Has(GenLibraryNames.Module, Invoke, 4))
            throw new InvalidOperationException(MissingSupport);

        if (options.AllowWorkingDirectoryChanges && (!Has(FileNameEncodingNames.Module, Change, 1)
            || !Has(LocalFileNames.Module, Change, 1) || !Has(LocalFileNames.Module, Request, 0)
            || !Has(LocalFileNames.Module, Request, 1)))
            throw new InvalidOperationException(NeedLocalDirectory);

        if (metadata && PrimFileMetadata.Exports.Any(item =>
            !Has(PrimFileEncodingNames.ModuleName, item.Name, item.Arity)
            || !Has(FileNameEncodingNames.Module, item.Name, item.Arity)))
            throw new InvalidOperationException(PrimFileMetadata.MissingSupport);

        if (operations.Any(name => !Has(PrimFileEncodingNames.ModuleName, name, 1)
            || !Has(FileNameEncodingNames.Module, name, 1)))
            throw new InvalidOperationException(PrimFileDirectory.MissingSupport);
        if (!OperatingSystem.IsWindows())
            PrimFilePosixOperations.Admit();

        if (options.StartLocalFileServer && (!Has(IoModuleNames.Module, LocalFileNames.IoRequest, 2)
            || !Has(LocalFileNames.Server, LocalFileNames.StartLink, 3)
            || !Has(LocalFileNames.Raw, LocalFileNames.Open, 2)
            || !Has(LocalFileNames.List, LocalFileNames.Layer, 3)
            || !Has(LocalFileNames.Module, LocalFileNames.Open, 2)
            || !Has(FileNameEncodingNames.Module, LocalFileNames.CopyOpened, 3)))
            throw new InvalidOperationException(LocalFileNames.MissingSupport);
        var worker = runtime.Spawn(context => Run(
            context,
            metadata,
            operations,
            options.StartLocalFileServer
        ));
        runtime.Register(Server, worker.Pid);
    }

    private static async ValueTask<Term> Run(
        ProcessContext context,
        bool metadata,
        string[] operations,
        bool local
    )
    {
        if (local) context.TrapExits = true;
        while (true)
        {
            var message = await context.ReceiveAsync(value => value);
            if (message is not TupleTerm { Items: [Atom { Name: Call }, TupleTerm { Items: [Pid from, var tag] }, var request] })
                continue;

            var answer = request switch
            {
                Atom { Name: Request } or TupleTerm { Items: [Atom { Name: Request }] } => Read(context, null),
                TupleTerm { Items: [Atom { Name: Request }, var drive] } => Read(context, drive),
                TupleTerm { Items: [Atom { Name: PrimFileMetadata.ReadFile or PrimFileMetadata.ReadLink } name, var path] }
                    when metadata => await context.Runtime.Modules.Call(
                        context,
                        PrimFileEncodingNames.ModuleName,
                        name.Name,
                        path
                    ),
                TupleTerm { Items: [Atom { Name: PrimFileMetadata.ReadFile or PrimFileMetadata.ReadLink } optionName, var path, var options] }
                    when metadata => await context.Runtime.Modules.Call(
                        context,
                        PrimFileEncodingNames.ModuleName,
                        optionName.Name,
                        path,
                        options
                    ),
                TupleTerm { Items: [Atom operation, var path] }
                    when operations.Contains(operation.Name, StringComparer.Ordinal) =>
                        await context.Runtime.Modules.Call(
                            context,
                            PrimFileEncodingNames.ModuleName,
                            operation.Name,
                            path
                        ),
                TupleTerm localRequest when local => await LocalRequest(context, from, localRequest),
                _ => Failure(Unsupported)
            };
            context.Runtime.Send(from, Term.Tuple(tag, answer));
        }
    }

    private static async ValueTask<Term> LocalRequest(ProcessContext context, Pid from, TupleTerm request)
    {
        if (context.Runtime.FileDirectory != null && request.Items is [Atom { Name: Change }, var directory])
            return await context.Runtime.Modules.Call(
                context,
                LocalFileNames.Module,
                Change,
                directory
            );
        if (request.Items is [Atom { Name: LocalFileNames.Open }, var name, var modes])
        {
            if (modes is not Cons and not Nil) return Failure(LocalFileNames.Invalid);

            return await context.Runtime.Modules.Call(
                context,
                LocalFileNames.Server,
                LocalFileNames.StartLink,
                from,
                name,
                modes
            );
        }
        if (request.Items is [Atom { Name: LocalFileNames.Copy }, var source, var read, var target, var write, var length])
            return await Copy(
                context,
                source,
                read,
                target,
                write,
                length
            );
        if (request.Items is [Atom operation, ..]
            && LocalFileNames.Paths.Contains((operation.Name, request.Items.Count - 1)))
            return await context.Runtime.Modules.Call(
                context,
                LocalFileNames.Module,
                operation.Name,
                request.Items.Skip(1).ToArray()
            );

        return Failure(Unsupported);
    }

    private static async ValueTask<Term> Copy(
        ProcessContext context,
        Term source,
        Term read,
        Term target,
        Term write,
        Term length
    )
    {
        ValueTask<Term> Call(string name, params Term[] args)
            => context.Runtime.Modules.Call(
                context,
                LocalFileNames.Module,
                name,
                args
            );

        Term Modes(string access, Term tail) => new Cons(Term.A(access), new Cons(Term.A(LocalFileNames.Binary), tail));
        var input = await Call(LocalFileNames.Open, source, Modes(LocalFileNames.Read, read));
        if (input is not TupleTerm { Items: [Atom { Name: Success }, var first] }) return input;
        try
        {
            var output = await Call(LocalFileNames.Open, target, Modes(LocalFileNames.Write, write));
            if (output is not TupleTerm { Items: [Atom { Name: Success }, var second] }) return output;
            try
            {
                return await Call(
                    LocalFileNames.Copy,
                    first,
                    second,
                    length
                );
            }
            finally
            {
                if (!context.Cancellation.IsCancellationRequested) _ = await Call(LocalFileNames.Close, second);
            }
        }
        finally
        {
            if (!context.Cancellation.IsCancellationRequested) _ = await Call(LocalFileNames.Close, first);
        }
    }

    internal static Term Read(ProcessContext context, Term? drive)
    {
        var location = context.Runtime.FileDirectory?.Current;
        Term result;
        if (drive is null)
            result = location?.Read(null, context.Cancellation) ?? PrimFilePlatformOperations.GetCwd(context.Cancellation);
        else
        {
            if (drive is not Cons)
                return Failure(ErlangErrorReasons.BadArgument);
            if (drive is not Cons { Head: Integer letter, Tail: Cons { Head: Integer colon, Tail: Nil } }
                || colon.Value != ':' || letter.Value < 'A' || letter.Value > 'z')
                return Failure(BadDrive);
            int index = (int)letter.Value;
            if (index is > 'Z' and < 'a')
                return Failure(BadDrive);
            if (!OperatingSystem.IsWindows())
                return Failure(Unsupported);
            result = location?.Read((char)index, context.Cancellation)
                ?? PrimFileWindowsOperations.GetDeviceCwd((char)index, context.Cancellation);
        }

        if (result is not TupleTerm { Items: [Atom { Name: Success }, BitString bytes] })
            return result;

        var encoding = OperatingSystem.IsWindows() ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8;

        return Term.Tuple(Term.A(Success), Term.String(encoding.GetString(bytes.ToArray())));
    }

    private static Term Failure(string reason) => Term.Tuple(Term.A(Error), Term.A(reason));
}
