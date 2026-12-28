// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.OsNames;
using L = Erlang.OsLines;

namespace Erlang;

internal sealed partial class OsModule
{
    private async ValueTask<Term> FindOnPath(Term name)
    {
        Term path;
        using (Site(Find, 1, L.Lookup))
            path = await GetEnvironment([Term.String(PathVariable), Nil.Value]);

        return await FindExecutable(name, path);
    }

    private async ValueTask<Term> FindExecutable(Term name, Term path)
    {
        bool windows;
        using (Site(Extensions, 0, L.Extensions))
        {
            var type = await SystemInfo(RuntimeBootstrapSystemInfo.OsType);
            windows = type switch
            {
                TupleTerm { Items: [Atom { Name: Win32 }, _] } => true,
                TupleTerm { Items: [Atom { Name: Unix }, _] } => false,
                _ => throw Error(Term.Tuple(A(ErlangErrorReasons.CaseClause), type))
            };
        }

        Term kind;
        using (Site(Find, 2, L.PathType))
            kind = await Call(FilenameLibraryNames.Module, PathType, name);
        if (kind is not Atom { Name: Relative })
        {
            using var site = Site(Find, 2, L.VerifyGiven);

            return await VerifyExecutable(name, windows) ?? A(ErlangBooleanAtoms.False);
        }

        Term bases;
        using (Site(Find, 2, L.Split))
            bases = await SplitPath(path, windows);
        foreach (var directory in Cons.Items(bases))
        {
            Term candidate;
            using (Site(Search, 3, L.Join))
                candidate = await Call(
                    FilenameLibraryNames.Module,
                    Join,
                    directory,
                    name
                );
            using var check = Site(Search, 3, L.VerifyRelative);
            if (await VerifyExecutable(candidate, windows) is { } complete)
                return complete;
        }

        return A(ErlangBooleanAtoms.False);
    }

    private async ValueTask<Term?> VerifyExecutable(Term name, bool windows)
    {
        if (windows)
        {
            foreach (var extension in WindowsSuffixes)
            {
                if (await CheckFile(name, Term.String(extension)) is { } result)
                    return result;
            }
            // OTP attempts the supplied extension only after all appended forms.
            bool fullName = false;
            using (Site(Verify, 3, L.Lowercase))
            {
                var lower = await Call(StringFloatNativeNames.Module, Lowercase, name);
                foreach (var extension in WindowsSuffixes)
                {
                    using var site = Site(CanBeFull, 2, L.Suffix);
                    if (await Call(
                        ListModuleNames.Module,
                        Suffix,
                        Term.String(extension),
                        lower
                    )
                        is Atom { Name: ErlangBooleanAtoms.True })
                    {
                        fullName = true;
                        break;
                    }
                }
            }
            if (!fullName)
                return null;
        }

        return await CheckFile(name, Nil.Value);
    }

    private async ValueTask<Term?> CheckFile(Term name, Term extension)
    {
        Term path;
        using (Site(Verify, 3, L.Append))
            path = await Bif(ErtsInternalProtocol.Append, name, extension);
        using var site = Site(Verify, 3, L.FileInfo);
        var info = await Call(FileNameEncodingNames.Module, FileFunctionNames.ReadFileInfo, path);

        return RegularFile(info) is { } record && record.Items[FileInformationLayout.ModeIndex] is Integer mode && (mode.Value & ExecuteBits) != 0
            ? path : null;
    }

    private static TupleTerm? RegularFile(Term result)
        => result is TupleTerm
        {
            Items: [Atom { Name: FileProtocol.Ok },
            TupleTerm { Items.Count: FileInformationLayout.Arity, Items: [Atom { Name: FileProtocol.FileInfo }, _, Atom { Name: Regular }, ..] } record]
        }
            ? record : null;

    private async ValueTask<Term> SplitPath(Term path, bool windows)
    {
        Term reversed = Nil.Value;
        if (windows)
        {
            using var site = Site(Split, 1, L.Cwd);
            var answer = await Call(FileNameEncodingNames.Module, FileFunctionNames.GetCwd);
            if (answer is not TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, var cwd] })
                throw Error(Term.Tuple(A(ErlangErrorReasons.BadMatch), answer));
            reversed = Term.List(cwd);
        }

        var separator = Term.I(windows ? ';' : ':');
        Term characters = Nil.Value;
        int work = 0;
        while (path is Cons cell)
        {
            if (++work == PrimFileEncodingNames.WorkSlice)
            {
                work = 0;
                await context.BumpReductionsAsync(PrimFileEncodingNames.WorkSlice);
            }
            if (cell.Head.Equals(separator))
            {
                reversed = new Cons(await Element(characters), reversed);
                characters = Nil.Value;
            }
            else
                characters = new Cons(cell.Head, characters);
            path = cell.Tail;
        }
        if (path is not Nil)
        {
            using var site = Site(Split, 4, L.SplitClause);
            throw context.CaptureSourceFailure(new ErlangException(ErlangErrorReasons.FunctionClause),
                [path, separator, characters, reversed]);
        }

        return await Call(
            ListModuleNames.Module,
            Reverse,
            reversed,
            Term.List(await Element(characters))
        );
    }

    private async ValueTask<Term> Element(Term reversed)
    {
        if (reversed is Nil)
            return Term.String(PathDot);
        if (reversed is Cons { Head: Integer last } cell && last.Value == '"')
        {
            var value = await Call(ListModuleNames.Module, Reverse, cell.Tail);

            return value is Cons { Head: Integer first } item && first.Value == '"'
                ? item.Tail : await Bif(ErtsInternalProtocol.Append, value, Term.List(last));
        }

        return await Call(ListModuleNames.Module, Reverse, reversed);
    }
}
