using static Erlang.Tests.ZipContractNames;
using L = Erlang.Tests.ZipLifecycleNames;

namespace Erlang.Tests;

internal sealed partial class ZipContract
{
    private static string Canonical(string path) => OperatingSystem.IsWindows()
        ? char.ToLowerInvariant(path[0]) + path[1..].Replace('\\', '/') : path;

    private static Term LocalName(string path, string name) => Term.String(Canonical(Path.Combine(path, name)));

    private ValueTask<Term> ReadDisk(Term path)
        => context.Runtime.Modules.Call(
            context,
            FileApi,
            L.Read,
            path
        );

    private async ValueTask<Term> FilesOnDisk(string mode, bool supplementary)
    {
        var dir = System.IO.Directory.CreateTempSubdirectory(Root);
        string root = dir.FullName;
        try
        {
            var archive = supplementary ? sample : await ImageBytes(L.Limited, Cons.From(Cons.Items(files).Take(L.PortableFiles)));
            switch (mode)
            {
                case Module or Create:
                    var name = LocalName(root, ArchiveFile);
                    Require(Unwrap(await Call(mode, name, files)).Equals(name));
                    var data = Unwrap(await ReadDisk(name));
                    var memory = Unwrap(await Call(
                        mode,
                        name,
                        files,
                        InMemory
                    ));
                    Require(memory.Equals(Term.Tuple(name, data)));
                    var uid = Term.Tuple(Term.A(Extra), Term.List(Term.A(L.Uid)));

                    return Term.Tuple(await Call(ListDir, name, Term.List(uid)), await Call(Unzip, name, InMemory));
                case L.Source or L.SourceCooked:
                    return await FromSource(root, mode == L.SourceCooked);
                case L.MissingInput:
                    return await MissingInput(root);
                default:
                    return await ExtractToDisk(root, mode, archive);
            }
        }
        finally
        {
            dir.Delete(true);
        }
    }

    private async ValueTask<Term> MissingInput(string root)
    {
        var missing = LocalName(root, L.Absent);
        var actual = await Call(
            Create,
            Term.String(L.Unused),
            Term.List(Term.String(L.Absent)),
            Term.List(Term.A(Memory), Term.Tuple(Term.A(L.Cwd), Term.String(Canonical(root))))
        );
        var options = Term.List(Term.Tuple(Term.A(L.Time), Term.A(L.Posix)));
        var request = Term.Tuple(Term.A(FileApi), Term.A(L.Info), Term.List(missing, options));
        Require(actual.Equals(Term.Tuple(Term.A(Error), Term.Tuple(missing, Term.Tuple(request, Term.A(L.NoFile))))));

        return Term.A(L.NoFile);
    }

    private async ValueTask<Term> FromSource(string root, bool cooked)
    {
        var folder = System.IO.Directory.CreateDirectory(Path.Combine(root, L.Directory)).FullName;
        var text = Path.Combine(root, L.Text);
        var child = Path.Combine(folder, L.Child);
        await File.WriteAllBytesAsync(text, Enumerable.Repeat((byte)'a', L.DataSize).ToArray());
        await File.WriteAllBytesAsync(child, System.Text.Encoding.UTF8.GetBytes(L.Nested));
        var fixedTime = new DateTime(
            2024,
            5,
            3,
            9,
            8,
            6,
            DateTimeKind.Local
        );
        foreach (var item in new[] { text, child })
        {
            File.SetLastAccessTime(item, fixedTime);
            File.SetLastWriteTime(item, fixedTime);
        }
        System.IO.Directory.SetLastAccessTime(folder, fixedTime);
        System.IO.Directory.SetLastWriteTime(folder, fixedTime);
        var source = Term.List(Term.String(L.Text), Term.String(L.Directory));
        var name = LocalName(root, L.Temporary);
        var options = Term.List(Term.Tuple(Term.A(L.Cwd), Term.String(Canonical(root))), Term.Tuple(Term.A(Extra), Nil.Value));
        if (cooked) options = new Cons(Term.A(Cooked), options);
        Require(Unwrap(await Call(
            Create,
            name,
            source,
            options
        )).Equals(name));
        var bytes = Unwrap(await ReadDisk(name));
        var memory = Unwrap(await Call(
            Create,
            name,
            source,
            new Cons(Term.A(Memory), options)
        ));
        Require(memory.Equals(Term.Tuple(name, bytes)));
        var unpacked = Cons.Items(Unwrap(await Call(Extract, bytes, InMemory))).Cast<TupleTerm>().ToArray();
        Require(unpacked.Length == 3 && unpacked[0].Items[0].Equals(Term.String(L.Text)));
        Require(unpacked[1].Equals(Term.Tuple(Term.String(Folder), new BitString([]))));
        Require(unpacked[2].Equals(Term.Tuple(Term.String(Folder + L.Child), new BitString(System.Text.Encoding.UTF8.GetBytes(L.Nested)))));
        var first = (BitString)unpacked[0].Items[1];

        return Term.Tuple(await Call(L.Table, bytes, Term.List(Term.A(L.NameOnly))), Term.I(first.BitLength / 8), await Bif(L.Crc, first));
    }

    private async ValueTask<Term> ExtractToDisk(string root, string mode, Term bytes)
    {
        var options = Term.List(Term.Tuple(Term.A(L.Cwd), Term.String(Canonical(root))));
        Term result;
        switch (mode)
        {
            case Server or L.ServerGet:
                var handle = Unwrap(await Call(Open, bytes, options));
                if (mode == Server)
                    result = await Call(Get, handle);
                else
                {
                    var path = Unwrap(await Call(Get, Term.String(First), handle));
                    Require(path.Equals(LocalName(root, First)));
                    result = Term.Tuple(Term.A(Ok), Term.List(path));
                }
                Require(await Call(Close, handle) is Atom { Name: Ok });
                break;
            case Raw:
                result = await Call(Unzip, bytes, options);
                break;
            default:
                if (mode == L.Keep)
                    await File.WriteAllBytesAsync(Path.Combine(root, First), System.Text.Encoding.UTF8.GetBytes(L.Payload));
                result = await Call(Extract, bytes, new Cons(Term.A(mode), options));
                break;
        }
        Term relative;
        if (result is TupleTerm { Items: [Atom { Name: Ok }, var names] })
        {
            string prefix = Canonical(root) + L.Dot;
            relative = Cons.From(Cons.Items(names).Select(name =>
            {
                string text = Term.Text(name);
                Require(text.StartsWith(prefix, StringComparison.Ordinal));

                return Term.String(text[prefix.Length..]);
            }));
        }
        else
        {
            var path = LocalName(root, L.Unicode);
            if (result is not TupleTerm
                {
                    Items: [Atom { Name: Error }, TupleTerm
                    {
                        Items: [var file,
                TupleTerm
                        {
                            Items: [TupleTerm { Items: [Atom { Name: FileApi }, Atom { Name: L.Open }, Cons args] },
                    Atom { Name: ErlangErrorReasons.BadArgument }]
                        }]
                    }]
                }
                || !file.Equals(path) || !args.Head.Equals(path))
                throw new InvalidDataException($"{L.Failure} {mode} {result}");
            var basename = Term.String(L.Unicode);
            var operation = Term.Tuple(Term.A(FileApi), Term.A(L.Open), new Cons(basename, args.Tail));
            relative = Term.Tuple(Term.A(Error), Term.Tuple(basename, Term.Tuple(operation, Term.A(ErlangErrorReasons.BadArgument))));
        }
        var snapshot = new List<Term>();
        foreach (var item in L.Snapshot)
            snapshot.Add(Term.Tuple(Term.String(item), await ReadDisk(LocalName(root, item))));
        var directory = await context.Runtime.Modules.Call(
            context,
            Filelib,
            L.IsDir,
            LocalName(root, L.Directory)
        );

        return Term.Tuple(relative, directory, Cons.From(snapshot));
    }
}
