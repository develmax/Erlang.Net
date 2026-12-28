using System.Security.Cryptography;
using static Erlang.Tests.FileMessageNames;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal static class FileMessageChecks
{
    internal static Task Managed() => Replay(linked: false);

    internal static Task Linked() => Replay(linked: true);

    private static byte[] Load(string suffix, string digest)
    {
        var assembly = typeof(FileMessageChecks).Assembly;
        var name = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        byte[] bytes = output.ToArray();
        LocalFileContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == digest);

        return bytes;
    }

    private static IEnumerable<RuntimeModuleSelection> Requests(bool linked)
    {
        foreach (var item in LocalFileContract.Selection(null))
        {
            if (linked && item.Module == Io)
                yield return RuntimeModuleSelection.BeamWithRegistryImports(
                    Io,
                    Load(ImageRoot + Io + ImageEnd, Images[Io]),
                    [Runtime, Library, Unicode, Network]
                );
            else if (item.Module != FileApi)
                yield return item;
            else
            {
                string[] dependencies = [.. item.Dependencies, Posix, Library];
                yield return linked
                    ? RuntimeModuleSelection.BeamWithRegistryImports(FileApi, Load(ImageRoot + FileApi + ImageEnd, Images[FileApi]), dependencies)
                    : RuntimeModuleSelection.Managed(FileApi, dependencies);
            }
        }
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.ManagedIoLibText();
        yield return RuntimeModuleSelection.ManagedIoLibFormatText();
        yield return linked
            ? RuntimeModuleSelection.Beam(Posix, Load(MessageImage, ImageSha), [Runtime])
            : RuntimeModuleSelection.Managed(Posix);
    }

    private static async Task Replay(bool linked)
    {
        Term cases = ExternalTermFormat.Decode(Load(CaseData, FixtureSha));
        var selection = new RuntimeLibrarySelection(Requests(linked));
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = !linked,
            StartDirectoryServer = true,
            StartLocalFileServer = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        if (!linked)
            vm.AssertManagedOnly();
        foreach (var module in vm.LibrarySelection.Modules)
        {
            bool beam = linked && module.Module is FileApi or Posix or Io;
            LocalFileContract.Require(module.Backend == (beam ? RuntimeModuleBackend.Beam : RuntimeModuleBackend.Managed));
            if (beam)
                LocalFileContract.Require(string.Equals(
                    module.InputSha256,
                    module.Module == Posix ? ImageSha : Images[module.Module],
                    StringComparison.OrdinalIgnoreCase
                ));
            else
                LocalFileContract.Require(module.InputSha256 is null);

            if (linked && module.Module == FileApi)
                LocalFileContract.Require(module.RegistryImports.SequenceEqual(FileImports.Except([Posix, Library])));
            else if (linked && module.Module == Io)
                LocalFileContract.Require(module.RegistryImports.SequenceEqual(IoImports.Except([Library])));
            else
                LocalFileContract.Require(module.RegistryImports.Count == 0);
        }

        await OsContract.Exercise(
            vm,
            async caller =>
        {
            LocalFileContract.Require((await vm.Modules.Call(caller, Library, IoTextNames.NewLine)).Equals(Term.String("\n")));
            int count = 0;
            int caught = 0;
            foreach (TupleTerm row in Cons.Items(cases))
            {
                ++count;
                Term response;
                try
                {
                    var value = await vm.Modules.Call(
                        caller,
                        ((Atom)row.Items[0]).Name,
                        ((Atom)row.Items[1]).Name,
                        row.Items[2]
                    );
                    response = Term.Tuple(Term.A(Ok), value);
                }
                catch (ErlangException error)
                {
                    ++caught;
                    response = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                }

                if (!row.Items[3].Equals(response))
                    throw new InvalidDataException($"File message {count} expected {row.Items[3]}, received {response}");
            }
            LocalFileContract.Require(count == Observations && caught == MessageExceptions);
        }
        );
        if (!linked)
            vm.AssertManagedOnly();
    }
}
