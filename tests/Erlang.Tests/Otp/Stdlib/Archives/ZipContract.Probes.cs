using static Erlang.Tests.ZipContractNames;

namespace Erlang.Tests;

internal sealed partial class ZipContract
{
    private static Term InMemory => Term.List(Term.A(Memory));

    private static Term Unwrap(Term result)
        => result is TupleTerm { Items: [Atom { Name: Ok }, var value] } ? value : throw new InvalidDataException($"{Failure} {result}");

    private async ValueTask<Term> Probe(string group, Term key)
    {
        if (group is Direct or Create or List or Extract)
        {
            var pair = ((TupleTerm)key).Items;
            var args = Cons.Items(pair[1]).Select(arg => arg is Atom { Name: Sample } ? sample : arg).ToArray();

            return await Call(((Atom)pair[0]).Name, args);
        }
        if (group == Headers)
        {
            var archive = ((TupleTerm)key).Items[1];

            return Term.Tuple(await Observe(() => Call(ListDir, archive)), await Observe(() => Call(Unzip, archive, InMemory)));
        }
        if (group == Callbacks)
        {
            var handle = (Pid)Unwrap(await Call(Open, sample, InMemory));
            var state = await State(handle);
            Require(await Call(Close, handle) is Atom { Name: Ok });

            return await Apply(state.Items[4], ((TupleTerm)key).Items.ToArray());
        }
        var kind = ((Atom)key).Name;

        return group switch
        {
            Filter => await Filtered(kind),
            Fold => await Folded(kind),
            Server => await Serve(kind),
            Disk => await FromDisk(kind),
            Device => await Output(kind),
            _ => throw new InvalidDataException(Failure)
        };
    }

    private async ValueTask<Term> Filtered(string kind)
    {
        Term visits = Nil.Value;
        var function = new FunctionTerm(
            1,
            (_, args) =>
        {
            var entry = (TupleTerm)args[0];
            var info = (TupleTerm)entry.Items[2];
            visits = new Cons(entry.Items[1], visits);
            string result = kind switch
            {
                None => False,
                Regular when info.Items[2] is not Atom { Name: Regular } => False,
                Nonempty when ((Integer)info.Items[1]).Value == 0 => False,
                NotBoolean => Other,
                Throw => throw new ErlangException(Term.A(Thrown), ErlangExceptionClasses.Throw),
                Exit => throw new ErlangException(Term.A(Stopped), ErlangExceptionClasses.Exit),
                Error => throw new ErlangException(ErlangErrorReasons.BadArgument),
                _ => True
            };

            return ValueTask.FromResult<Term>(Term.A(result));
        }
        );
        var filter = Term.Tuple(Term.A(FileFilter), function);
        var options = kind switch
        {
            Reverse => Term.List(filter, Term.Tuple(Term.A(FileList), Term.List(Term.String(First)))),
            Stopped => Term.List(Term.Tuple(Term.A(FileList), Nil.Value), filter),
            _ => Term.List(filter)
        };
        var value = await Observe(() => Call(Unzip, sample, new Cons(Term.A(Memory), options)));
        if (kind == Error && value is TupleTerm { Items: [Atom { Name: Caught }, var reason, _] })
            value = Term.Tuple(Term.A(Caught), reason);

        return Term.Tuple(value, visits);
    }

    private ValueTask<Term> Folded(string kind)
    {
        var callback = new FunctionTerm(
            4,
            async (_, args) =>
        {
            var name = args[0];
            switch (kind)
            {
                case Stop:
                    throw new ErlangException(Term.A(Complete), ErlangExceptionClasses.Throw);
                case Throw:
                    throw new ErlangException(Term.Tuple(Term.A(Stopped), name), ErlangExceptionClasses.Throw);
                case Exit:
                    throw new ErlangException(Term.A(Failed), ErlangExceptionClasses.Exit);
                case Error:
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
            var record = Term.Tuple(
                name,
                await Shape(args[1]),
                await Apply(args[1]),
                await Shape(args[2]),
                await Apply(args[2]),
                await Apply(args[2])
            );

            return new Cons(record, args[3]);
        }
        );
        Term source = kind switch
        {
            TupleCase => Term.Tuple(Term.String(SampleFile), sample),
            Nested => Term.Tuple(Term.A(Outer), Term.Tuple(Term.A(Inner), sample)),
            Corrupt => new BitString(new byte[32]),
            _ => sample
        };

        return Call(
            Foldl,
            callback,
            Nil.Value,
            source
        );
    }

    private async ValueTask<TupleTerm> State(Pid server)
    {
        context.Runtime.Send(server, Term.Tuple(context.Self, Term.A(GetState)));

        return (await context.ReceiveAsync(message =>
            message is TupleTerm { Items: [var from, TupleTerm state] } && from.Equals(server) ? state : null))!;
    }

    private async ValueTask<Term> Serve(string kind)
    {
        switch (kind)
        {
            case Original:
                var original = (Pid)Unwrap(await Call(Open, sample));

                return Term.Tuple(await Call(ListDirectory, original), await Call(Close, original));
            case Invalid:
                return await Call(Open, sample, Term.List(Term.A(Bad)));
            case Malformed:
                return await Call(Open, new BitString(new byte[32]), InMemory);
            case Owner:
                var handle = (Pid)Unwrap(await Call(Open, sample, InMemory));
                var other = context.Runtime.Spawn(async caller =>
                {
                    var answer = await caller.Runtime.Modules.Call(
                        caller,
                        Module,
                        Get,
                        Term.String(First),
                        handle
                    );
                    caller.Runtime.Send(context.Self, Term.Tuple(caller.Self, answer));

                    return Nil.Value;
                });
                var reply = await context.ReceiveAsync(message =>
                    message is TupleTerm { Items: [var from, var value] } && from.Equals(other.Pid) ? value : null);

                return Term.Tuple(reply!, await Call(Close, handle));
        }
        var options = kind == Memory ? InMemory : Term.List(Term.A(Memory), Term.A(kind));
        var server = (Pid)Unwrap(await Call(Open, sample, options));
        var fields = (await State(server)).Items;
        var input = (TupleTerm)fields[3];
        Require(input.Items[1].Equals(sample));
        var monitor = context.Runtime.Monitor(context, server);
        var state = Term.Tuple(
            fields[1],
            fields[2],
            input.Items[0],
            await Shape(fields[4]),
            await Shape(fields[5]),
            Term.A(fields[6] is ReferenceTerm ? True : False),
            fields[7],
            fields[8],
            fields[9]
        );
        var result = Term.Tuple(
            state,
            await Call(ListDirectory, server),
            await Call(Get, server),
            await Call(Get, Term.String(First), server),
            await Call(Get, Term.String(Folder), server),
            await Call(Get, Term.String(Missing), server),
            await Call(Get, Term.String(Decomposed), server),
            await Call(GetCrc, Term.String(First), server),
            await Call(Close, server)
        );
        var reason = await context.ReceiveAsync(message =>
            message is TupleTerm { Items: [Atom { Name: Down }, var reference, _, _, var exit] }
                && reference.Equals(monitor) ? exit : null);

        return Term.Tuple(result, reason!);
    }

    private async ValueTask<Term> FromDisk(string kind)
    {
        var root = System.IO.Directory.CreateTempSubdirectory(Root);
        var path = Path.Combine(root.FullName, InputFile);
        try
        {
            await File.WriteAllBytesAsync(path, sample.ToArray());
            var name = Term.String(path);
            var options = kind == Raw ? Nil.Value : Term.List(Term.A(Cooked));
            var memory = new Cons(Term.A(Memory), options);
            var handle = (Pid)Unwrap(await Call(Open, name, memory));

            return Term.Tuple(
                await Call(ListDir, name, options),
                await Call(Unzip, name, memory),
                await Call(Get, handle),
                await Call(Close, handle)
            );
        }
        finally
        {
            File.Delete(path);
            root.Delete();
        }
    }
}
