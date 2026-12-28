// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate,delayed}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;

namespace Erlang;

// The two raw file layers use the same gen_statem call protocol. Each
// worker opens its own child descriptor and authenticates the first call.
internal abstract class RawFileLayer(ProcessContext caller)
{
    protected readonly ProcessContext context = caller;

    protected abstract Term Server(Term descriptor);

    protected abstract ValueTask<Term> Enqueue(Term descriptor, Term vector);

    protected abstract ValueTask<Term> Accept(Term from, Term handle, Term data);

    protected ValueTask<Term> Call(string module, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            arguments
        );

    protected ValueTask<Term> Gen(string function, params Term[] arguments)
        => Call(GenStatemLibraryNames.Module, function, arguments);

    protected ValueTask<Term> Prim(string function, params Term[] arguments)
        => Call(F.Buffer, function, arguments);

    protected static Term Failure(string reason) => Term.Tuple(Term.A(F.Error), Term.A(reason));

    protected static Term? Lookup(Term data, string key)
        => data is MapTerm map && map.TryGet(Term.A(key), out var result) ? result : null;

    protected static Term Get(Term data, string key)
        => Lookup(data, key) ?? throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), data));

    protected static MapTerm Updated(Term data, string key, Term value)
    {
        var fields = ((MapTerm)data).Entries.ToDictionary(item => item.Key, item => item.Value);
        fields[Term.A(key)] = value;

        return new MapTerm(fields);
    }

    protected static Term Replies(Term from, Term result)
        => Term.List(Term.Tuple(Term.A(Reply), from, result));

    protected static Term StopWithReply(Term from, Term result)
        => Term.Tuple(Term.A(StopReply), Term.A(Normal), Replies(from, result));

    protected async ValueTask<(Term Result, Term? Server)> OpenWorker(string module, IReadOnlyList<Term> args)
    {
        var token = context.Runtime.MakeReference();
        var init = Term.Tuple(context.Self, token, args[2]);
        var started = await Gen(
            F.Start,
            Term.A(module),
            init,
            Nil.Value
        );
        if (started is not TupleTerm { Items: [Atom { Name: F.Ok }, var pid] }) return (started, null);
        var request = Term.Tuple(
            Term.A(OpenMessage),
            token,
            args[0],
            args[1]
        );

        var response = await Gen(
            FileProtocol.Call,
            pid,
            request,
            Term.A(FileProtocol.Infinity)
        );

        return (response, pid);
    }

    protected async ValueTask<Term> OpenRequested(
        Term kind,
        Term message,
        Term data,
        string? selector = null
    )
    {
        if (kind is not TupleTerm { Items: [Atom { Name: FileProtocol.Call }, var from] }
            || message is not TupleTerm { Items: [Atom { Name: OpenMessage }, var token, var filename, var modes] }
            || !token.Equals(Lookup(data, Secret)) || selector != null && Lookup(data, selector) == null)
            return Term.Tuple(Term.A(KeepData), Term.List(Term.A(Postpone)));
        var response = await Call(
            F.Raw,
            F.Open,
            filename,
            modes
        );
        if (response is not TupleTerm { Items: [Atom { Name: F.Ok }, var handle] })
            return StopWithReply(from, response);

        return await Accept(from, handle, data);
    }

    protected async ValueTask<Term> Forward(Term descriptor, Term message)
    {
        var pid = Server(descriptor);
        try
        {
            return await Gen(
                FileProtocol.Call,
                pid,
                message,
                Term.A(FileProtocol.Infinity)
            );
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Exit
            && error.Reason is TupleTerm { Items: [Atom { Name: Normal or NoProc }, _] })
        {
            return Failure(F.Invalid);
        }
    }

    protected ValueTask<Term> Vector(Term input)
        => Call(FileProtocol.Erlang, ErlangDataBifNames.IolistToIovec, input);

    protected async ValueTask<Term> WriteRequest(string name, IReadOnlyList<Term> args)
    {
        try
        {
            if (name == F.Write) return await Enqueue(args[0], await Vector(args[1]));
            if (args.Count == 3)
                return await Forward(args[0], Term.List(Term.A(F.Pwrite), args[1], await Vector(args[2])));
            var writes = new List<Term>();
            var rest = args[1];
            while (rest is Cons item)
            {
                if (item.Head is TupleTerm { Items: [var offset, var bytes] })
                    writes.Add(Term.Tuple(offset, await Vector(bytes)));
                rest = item.Tail;
            }
            if (rest is not Nil)
                throw new ErlangException(Term.Tuple(Term.A(BadGenerator), rest));

            return await Forward(args[0], Term.List(Term.A(F.Pwrite), Cons.From(writes)));
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
            && error.Reason is Atom { Name: F.Bad })
        {
            return Failure(F.Bad);
        }
    }

    protected ValueTask<Term> Dispatch(Term data, Term command)
    {
        if (command is not Cons item) throw new ErlangException(ErlangErrorReasons.FunctionClause);
        if (item.Head is not Atom operation) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return Device(Get(data, F.Handle), operation.Name, Cons.Items(item.Tail));
    }

    protected ValueTask<Term> Device(Term handle, string operation, IEnumerable<Term> args)
    {
        if (handle is not TupleTerm { Items: [Atom { Name: F.Descriptor }, Atom module, _] })
            throw new ErlangException(Term.Tuple(Term.A(BadRecord), handle));

        return Call(module.Name, operation, [handle, .. args]);
    }
}
