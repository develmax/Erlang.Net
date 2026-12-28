using System.Security.Cryptography;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    internal const string CwdFile = "cwd_contract.etf";
    internal const string CwdDigest = "50B4FE3A5D450335E880108FACC3B7BF78AD33E371A910338500F81062717713";
    private const int CwdCases = 88;
    private const string Initial = ".";
    private const string Work = "work";
    private const string FirstDirectory = "a";
    private const string SecondDirectory = "b";
    private const string UnicodeDirectory = "\u00e9\u2603";
    private const string FirstData = "first";
    private const string SecondData = "second";
    private const string UnicodeData = "unicode";
    private const string SetCwd = "set_cwd";
    private const string GetCwd = "get_cwd";
    private const string Copy = "copy";
    private const string DeleteDirectory = "del_dir";
    private const string RenameTarget = "renamed";
    private const string NoServer = "AllowWorkingDirectoryChanges requires";
    private const int WindowsDriveLength = 2;

    private static string PathName(string path)
        => OperatingSystem.IsWindows() ? char.ToLowerInvariant(path[0]) + path[1..].Replace('\\', '/') : path;

    private static Term StringResult(string value) => Term.Tuple(Term.A(Ok), Term.String(value));

    private static Term FileResult(string value)
        => Term.Tuple(Term.A(Ok), new BitString(System.Text.Encoding.UTF8.GetBytes(value)));

    private static string PrepareDirectory(DirectoryInfo parent, string name, string content)
    {
        var child = parent.CreateSubdirectory(name);
        Require(!child.Attributes.HasFlag(FileAttributes.ReparsePoint));
        string target = Path.GetFullPath(Path.Combine(child.FullName, FileApi));
        Require(target.StartsWith(parent.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        File.WriteAllText(target, content);

        return PathName(child.FullName);
    }

    internal static async Task<byte[]> WorkingDirectory(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == CwdDigest);
        var host = Environment.CurrentDirectory;
        using var tree = new LocalFileContract();
        var work = tree.root.CreateSubdirectory(Work);
        var path = PathName(work.FullName);
        Require(OperatingSystem.IsWindows() && char.IsAsciiLetter(path[0]) && path[1] == ':');
        PrepareDirectory(work, FirstDirectory, FirstData);
        PrepareDirectory(work, SecondDirectory, SecondData);
        PrepareDirectory(work, UnicodeDirectory, UnicodeData);
        var rows = new List<Term>();
        await RunRuntime(
            image,
            true,
            vm => OsContract.Exercise(
                vm,
                async caller =>
            {
                var cwd = new DirectoryProbe(caller, path, host);
                await cwd.InitialDirectory();
                foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
                {
                    var key = row.Items[0];
                    var observed = await cwd.Step(key);
                    if (!observed.Equals(row.Items[1]))
                        throw new InvalidDataException($"{Failure} {rows.Count + 1}: {row}, received {observed}");
                    Require(host == Environment.CurrentDirectory);
                    rows.Add(Term.Tuple(key, observed));
                }
                cwd.CheckClosed();
            }
            ),
            changeDirectory: true
        );
        var actual = ExternalTermFormat.Encode(Cons.From(rows));
        Require(rows.Count == CwdCases && actual.AsSpan().SequenceEqual(fixture));
        Require(Environment.CurrentDirectory == host);

        return actual;
    }
}
