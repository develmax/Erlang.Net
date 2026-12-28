using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    private sealed class DirectoryProbe(ProcessContext caller, string path, string host)
    {
        private const string RootKey = "root";
        private const string SetKey = "set";
        private const string SetPrimKey = "prim_set";
        private const string CwdKey = "cwd";
        private const string DriveKey = "drive";
        private const string CurrentKey = "current";
        private const string PrimDriveKey = "prim_drive";
        private const string DriveReadKey = "drive_read";
        private const string FilesKey = "files";
        private const string FullKey = "full";
        private const string LinksKey = "links";
        private const string InfoKey = "info";
        private const string PrimKey = "prim";
        private const string CookedKey = "cooked";
        private const string HeldKey = "held";
        private const string CreateKey = "create";
        private const string CleanKey = "clean";
        private const string RemoveKey = "remove_current";
        private const string ListDirectory = "list_dir";
        private const string Absolute = "absname";
        private const string ReadLink = "read_link";
        private const string ReadLinkInfo = "read_link_info";
        private const string Regular = "regular";
        private const string Child = "sub";
        private const string Created = "sub/new";
        private const string Renamed = "sub/renamed";
        private const string Copied = "sub/copy";
        private const string SameFile = "../b/sub/new";
        private const string AbsentFile = "../a/sub/new";
        private const int RestLength = 30;
        private readonly Dictionary<string, Term> held = [];
        private readonly Term file = Term.String(FileApi);

        private ValueTask<Term> Call(string module, string function, params Term[] args)
            => caller.Runtime.Modules.Call(
                caller,
                module,
                function,
                args
            );

        private ValueTask<Term> Api(string function, params Term[] args) => Call(FileApi, function, args);

        internal async Task InitialDirectory()
        {
            var expected = StringResult(PathName(host));
            Require((await Api(GetCwd)).Equals(expected));
            Require((await Call(PrimFile, GetCwd)).Equals(expected));
        }

        internal void CheckClosed() => Require(held.Count == 0);

        private Term Local(Term value)
        {
            if (value is not TupleTerm { Items: [Atom { Name: Ok }, var name] }) return value;
            string current = Term.Text(name);
            if (current == path) return StringResult(Initial);
            Require(current.StartsWith(path + '/', StringComparison.Ordinal));

            return StringResult(current[(path.Length + 1)..]);
        }

        internal async ValueTask<Term> Step(Term key)
        {
            if (key is TupleTerm { Items: [Atom { Name: SetKey or SetPrimKey } operation, var name] })
                return await Call(
                    operation.Name == SetKey ? FileApi : PrimFile,
                    SetCwd,
                    name is Atom { Name: RootKey } ? Term.String(path) : name
                );
            var drive = path[..WindowsDriveLength];
            switch (((Atom)key).Name)
            {
                case CwdKey:
                    return Local(await Api(GetCwd));
                case DriveKey:
                    return Local(await Api(GetCwd, Term.String(drive)));
                case CurrentKey:
                    return Local(await Call(PrimFile, GetCwd));
                case PrimDriveKey:
                    return Local(await Call(PrimFile, GetCwd, Term.String(drive)));
                case DriveReadKey:
                    return await Api(ReadFile, Term.String(drive + FileApi));
                case FilesKey:
                    var contents = (TupleTerm)await Api(ListDirectory, Term.String(Initial));
                    Require(contents.Items[0] is Atom { Name: Ok });

                    return Cons.From(Cons.Items(contents.Items[1]).OrderBy(Term.Text, StringComparer.Ordinal));
                case FullKey:
                    return Local(Term.Tuple(Term.A(Ok), await Call(Filename, Absolute, file)));
                case LinksKey:
                    return await Api(ReadLink, file);
                case InfoKey:
                    var length = Size(await Api(ReadInfo, file));
                    Require(length.Equals(Size(await Api(ReadLinkInfo, file, Term.List(Term.A(RawKind))))));

                    return length;
                case PrimKey:
                    return await Call(PrimFile, ReadFile, file);
                case RawKind:
                case CookedKey:
                    return await OpenHere(((Atom)key).Name);
                case Read:
                    return await Api(ReadFile, file);
                case HeldKey:
                    return await FinishReads();
                default:
                    return await Writes(((Atom)key).Name);
            }
        }

        private static Term Size(Term result)
        {
            if (result is not TupleTerm
                {
                    Items: [Atom { Name: Ok },
                TupleTerm { Items: [Atom { Name: LocalFileContractNames.FileInfo }, Integer length, Atom { Name: Regular }, ..] }]
                })
                throw new InvalidDataException(Failure);

            return length;
        }

        private async ValueTask<Term> OpenHere(string kind)
        {
            var options = kind == RawKind ? Term.List(Term.A(Read), Term.A(Binary), Term.A(RawKind))
                : Term.List(Term.A(Read), Term.A(Binary));
            if (await Api(Open, file, options) is not TupleTerm { Items: [Atom { Name: Ok }, var device] })
                throw new InvalidDataException(Failure);
            var first = await Api(Read, device, Term.I(1));
            if (!held.TryAdd(kind, device)) Require(await Api(Close, device) is Atom { Name: Ok });

            return first;
        }

        private async ValueTask<Term> FinishReads()
        {
            var results = new List<Term>();
            foreach (string kind in new[] { RawKind, CookedKey })
            {
                var device = held[kind];
                held.Remove(kind);
                results.Add(Term.Tuple(Term.A(kind), await Api(Read, device, Term.I(RestLength)), await Api(Close, device)));
            }

            return Cons.From(results);
        }

        private async ValueTask<Term> Writes(string key)
        {
            string current = path + '/' + SecondDirectory;
            Require(host == Environment.CurrentDirectory);
            Require((await Api(GetCwd)).Equals(StringResult(current)));
            Require((await Call(PrimFile, GetCwd)).Equals(StringResult(current)));
            Require((await Call(Filename, Absolute, Term.String(Created))).Equals(Term.String(current + '/' + Created)));
            Require((await Api(ReadFile, file)).Equals(FileResult(SecondData)));
            Require((await Call(PrimFile, ReadFile, file)).Equals(FileResult(SecondData)));
            switch (key)
            {
                case CreateKey:
                    Require(await Api(MakeDirectory, Term.String(Child)) is Atom { Name: Ok });
                    Require(await Api(WriteFile, Term.String(Created), new BitString("created"u8.ToArray())) is Atom { Name: Ok });

                    return Term.Tuple(await Api(ReadFile, Term.String(SameFile)), await Api(ReadFile, Term.String(AbsentFile)));
                case Rename:
                    Require(await Api(Rename, Term.String(Created), Term.String(Renamed)) is Atom { Name: Ok });

                    return await Api(ReadFile, Term.String(Renamed));
                case Copy:
                    return Term.Tuple(await Api(Copy, Term.String(Renamed), Term.String(Copied)), await Api(ReadFile, Term.String(Copied)));
                case CleanKey:
                    return Term.Tuple(
                        await Api(Delete, Term.String(Copied)),
                        await Api(Delete, Term.String(Renamed)),
                        await Api(DeleteDirectory, Term.String(Child))
                    );
                case RemoveKey:
                    return Term.Tuple(await Api(DeleteDirectory, Term.String(current)), await Api(DeleteDirectory, Term.String(Initial)));
                default:
                    throw new InvalidDataException(Failure);
            }
        }
    }
}
