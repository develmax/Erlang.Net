using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    private async ValueTask<Term> Probe(string group, Term key)
    {
        switch (group)
        {
            case Writer:
                return await WriteProbe((TupleTerm)key);
            case Callback:
                return await CallbackProbe(((Atom)key).Name);
            case Disk:
                return await DiskProbe(key);
            case Paths:
                return await PathProbe((TupleTerm)key);
            case Device:
                return await CaptureDevice(((Atom)key).Name);
        }

        var request = (TupleTerm)key;
        var name = ((Atom)request.Items[0]).Name;
        var args = Cons.Items(request.Items[1]).Select(value => value switch
        {
            Atom { Name: Sample } => Term.Tuple(Term.A(Binary), SampleData),
            Atom { Name: Gzip } => Term.Tuple(Term.A(Binary), data.Items[1]),
            _ => value
        }).ToArray();
        if (name is Open or Table or Long && args[0].Equals(Term.String(MissingArchive)))
        {
            var local = PathName(directory, MissingArchive);
            var relative = args[0];
            args[0] = local;
            var response = await Call(name, args);
            if (response is not TupleTerm { Items: [Atom { Name: Error }, TupleTerm { Items: [var path, var reason] }] }
                || !path.Equals(local)) throw new InvalidDataException(response.ToString());

            return Term.Tuple(Term.A(Error), Term.Tuple(relative, reason));
        }

        return await Call(name, args);
    }

    private static Term Options(params Term[] options) => Term.List(options);

    private static Term Flags(params string[] options) => Cons.From(options.Select(item => (Term)Term.A(item)));

    private static Term Append(Term options, Term more)
        => Cons.From(Cons.Items(options).Concat(Cons.Items(more)));

    private static Term Tag(string name, Term value) => Term.Tuple(Term.A(name), value);

    private static Term PathName(string root, params string[] segments)
    {
        var path = Path.Combine([root, .. segments]);

        return Term.String(OperatingSystem.IsWindows() ? char.ToLowerInvariant(path[0]) + path[1..].Replace('\\', '/') : path);
    }

    private async ValueTask<Term> ReaderInfo(Term reader)
    {
        if (reader is not TupleTerm
            {
                Items: [Atom { Name: Reader }, TupleTerm { Items: [Atom { Name: Descriptor }, var module, _] },
                var mode, var position, FunctionTerm function]
            })
            throw new InvalidDataException(reader.ToString());
        var details = new List<Term>();
        foreach (var key in Keys)
            details.Add(await Invoke(
                Runtime,
                FunInfo,
                function,
                Term.A(key)
            ));

        return Term.Tuple(
            Term.A(Reader),
            module,
            mode,
            position,
            Cons.From(details)
        );
    }

    private async ValueTask<Term> WriteProbe(TupleTerm test)
    {
        var trace = new Operations(this, Normal, new BitString([]));
        var opened = await Call(
            Init,
            Term.A(Handle),
            Term.A(Write),
            trace.Function
        );
        var reader = Unwrap(opened);
        var fields = test.Items;
        var options = Append(Metadata, fields[3]);
        var result = await Observe(() => fields[0] is Atom { Name: Pair }
            ? Call(
                Add,
                reader,
                Term.Tuple(fields[1], fields[2]),
                options
            )
            : Call(
                Add,
                reader,
                fields[2],
                fields[1],
                options
            ));
        var closed = await Observe(() => Call(Close, reader));

        return Term.Tuple(result, closed, trace.Commands);
    }

    private async ValueTask<Term> CallbackProbe(string kind)
    {
        if (kind is OpenBinary or OpenCooked)
        {
            var modes = kind == OpenBinary ? Flags(Read) : Flags(Read, Cooked, Compressed);
            var opened = Unwrap(await Call(Open, Tag(Binary, SampleData), modes));

            return Term.Tuple(await ReaderInfo(opened), await Call(Table, opened), await Call(Close, opened));
        }
        if (kind == Borrowed)
        {
            var fd = Unwrap(await FileCall(Open, SampleData, Flags(RamMode, Read, Binary)));
            var reader = Unwrap(await Call(Open, Tag(FileApi, fd), Flags(Read)));

            return Term.Tuple(
                await ReaderInfo(reader),
                await Call(Extract, reader, Flags(Memory)),
                await FileCall(Position, fd, Tag(Cur, Term.I(0))),
                await Call(Close, reader)
            );
        }

        var trace = new Operations(this, kind, (BitString)SampleData);
        var result = await Observe(async () =>
        {
            var mode = Term.A(kind is WriteFail or BodyFail or WriterPosition ? Write : Read);
            var reader = (TupleTerm)Unwrap(await Call(
                Init,
                Term.A(Handle),
                mode,
                trace.Function
            ));
            Require(reader.Items[0].Equals(Term.A(Reader)) && reader.Items[1].Equals(Term.A(Handle)));
            Require(reader.Items[2].Equals(mode));
            var value = await Observe(() => kind switch
            {
                Read or ReadList => Call(Extract, reader, Flags(Memory)),
                WriteFail or BodyFail => Call(
                    Add,
                    reader,
                    Term.Tuple(Term.String(First), new BitString("x"u8)),
                    Metadata
                ),
                WriterPosition => Call(Table, reader),
                _ => Call(Table, reader, Flags(Verbose))
            });
            var closed = await Observe(() => Call(Close, reader));

            return Term.Tuple(
                mode,
                reader.Items[3],
                value,
                closed
            );
        });

        return Term.Tuple(result, trace.Commands);
    }
}
