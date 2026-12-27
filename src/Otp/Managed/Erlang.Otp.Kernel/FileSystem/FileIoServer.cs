// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/kernel/src/file_io_server.erl.
// Copyright Ericsson AB 2000-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.FileIoNames;

namespace Erlang;

internal sealed partial class FileIoServer(ProcessContext context)
{
    private TupleTerm handle = null!;
    private bool binary;
    private Term encoding = Term.A(FileProtocol.Latin1);
    private ReadOnlyMemory<byte> pending;
    private Term? stop;

    internal static void Register(ModuleRegistry registry)
    {
        registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var name in new[] { LocalFileNames.Start, LocalFileNames.StartLink })
                target.RegisterReviewedManagedLibrary789(
                    LocalFileNames.Server,
                    name,
                    3,
                    (caller, args) => Start(caller, args, name == LocalFileNames.StartLink)
                );
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Server,
                Count,
                3,
                (caller, args) => CountAndFind(
                    caller,
                    args[0],
                    args[1],
                    args[2]
                )
            );
        }));
    }

    private static Term Failed(Term reason) => Term.Tuple(Term.A(FileProtocol.Error), reason);

    private static Term Failure(string reason) => Failed(Term.A(reason));

    private static Term Success(Term value) => Term.Tuple(Term.A(FileProtocol.Ok), value);

    private static Term Ok => Term.A(FileProtocol.Ok);

    private static async ValueTask<Term> Start(ProcessContext caller, IReadOnlyList<Term> args, bool linked)
    {
        if (args[0] is not Pid owner || args[1] is not (Cons or Nil or BitString { IsBinary: true }) || args[2] is not Cons and not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var runtime = caller.Runtime;
        var tag = runtime.MakeReference();
        // The child must adopt the name and option terms on its own heap.
        // A CLR closure would retain guest values from the caller.
        var entry = new FunctionTerm(
            5,
            static (child, values) =>
            new FileIoServer((ProcessContext)child).Run(
                (Pid)values[0],
                (Pid)values[1],
                (ReferenceTerm)values[2],
                values[3],
                values[4]
            )
        );
        var (server, reference) = runtime.SpawnMonitor(caller,
            RuntimeVmSpawnInput.Callback641(entry, [caller.Self, owner, tag, args[1], args[2]]), linked);
        var reply = await caller.ReceiveAsync(value => value switch
        {
            TupleTerm { Items: [var key, var result] } when key.Equals(tag) => result,
            TupleTerm { Items: [Atom { Name: FileProtocol.Down }, var monitor, _, _, var reason] }
                when monitor.Equals(reference) => Failed(reason),
            _ => null
        });
        if (reply is not Atom { Name: FileProtocol.Ok })
        {
            runtime.Demonitor(caller, reference, flush: true);

            return reply!;
        }
        runtime.Demonitor(caller, reference);
        var down = await caller.ReceiveAsync(
            value =>
            value is TupleTerm { Items: [Atom { Name: FileProtocol.Down }, var monitor, _, _, var reason] }
                && monitor.Equals(reference) ? Failed(reason) : null,
            TimeSpan.Zero
        );

        return down ?? Success(server.Pid);
    }

    private async ValueTask<Term> Run(
        Pid parent,
        Pid owner,
        ReferenceTerm tag,
        Term name,
        Term modes
    )
    {
        var runtime = context.Runtime;
        Term opened;
        try
        {
            var options = ParseModes(modes);
            opened = options == null ? Failure(ErlangErrorReasons.BadArgument)
                : await runtime.Modules.Call(
                    context,
                    LocalFileNames.Raw,
                    FileFunctionNames.Open,
                    name,
                    options
                );
        }
        catch (NotSupportedException)
        {
            opened = Failure(FileProtocol.Enotsup);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            opened = Failed(error.Reason);
        }
        if (opened is not TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, TupleTerm fd] })
        {
            runtime.Send(parent, Term.Tuple(tag, opened));
            throw new ErlangException(((TupleTerm)opened).Items[1], ErlangExceptionClasses.Exit);
        }
        handle = fd;
        var monitor = runtime.Monitor(context, owner);
        runtime.Send(parent, Term.Tuple(tag, Ok));
        while (true)
        {
            var message = await context.ReceiveAsync(value => value);
            if (message is TupleTerm { Items: [Atom { Name: FileProtocol.Down }, var key, _, _, var reason] }
                && key.Equals(monitor))
                throw new ErlangException(reason, ErlangExceptionClasses.Exit);
            if (message is not TupleTerm
                {
                    Items: [Atom { Name: FileProtocol.FileRequest or IoRequest } type,
                Pid from, var replyAs, var command]
                }) continue;
            bool io = type.Name == IoRequest;
            var answer = io ? await CharacterRequest(command) : await FileRequest(command);
            runtime.Send(from, Term.Tuple(Term.A(io ? IoReply : FileProtocol.FileReply), replyAs, answer));
            if (stop != null)
            {
                if (stop is Atom { Name: Normal }) return Nil.Value;
                throw new ErlangException(stop, ErlangExceptionClasses.Exit);
            }
        }
    }

    private static Term? ValidEncoding(Term value) => value switch
    {
        Atom { Name: FileProtocol.Latin1 } => value,
        Atom { Name: FileProtocol.Utf8 or Unicode } => Term.A(Unicode),
        Atom { Name: Utf16 or Utf32 } => Term.Tuple(value, Term.A(Big)),
        TupleTerm { Items: [Atom { Name: Utf16 or Utf32 }, Atom { Name: Big or Little }] } => value,
        _ => null
    };

    private Term? ParseModes(Term requested)
    {
        var modes = new List<Term>();
        bool ahead = false;
        foreach (var mode in Cons.Items(requested))
        {
            if (mode is Atom { Name: FileProtocol.Latin1 or Unicode }) encoding = mode;
            else if (mode is TupleTerm { Items: [Atom { Name: Encoding }, var type] })
            {
                var valid = ValidEncoding(type);
                if (valid == null) return null;
                encoding = valid;
            }
            else
            {
                if (mode is Atom { Name: FileProtocol.Binary }) binary = true;
                if (mode is Atom { Name: LocalFileNames.ReadAhead or FileProtocol.Write or PrimFileBuiltinNames.AppendMode or PrimFileBuiltinNames.ExclusiveMode }
                    or TupleTerm { Items: [Atom { Name: LocalFileNames.ReadAhead }, _] }) ahead = true;
                modes.Add(mode);
            }
        }
        if (!binary)
        {
            modes.Insert(0, Term.A(FileProtocol.Binary));
            if (!ahead) modes.Insert(0, Term.Tuple(Term.A(LocalFileNames.ReadAhead), Term.I(DefaultAhead)));
        }

        return new Cons(Term.A(FileProtocol.Raw), Cons.From(modes));
    }

    private ValueTask<Term> Call(string function, params Term[] args) => context.Runtime.Modules.Call(
        context,
        ((Atom)handle.Items[1]).Name,
        function,
        [handle, .. args]
    );

    private Term StopOnError(Term reply)
    {
        if (reply is TupleTerm { Items: [Atom { Name: FileProtocol.Error }, var reason] }) stop = reason;

        return reply;
    }

    private async ValueTask<Term> Position(Term requested)
    {
        if (requested is Atom { Name: FileProtocol.Cur })
            requested = Term.Tuple(requested, Term.I(-pending.Length));
        else if (requested is TupleTerm { Items: [Atom { Name: FileProtocol.Cur } cur, var offset] })
            requested = Term.Tuple(cur, ErlangOperatorValues.Binary(
                ErlangOperators.Minus,
                offset,
                Term.I(pending.Length),
                context
            ));
        var result = await Call(FileFunctionNames.Position, requested);
        if (result is TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, _] }) pending = default;

        return result;
    }

    private async ValueTask<Term> FileRequest(Term command)
    {
        switch (command)
        {
            case Atom { Name: FileFunctionNames.Close }:
                stop = Term.A(Normal);

                return StopOnError(await Call(FileFunctionNames.Close));
            case Atom { Name: FileFunctionNames.Truncate }:
                pending = default;

                return StopOnError(await Call(FileFunctionNames.Truncate));
            case Atom { Name: FileFunctionNames.Datasync or FileFunctionNames.Sync } atom:
                return StopOnError(await Call(atom.Name));
            case TupleTerm { Items: [Atom { Name: FileFunctionNames.Position }, var at] }:
                return await Position(at);
            case TupleTerm { Items: [Atom { Name: FileProtocol.ReadHandleInfo }, var options] }:
                return StopOnError(await Call(FileProtocol.ReadHandleInfo, options));
            case TupleTerm { Items: [Atom { Name: FileFunctionNames.Advise }, var offset, var length, var advice] }:
                return StopOnError(await Call(
                    FileFunctionNames.Advise,
                    offset,
                    length,
                    advice
                ));
            case TupleTerm { Items: [Atom { Name: FileFunctionNames.Allocate }, var offset, var length] }:
                return await Call(FileFunctionNames.Allocate, offset, length);
            case TupleTerm { Items: [Atom { Name: FileFunctionNames.Pread or FileFunctionNames.Pwrite } operation, var position, var value] }:
                bool read = operation.Name == FileFunctionNames.Pread;
                bool current = position is Atom { Name: FileProtocol.Cur }
                    || position is TupleTerm { Items: [Atom { Name: FileProtocol.Cur }, Integer number] } && number.Value.IsZero;
                if (!current || !read && pending.Length > 0)
                {
                    var seek = await Position(position);
                    if (seek is TupleTerm { Items: [Atom { Name: FileProtocol.Error }, _] }) return seek;
                }
                if (!read) return await Put(value, Term.A(FileProtocol.Latin1));
                var answer = await Get(value, Term.A(FileProtocol.Latin1));

                return answer is BitString or Cons or Nil ? Success(answer) : answer;
            default:
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
    }
}
