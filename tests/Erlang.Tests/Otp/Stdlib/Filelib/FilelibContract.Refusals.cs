using static Erlang.Tests.FilelibContractNames;

namespace Erlang.Tests;

internal static partial class FilelibContract
{
    internal static async Task Refusals()
    {
        MissingSelection(Module, Dependencies);
        MissingSelection(Re, RegexDependencies);
        MissingSelection(Loader, LoaderDependencies);
        var invalid = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartFileMetadataServer = true, AllowDirectoryCreation = true };
        await StartupRefusal(Selection(null), invalid);
        var incomplete = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartDirectoryServer = true };
        await StartupRefusal(FilenameContract.Selection(null), incomplete);

        var metadataOnly = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartFileMetadataServer = true };
        await using (var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(OsContract.Selection(null)), metadataOnly, default))
        {
            await OsContract.Exercise(
                vm,
                async context =>
            {
                using var tree = new FilelibTestTree();
                var result = await vm.Modules.Call(
                    context,
                    FileApi,
                    ListDir,
                    tree.Root
                );
                Require(result.Equals(Term.Tuple(Term.A(Error), Term.A(Unsupported))));
            }
            );
            vm.AssertManagedOnly();
        }

        await Run(
            null,
            async context =>
        {
            using var tree = new FilelibTestTree();
            var vm = context.Runtime;
            var path = await vm.Modules.Call(
                context,
                Filename,
                Join,
                tree.Root,
                Term.String(FilelibTestTree.Missing)
            );
            var denied = await vm.Modules.Call(
                context,
                FileApi,
                MakeDir,
                path
            );
            Require(denied.Equals(Term.Tuple(Term.A(Error), Term.A(Unsupported))));
            Require(!tree.Exists(FilelibTestTree.Missing));
            Require(!vm.LibrarySelection.Modules.Single(choice => choice.Module == PrimFile).Exports.Any(mfa => mfa.Name == MakeDir));
            foreach (string archive in new[] { "absent.ez", "test.ez/foo" })
                await UnsupportedCall(() => vm.Modules.Call(
                    context,
                    Loader,
                    ListDir,
                    Term.String(archive)
                ), ArchiveUnsupported);

            var unicode = Term.List(Term.A(Unicode));
            var options = Term.List(Term.Tuple(Term.A(Capture), Term.A(None)));
            foreach (string syntax in new[] { "(?i)a", "(?=abc)", "(a)\\1", "a++", "[[:digit:]]", "\\p{L}", "\\K", "a{,2}", "a{ 1 }" })
                await UnsupportedCall(() => vm.Modules.Call(
                    context,
                    Re,
                    Compile,
                    Term.String(syntax),
                    unicode
                ), FilenameRegexSyntax);
            await UnsupportedCall(() => vm.Modules.Call(
                context,
                Re,
                Compile,
                Nil.Value,
                Term.List(Term.A(Caseless))
            ), FilenameRegexOptions);
            await UnsupportedCall(() => vm.Modules.Call(
                context,
                Re,
                RunRegex,
                Nil.Value,
                Nil.Value,
                Nil.Value
            ), FilenameRegexOptions);
            var large = new BitString(new byte[OversizePattern]);
            await UnsupportedCall(() => vm.Modules.Call(
                context,
                Re,
                Compile,
                large,
                unicode
            ), FilenameRegexLimits);
            await UnsupportedCall(() => vm.Modules.Call(
                context,
                Re,
                RunRegex,
                Nil.Value,
                large,
                options
            ), FilenameRegexLimits);
            var subject = new BitString(new byte[OversizeSubject]);
            await UnsupportedCall(() => vm.Modules.Call(
                context,
                Re,
                RunRegex,
                subject,
                Nil.Value,
                options
            ), FilenameRegexLimits);

            var nested = Term.String("^(a+)+$");
            var result = (TupleTerm)await vm.Modules.Call(
                context,
                Re,
                Compile,
                nested,
                unicode
            );
            var compiled = (TupleTerm)result.Items[1];
            var text = new BitString(System.Text.Encoding.ASCII.GetBytes(new string('a', AdversarialLength) + "!"));
            Require(await vm.Modules.Call(
                context,
                Re,
                RunRegex,
                text,
                compiled,
                options
            ) is Atom { Name: NoMatch });
            var changed = compiled.Items.ToArray();
            changed[1] = Term.I(0);
            try
            {
                await vm.Modules.Call(
                    context,
                    Re,
                    RunRegex,
                    text,
                    Term.Tuple(changed),
                    options
                );
            }
            catch (ErlangException error) when (error.Reason is Atom { Name: BadArgument })
            {
                return;
            }

            throw new InvalidDataException(Failure);
        }
        );
    }

    private static async Task UnsupportedCall(Func<ValueTask<Term>> call, string diagnostic)
    {
        try
        {
            _ = await call();
        }
        catch (NotSupportedException error) when (error.Message.StartsWith(diagnostic, StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    private static void MissingSelection(string module, string[] dependencies)
    {
        foreach (var missing in dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(module, dependencies.Where(name => name != missing));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
    }

    private static async Task StartupRefusal(IEnumerable<RuntimeModuleSelection> selected, RuntimeLibraryStartupOptions options)
    {
        try
        {
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selected), options, default);
        }
        catch (InvalidOperationException error) when (error.Message.Contains(PrimFile, StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidDataException(Failure);
    }
}
