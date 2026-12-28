using System.Security.Cryptography;
using static Erlang.Tests.LoaderContractNames;

namespace Erlang.Tests;

internal static class LoaderBackendChecks
{
    private const string Selection = "otp/local-loader-selection";
    private const string Managed = "otp/local-loader-managed";
    private const string Linked = "otp/local-loader-linked-";
    private const string ArchiveExtension = "archive_extension";
    private const string ObjectExtension = "objfile_extension";
    private const string Ez = ".ez";
    private const string Beam = ".beam";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Refusals);
        if (!OperatingSystem.IsWindows()) return;
        test(Managed, () => LoaderContract.Replay(Read(Fixture, Digest), null));
        foreach (var part in LoaderContractPart.Parts)
            test(Linked + part.Label, () => LoaderContract.Replay(Read(Fixture, Digest), Read(Image, ImageDigest), part));
    }

    private static byte[] Read(string suffix, string digest)
    {
        var assembly = typeof(LoaderBackendChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        var input = output.ToArray();
        LoaderContract.Require(Convert.ToHexString(SHA256.HashData(input)) == digest);

        return input;
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartLocalFileServer = true };
        var all = LoaderContract.Selection(null).ToArray();
        var extended = RuntimeModuleSelection.ManagedLocalArchiveLoader();
        LoaderContract.Require(extended.Dependencies.Order().SequenceEqual(Dependencies.Order()));
        foreach (var name in Dependencies)
        {
            try
            {
                _ = new RuntimeLibrarySelection(all.Where(module => module.Module != name));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
        await Denied(all, new RuntimeLibraryStartupOptions { ManagedOnly = true });
        await Denied(all.Select(item => item.Module == Startup ? RuntimeModuleSelection.ManagedInitArguments() : item), options);

        var original = LocalFileContract.Selection(null).Append(RuntimeModuleSelection.Managed(Module, [PrimFile]));
        await using (var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(original), options, default))
        {
            vm.AssertManagedOnly();
            var selected = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
            LoaderContract.Require(selected.Exports.Select(item => item.Name).Order().SequenceEqual(
                new[] { ListDir, ReadInfo, ReadLink }.Order()));
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                try
                {
                    _ = await vm.Modules.Call(
                        caller,
                        Module,
                        ListDir,
                        Term.String(Sample)
                    );
                }
                catch (NotSupportedException)
                {
                    return;
                }
                throw new InvalidDataException(Failure);
            }
            );
        }

        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(all), options, default);
        runtime.AssertManagedOnly();
        LoaderContract.Require(runtime.WhereIs(Module) is Atom { Name: Undefined });
        LoaderContract.Require(!runtime.LibrarySelection.Modules.Single(item => item.Module == PrimFile)
            .Exports.Any(item => item.Name == SetCwd));
        await OsContract.Exercise(
            runtime,
            async caller =>
        {
            LoaderContract.Require((await runtime.Modules.Call(caller, Startup, ArchiveExtension)).Equals(Term.String(Ez)));
            LoaderContract.Require((await runtime.Modules.Call(caller, Startup, ObjectExtension)).Equals(Term.String(Beam)));
            var cwd = await runtime.Modules.Call(caller, PrimFile, GetCwd);
            LoaderContract.Require(cwd.Equals(await runtime.Modules.Call(caller, FileApi, GetCwd)));
            var result = await runtime.Modules.Call(caller, Module, Start);
            LoaderContract.Require(result is TupleTerm { Items: [Atom { Name: Ok }, Pid] });
            LoaderContract.Require((await runtime.Modules.Call(caller, Module, GetPath)).Equals(Term.Tuple(Term.A(Ok), Nil.Value)));
            LoaderContract.Require((await runtime.Modules.Call(caller, Module, GetCwd)).Equals(cwd));
        }
        );
        runtime.AssertManagedOnly();
    }

    private static async Task Denied(IEnumerable<RuntimeModuleSelection> modules, RuntimeLibraryStartupOptions options)
    {
        try
        {
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules), options, default);
        }
        catch (InvalidOperationException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }
}
