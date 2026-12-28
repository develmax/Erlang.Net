using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    private int nextFolder;

    private string FreshDirectory() => Directory.CreateDirectory(Path.Combine(
        directory,
        (++nextFolder).ToString(System.Globalization.CultureInfo.InvariantCulture)
    )).FullName;

    private async ValueTask<Term> DiskProbe(Term key)
    {
        string folder = FreshDirectory();
        var path = PathName(folder, Archive);
        Term value;
        switch (key)
        {
            case TupleTerm { Items: [Atom { Name: Create }, var options] }:
                var made = await Call(
                    Create,
                    path,
                    data.Items[2],
                    Append(Metadata, options)
                );
                var bytes = Unwrap(await FileCall(ReadFile, path));
                var content = Cons.Items(options).Any(mode => mode.Equals(Term.A(Compressed)))
                    ? await Invoke(Zlib, Gunzip, bytes) : bytes;

                return Term.Tuple(
                    made,
                    content,
                    await Call(Table, path, new Cons(Term.A(Verbose), options)),
                    await Call(Extract, path, new Cons(Term.A(Memory), options))
                );
            case TupleTerm { Items: [Atom { Name: Source }, var modes] }:
                File.WriteAllText(Path.Combine(folder, Input), Payload);
                var modifiers = Cons.Items(modes).Any(mode => mode.Equals(Term.A(Cooked))) ? Flags(Write, Cooked) : Flags(Write);
                var opened = Unwrap(await Call(Open, path, modifiers));
                var added = await Call(
                    Add,
                    opened,
                    PathName(folder, Input),
                    Term.String(Renamed),
                    Append(Metadata, modes)
                );

                return await Created(path, added, await Call(Close, opened));
            case Atom { Name: Fd }:
                File.WriteAllBytes(Path.Combine(folder, Archive), ((BitString)SampleData).ToArray());
                var descriptor = Unwrap(await FileCall(Open, path, Flags(Read, Raw, Binary)));

                return Term.Tuple(await Call(Table, Tag(FileApi, descriptor)), await FileCall(Read, descriptor, Term.I(1)));
            case Atom { Name: EmptyFolder or Folder } item:
                var input = Directory.CreateDirectory(Path.Combine(folder, Source));
                if (item.Name == Folder) File.WriteAllText(Path.Combine(input.FullName, Child), Hello);
                var reader = Unwrap(await Call(Open, path, Flags(Write)));
                var entry = Term.Tuple(Term.String(Prefix), PathName(folder, Source));
                var result = await Call(
                    Add,
                    reader,
                    entry,
                    Metadata
                );

                return await Created(path, result, await Call(Close, reader));
            case Atom { Name: Empty }:
                value = await Call(Create, path, Nil.Value);
                break;
            case Atom { Name: Missing }:
                var absent = PathName(folder, MissingPath);
                var failure = await Call(
                    Create,
                    path,
                    Term.List(Term.Tuple(Term.String(Stored), absent)),
                    Metadata
                );
                Require(failure.Equals(Tag(Error, Term.Tuple(absent, Term.A(NoFile)))));
                value = Tag(Error, Term.Tuple(Term.String(MissingPath), Term.A(NoFile)));
                break;
            default:
                throw new InvalidDataException(key.ToString());
        }

        return Term.Tuple(value, Unwrap(await FileCall(ReadFile, path)));
    }

    private async ValueTask<Term> Created(Term path, Term result, Term close)
        => Term.Tuple(
            result,
            close,
            Unwrap(await FileCall(ReadFile, path)),
            await Call(Table, path, Flags(Verbose)),
            await Call(Extract, path, Flags(Memory))
        );

    private async ValueTask<Term> PathProbe(TupleTerm test)
    {
        // Nested temporary directories keep even the controlled invalid
        // relative names inside the caller's fresh, private test directory.
        string folder = FreshDirectory();
        var destination = Directory.CreateDirectory(Path.Combine(folder, Target));
        var path = PathName(destination.FullName, DirectoryName, DataName);
        var unicode = PathName(destination.FullName, DirectoryName, Snowman);
        var subdirectory = PathName(destination.FullName, DirectoryName);
        var options = test.Items[1];
        if (Cons.Items(options).Any(option => option.Equals(Term.A(Keep))))
        {
            var child = Directory.CreateDirectory(Path.Combine(destination.FullName, DirectoryName));
            File.WriteAllText(Path.Combine(child.FullName, DataName), Prior);
        }

        var output = new Cons(Tag(Cwd, PathName(folder, Target)), options);
        var result = await Observe(() => Call(Extract, test.Items[0], output));
        var escaped = PathName(folder, Blocked);
        Require((await FileCall(LinkInfo, escaped)).Equals(FailureValue(NoFile)));
        Require(!File.Exists(Path.Combine(folder, Blocked)) && !Directory.Exists(Path.Combine(folder, Blocked)));
        var metadata = await FileCall(Info, path, Term.List(Tag(Time, Term.A(Posix))));
        if (metadata is TupleTerm { Items: [Atom { Name: Ok }, TupleTerm record] })
            metadata = Term.Tuple(record.Items[2], record.Items[1], record.Items[5]);

        return Term.Tuple(
            result,
            await Invoke(Filelib, IsDirectory, subdirectory),
            await FileCall(ReadFile, path),
            await FileCall(ReadFile, unicode),
            metadata
        );
    }
}
