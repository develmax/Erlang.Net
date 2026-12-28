using System.Security.Cryptography;
using static Erlang.Tests.BootFileNames;

namespace Erlang.Tests;

internal sealed class BootFileSet : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory(Root);
    private readonly HashSet<string> paths = new(StringComparer.Ordinal);

    internal BootFileSet()
    {
        Require(!root.Attributes.HasFlag(FileAttributes.ReparsePoint));
    }

    internal string DirectoryPath => root.FullName;

    internal static void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static byte[] Read(string name)
    {
        var assembly = typeof(BootFileSet).Assembly;
        var key = name == Contract
            ? assembly.GetManifestResourceNames().Single(item => item.EndsWith(Contract, StringComparison.Ordinal))
            : Source + name + Extension;
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var image = bytes.ToArray();
        Require(Convert.ToHexString(SHA256.HashData(image)) == (name == Contract ? Digest : Images[name]));

        return image;
    }

    internal string Put(string name, byte[] image)
    {
        var path = root.FullName + Path.DirectorySeparatorChar + name + Extension;
        Require(Path.GetFullPath(path) == path && Path.GetDirectoryName(path) == root.FullName && paths.Add(path));
        using (var file = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None
        ))
            file.Write(image);
        Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(image));

        return path;
    }

    internal RuntimeModuleSelection Include(RuntimeModuleSelection module, byte[] image)
        => module.WithBootFile(Put(module.Module, image));

    internal void Remove(string path)
    {
        Verify();
        Require(paths.Contains(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));
        File.Delete(path);
        Require(paths.Remove(path));
    }

    internal void Verify()
    {
        Require(!root.Attributes.HasFlag(FileAttributes.ReparsePoint));
        Require(paths.SetEquals(root.EnumerateFiles().Select(item => item.FullName)) && !root.EnumerateDirectories().Any());
    }

    public void Dispose()
    {
        foreach (var path in paths)
            if (File.Exists(path)) File.Delete(path);
        root.Delete(false);
    }
}
