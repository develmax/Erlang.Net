using static Erlang.Term;
using static Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskReaderContract
{
    private static DateTime Date(Term value)
    {
        int Number(Term term) => (int)((Integer)term).Value;
        var stamp = (TupleTerm)value;
        var date = ((TupleTerm)stamp.Items[0]).Items;
        var time = ((TupleTerm)stamp.Items[1]).Items;

        return new DateTime(
            Number(date[0]),
            Number(date[1]),
            Number(date[2]),
            Number(time[0]),
            Number(time[1]),
            Number(time[2]),
            DateTimeKind.Local
        );
    }

    private static void Files(DirectoryInfo folder, Term list, bool write)
    {
        var files = Cons.Items(list).Cast<TupleTerm>().ToArray();
        foreach (var record in files)
        {
            string name = Term.Text(record.Items[0]);
            Require(name.Length > 0 && name == Path.GetFileName(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1);
            string path = Path.GetFullPath(Path.Combine(folder.FullName, name));
            Require(Path.GetDirectoryName(path) == folder.FullName);
            var bytes = ((BitString)record.Items[1]).ToArray();
            var time = Date(record.Items[2]);
            if (write)
            {
                using (var output = new FileStream(
                    path,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None
                ))
                    output.Write(bytes);
                File.SetLastWriteTime(path, time);
            }
            Require(File.GetLastWriteTime(path) == time);
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            );
            Require(stream.Length == bytes.Length);
            var copy = new byte[bytes.Length];
            stream.ReadExactly(copy);
            Require(bytes.AsSpan().SequenceEqual(copy));
        }
        Require(folder.EnumerateFileSystemInfos().Count() == files.Length);
    }
}
