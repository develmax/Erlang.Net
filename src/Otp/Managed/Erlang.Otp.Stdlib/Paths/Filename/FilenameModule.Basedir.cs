// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using D = Erlang.FilenameDirectories;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule
{
    private async ValueTask<Term> BaseDirectory(IReadOnlyList<Term> arguments)
    {
        if (arguments[0] is not Atom type || !IsList(arguments[1]) && !IsBinary(arguments[1])
            || arguments.Count == 3 && arguments[2] is not MapTerm)
            throw Clause(Basedir, arguments.Count == 2 ? L.BasedirClause : L.BasedirOptions, arguments.ToArray());

        var options = arguments.Count == 3 ? (MapTerm)arguments[2] : null;
        string platform = windows ? Windows : darwin ? Darwin : Linux;
        if (options is not null && options.TryGet(A(OsNativeNames.Module), out var selected)
            && selected is Atom { Name: Linux or Windows or Darwin } choice)
            platform = choice.Name;

        Term name = arguments[1];
        using (Site(Basedir, 3, L.BasedirName))
        {
            if (options is not null)
            {
                options.TryGet(A(VersionKey), out var version);
                if (platform == Windows && options.TryGet(A(Author), out var author))
                    name = await JoinAll(version is null ? Term.List(author!, name) : Term.List(author!, name, version));
                else if (version is not null)
                    name = await JoinAll(Term.List(name, version));
            }
        }

        Term parent;
        using (Site(Basedir, 3, L.BasedirBase))
        {
            parent = platform switch
            {
                Windows => await WindowsDirectory(type),
                Darwin => await DarwinDirectory(type),
                _ => await LinuxDirectory(type)
            };
        }

        if (type.Name is SiteData or SiteConfig)
        {
            var result = new List<Term>();
            foreach (var path in Cons.Items(parent))
                result.Add(await JoinAll(Term.List(path, name)));

            return Cons.From(result);
        }

        return (type.Name, platform) switch
        {
            (UserLog, Linux) => await JoinAll(Term.List(parent, name, Term.String(D.LinuxLog))),
            (UserLog, Windows) => await JoinAll(Term.List(parent, name, Term.String(D.WindowsLog))),
            (UserCache, Windows) => await JoinAll(Term.List(parent, name, Term.String(D.WindowsCache))),
            _ => await JoinAll(Term.List(parent, name))
        };
    }

    private async ValueTask<Term> EnvironmentValue(string key, Term fallback)
    {
        var result = await Call(OsNativeNames.Module, OsNativeNames.GetEnv, Term.String(key));

        return result is Nil or Atom { Name: False } ? fallback : result;
    }

    private async ValueTask<Term> HomePath(string directory)
    {
        Term home = await Call(OsNativeNames.Module, OsNativeNames.GetEnv, Term.String(InitializationNames.HomeVariable));
        if (home is Atom { Name: False })
        {
            Term argument;
            using (Site(JoinHome, 1, L.Home))
                argument = await Call(InitializationNames.Module, InitializationNames.GetArgument, A(InitializationNames.Home));
            if (argument is not TupleTerm { Items: [Atom { Name: Ok }, Cons { Head: Cons { Head: var value, Tail: Nil }, Tail: Nil }] })
                throw At(
                    Term.Tuple(A(BadMatch), argument),
                    JoinHome,
                    Term.I(1),
                    L.Home
                );
            home = value;
        }

        return await JoinPair(home, Term.String(directory));
    }

    private async ValueTask<Term> LinuxDirectory(Atom type)
    {
        if (type.Name is SiteData or SiteConfig)
        {
            var paths = type.Name == SiteData
                ? await EnvironmentValue(D.XdgDataDirs, Term.String(D.DataDirs))
                : await EnvironmentValue(D.XdgConfigDirs, Term.String(D.ConfigDirs));

            return await Call(
                StringFloatNativeNames.Module,
                Lexemes,
                paths,
                Term.String(Colon)
            );
        }

        var (key, defaultPath) = type.Name switch
        {
            UserData => (D.XdgDataHome, D.DataHome),
            UserConfig => (D.XdgConfigHome, D.ConfigHome),
            UserCache or UserLog => (D.XdgCacheHome, D.CacheHome),
            _ => throw Unexpected(
                BasedirLinux,
                1,
                L.BasedirLinuxClause,
                type
            )
        };
        // getenv/3 evaluates the home-relative default even if the variable exists.
        Term fallback;
        using (Site(OsNativeNames.GetEnv, 3, L.GetEnv))
            fallback = await HomePath(defaultPath);

        return await EnvironmentValue(key, fallback);
    }

    private ValueTask<Term> DarwinDirectory(Atom type)
        => type.Name switch
        {
            UserData or UserConfig => HomePath(D.LibrarySupport),
            UserCache => HomePath(D.LibraryCaches),
            UserLog => HomePath(D.LibraryLogs),
            SiteData or SiteConfig => ValueTask.FromResult(Term.List(Term.String(D.SiteSupport))),
            _ => throw Unexpected(
                BasedirDarwin,
                1,
                L.BasedirDarwinClause,
                type
            )
        };

    private async ValueTask<Term> WindowsDirectory(Atom type)
    {
        Term appData = await EnvironmentValue(D.AppData, Nil.Value);
        if (appData is Nil)
        {
            return type.Name switch
            {
                UserConfig => await HomePath(D.Roaming),
                UserData or UserCache or UserLog => await HomePath(D.Local),
                SiteData or SiteConfig => Nil.Value,
                _ => throw Unexpected(
                    BasedirWindows,
                    1,
                    L.NoAppData,
                    type
                )
            };
        }

        return type.Name switch
        {
            UserConfig => appData,
            UserData or UserCache or UserLog => await EnvironmentValue(D.LocalAppData, appData),
            SiteData or SiteConfig => Nil.Value,
            _ => throw Unexpected(
                BasedirWindows,
                1,
                L.BasedirWindowsClause,
                type
            )
        };
    }
}
