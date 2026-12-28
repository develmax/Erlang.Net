using static Erlang.Tests.OsContractNames;

namespace Erlang.Tests;

internal static partial class OsContract
{
    internal static Task Files(byte[]? image) => Run(
        image,
        async context =>
    {
        var directory = Directory.CreateTempSubdirectory();
        var file = Path.Combine(directory.FullName, Probe);
        var extended = Path.Combine(directory.FullName, Multiple);
        var missing = Path.Combine(directory.FullName, Missing);
        try
        {
            using (File.Open(file, FileMode.CreateNew))
            {
            }
            using (File.Open(extended, FileMode.CreateNew))
            {
            }
            var vm = context.Runtime;
            var path = Term.String(file);
            var name = Term.String(ProbeName);
            var parent = Term.String(directory.FullName);
            var absent = Term.String(missing);
            var utc = Term.Tuple(Term.A(TimeKey), Term.A(Universal));
            var posix = Term.Tuple(Term.A(TimeKey), Term.A(Posix));
            var invalid = Term.Tuple(Term.A(TimeKey), Term.A(Invalid));
            var raw = Term.A(Raw);
            foreach (string api in new[] { ReadFile, ReadLink })
            {
                ValueTask<Term> Read(params Term[] args) => vm.Modules.Call(
                    context,
                    FileApi,
                    api,
                    args
                );
                var local = await Read(path);
                Require(local is TupleTerm
                {
                    Items: [Atom { Name: Ok }, TupleTerm
                    { Items.Count: FileInfoSize, Items: [Atom { Name: OsContractNames.FileInfo }, Integer, Atom { Name: Regular }, ..] }]
                });
                Require(local.Equals(await Read(path, Term.List(raw))));
                foreach (Term option in new[] { utc, posix })
                {
                    var expected = await Read(path, Term.List(option));
                    Require(expected is TupleTerm { Items: [Atom { Name: Ok }, TupleTerm] });
                    Require(expected.Equals(await Read(path, Term.List(raw, option, invalid))));
                }
                var info = (TupleTerm)((TupleTerm)local).Items[1];
                if (OperatingSystem.IsWindows())
                    Require((((Integer)info.Items[PermissionIndex]).Value & ExecutePermission) != 0);
                Require((await Read(path, Term.List(invalid))).Equals(Term.Tuple(Term.A(Error), Term.A(BadArgument))));
                Require((await Read(absent)).Equals(Term.Tuple(Term.A(Error), Term.A(NoEntry))));
                Require((await Read(absent, Term.List(raw, invalid))).Equals(Term.Tuple(Term.A(Error), Term.A(NoEntry))));
            }

            ValueTask<Term> Search(params Term[] args) => vm.Modules.Call(
                context,
                Module,
                Find,
                args
            );
            Require(await Search(absent, Nil.Value) is Atom { Name: NotFound });
            if (!OperatingSystem.IsWindows())
                return;

            var folder = await vm.Modules.Call(
                context,
                FilenameContractNames.Module,
                FilenameContractNames.Absname,
                parent
            );
            var full = Term.String(Term.Text(folder) + "/" + Probe);
            var both = Term.String(Term.Text(folder) + "/" + Multiple);
            var quoted = Term.String("\"" + Term.Text(folder) + "\"");
            Require((await Search(name, quoted)).Equals(full));
            Require((await Search(full, Nil.Value)).Equals(both));
            await vm.Modules.Call(
                context,
                Module,
                SetEnv,
                Term.String(SearchPath),
                quoted
            );
            Require((await Search(name)).Equals(full));
        }
        finally
        {
            File.Delete(extended);
            File.Delete(file);
            directory.Delete();
        }
    }
    );
}
