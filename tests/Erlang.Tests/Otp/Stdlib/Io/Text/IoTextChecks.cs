using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;
using L = Erlang.Tests.IoTextNames;

namespace Erlang.Tests;

internal static class IoTextChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(L.Selection, Refusals);
        if (!OperatingSystem.IsWindows()) return;
        test(L.Managed, () => Compare(null));
        test(L.Linked, () => Compare(Original));
        test(L.ComparatorManaged, () => IoTextContract.Comparators(Read(L.ComparatorPacket), null));
        test(L.ComparatorLinked, () => IoTextContract.Comparators(Read(L.ComparatorPacket), Original));
    }

    private static async Task Compare(Func<string, byte[]>? original)
    {
        var actual = await IoTextContract.Replay(Read(L.Fixture), original);
        IoTextContract.Require(actual.AsSpan().SequenceEqual(Read(L.Results)));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(IoTextChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);

        return bytes.ToArray();
    }

    private static byte[] Original(string name)
    {
        if (BootFileNames.Images.ContainsKey(name)) return BootFileSet.Read(name);
        var image = Read(name switch
        {
            Io => IoImage,
            Library or Formatter => Support + name + Extension,
            _ => ArchiveImages + name + Extension
        });
        IoTextContract.Require(Convert.ToHexString(SHA256.HashData(image)) == Images[name]);

        return image;
    }

    private static void Refuse(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(L.Failure);
    }

    internal static async Task Refusals()
    {
        foreach (var name in new[] { Library, Formatter }) Refuse(() => RuntimeModuleSelection.Managed(name));
        var complete = IoTextContract.ManagedSelection().ToArray();
        foreach (var name in new[] { Runtime, Lists, Maps, Unicode, Text, Formatter })
            Refuse(() => new RuntimeLibrarySelection(complete.Where(item => item.Module != name)));
        Refuse(() => new RuntimeLibrarySelection(complete.Where(item => item.Module != Formatter)
            .Append(RuntimeModuleSelection.ManagedIoLibFormatScan())));
        foreach (bool scanOnly in new[] { true, false })
        {
            var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection(IoTextContract.ManagedSelection(scanOnly)), options, default
            );
            vm.AssertManagedOnly();
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                async ValueTask Reject(
                    string module,
                    string function,
                    string reason,
                    params Term[] args
                )
                {
                    try
                    {
                        _ = await vm.Modules.Call(
                            caller,
                            module,
                            function,
                            args
                        );
                    }
                    catch (ErlangException error) when (error.ExceptionClass == Error && error.Reason.Equals(Term.A(reason)))
                    {
                        return;
                    }
                    throw new InvalidDataException(L.Failure);
                }

                await Reject(
                    Library,
                    L.Bformat,
                    L.Undef,
                    Nil.Value,
                    Nil.Value
                );
                await Reject(
                    Formatter,
                    L.BuildBin,
                    L.Undef,
                    Nil.Value
                );
                if (scanOnly)
                {
                    await Reject(
                        Library,
                        L.Format,
                        L.Undef,
                        Nil.Value,
                        Nil.Value
                    );
                    await Reject(
                        Formatter,
                        L.Build,
                        L.Undef,
                        Nil.Value
                    );
                }
                else
                {
                    await Reject(
                        Library,
                        L.Format,
                        L.BadArg,
                        Term.String(L.Control),
                        Nil.Value
                    );
                    await Reject(
                        Library,
                        L.Format,
                        L.Limit,
                        Term.String(L.VeryWide),
                        Term.List(Term.I('a'))
                    );
                }
            }
            );
            vm.AssertManagedOnly();
        }
    }
}
