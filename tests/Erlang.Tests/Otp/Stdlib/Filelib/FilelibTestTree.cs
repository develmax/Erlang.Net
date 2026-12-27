namespace Erlang.Tests;

internal sealed class FilelibTestTree : IDisposable
{
    internal const string Plain = "ko.txt";
    internal const string Alternate = "fb.txt";
    internal const string UnicodeName = "файл.text";
    internal const string Marker = "marker";
    internal const string Branch = "blurf";
    internal const string Leaf = "blurf/inner";
    internal const string Inner = "blurf/inner/aaa.txt";
    internal const string Ebin = "ebin";
    internal const string Src = "src";
    internal const string Nested = "src/nested";
    internal const string ErlName = "sample.erl";
    internal const string ErlSource = "src/nested/sample.erl";
    internal const string BeamName = "sample.beam";
    internal const string BeamPath = "ebin/sample.beam";
    internal const string NewDirectory = "one/two/three";
    internal const string NewParent = "four/five";
    internal const string BinaryChild = "four/five/data";
    internal const string Reroute = "blurf/../ko.txt";
    internal const string Outside = "blurf/../../ko.txt";
    internal const string Search = "**/*.txt";
    internal const string Alternatives = "{fb,ko}.[t]xt";
    internal const string Filter = "^..[.]txt$";
    internal const string RecursiveFilter = "[.]txt$";
    internal const string SourceType = ".beam";
    internal const string LookupType = ".txt";
    internal const string LocalSource = "ko.beam";
    internal const string Missing = "absent";
    internal const int PayloadLength = 3;

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

    internal Term Root => Term.String(directory.FullName);

    internal Term Names => Cons.From(directory.EnumerateFileSystemInfos().Select(entry => Term.String(entry.Name)));

    internal void Prepare()
    {
        foreach (var relative in new[] { Leaf, Ebin, Nested })
            Directory.CreateDirectory(Path.Combine(directory.FullName, relative));
        foreach (var relative in new[] { Plain, Alternate, UnicodeName, Inner, ErlSource })
        {
            using var file = File.Open(Path.Combine(directory.FullName, relative), FileMode.CreateNew);
            file.Write(new byte[PayloadLength]);
        }
    }

    internal bool Exists(string relative) => Directory.Exists(Path.Combine(directory.FullName, relative));

    public void Dispose() => directory.Delete(true);
}
