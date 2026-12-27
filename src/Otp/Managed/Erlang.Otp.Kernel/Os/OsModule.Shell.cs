// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.OsNames;
using L = Erlang.OsLines;

namespace Erlang;

internal sealed partial class OsModule
{
    private async ValueTask<Term> Initialize()
    {
        Term configured;
        using (Site(InitializeShell, 0, L.Application))
            configured = await Call(
                ApplicationLibraryNames.Module,
                ApplicationApi.GetEnv,
                A(Kernel),
                A(ShellOption)
            );
        Term shell;
        if (configured is Atom { Name: ErtsInternalProtocol.Undefined })
        {
            using var site = Site(InitializeShell, 0, L.DefaultShell);
            shell = await ChooseShell(await Call(OsNativeNames.Module, OsNativeNames.Type));
        }
        else if (configured is TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, var value] })
            shell = value;
        else
        {
            using var site = Site(InitializeShell, 0, L.Application);
            throw Error(Term.Tuple(A(ErlangErrorReasons.CaseClause), configured));
        }

        return await Call(
            PersistentTermNativeNames.Module,
            Put,
            A(ShellKey),
            shell
        );
    }

    private async ValueTask<Term> ChooseShell(Term type)
    {
        if (type is TupleTerm { Items: [Atom { Name: Win32 }, var family] })
        {
            using var site = Site(InitializeShell, 1, L.WindowsEnvironment);
            var value = await Call(OsNativeNames.Module, OsNativeNames.GetEnv, Term.String(ShellVariable));

            return value is Atom { Name: ErlangBooleanAtoms.False }
                ? Term.String(family is Atom { Name: LegacyWindows } ? LegacyShell : DefaultShell) : value;
        }
        foreach (var candidate in UnixShells)
        {
            using var site = Site(InitializeShell, 1, candidate == UnixShells[0] ? L.FirstShell : L.SecondShell);
            var path = Term.String(candidate);
            var info = await Call(
                FileNameEncodingNames.Module,
                FileFunctionNames.ReadFileInfo,
                path,
                Term.List(A(FileProtocol.Raw))
            );
            if (RegularFile(info) is not null)
                return path;
        }

        return Term.String(UnixShells[0]);
    }

    private async ValueTask<(Term Name, Term Options, Term Input, BitString End)> Prepare(Term type, Term command, Term status)
    {
        bool windows = type is TupleTerm { Items: [Atom { Name: Win32 }, _] };
        Term shell;
        using (Site(MakeCmd, 3, windows ? L.WindowsShell : L.UnixShell))
            shell = await Call(PersistentTermNativeNames.Module, Get, A(ShellKey));

        var options = new List<Term>
        {
            A(PortNames.Binary), A(PortNames.MergeStandardError), A(PortNames.Stream), A(PortNames.ReadOnlyOption), A(PortNames.Hide)
        };
        Term name;
        if (windows)
        {
            using var site = Site(MakeCmd, 3, L.WindowsCommand);
            name = await Call(ListModuleNames.Module, Concat, Term.List(shell, Term.String(WindowsArguments), command));
        }
        else
        {
            name = Nil.Value;
            options.Add(A(PortNames.WriteOnlyOption));
        }

        if (status is Atom { Name: ErlangBooleanAtoms.True })
            options.Add(A(PortNames.ExitStatus));
        if (windows)
            return (name, Cons.From(options), Nil.Value, new BitString([]));

        using (Site(MakeCmd, 3, L.UnixCommand))
            name = await Bif(ErtsInternalProtocol.Append, shell, Term.String(UnixArguments));
        Term bytes;
        using (Site(MakeCmd, 3, L.UnixInput))
            bytes = await Call(UnicodeNativeNames.Module, UnicodeNativeNames.ToBinary, command);
        var echo = status is Atom { Name: ErlangBooleanAtoms.True } ? Term.List(Term.String(UnixStatus)) : Nil.Value;
        var input = Term.List(
            Term.String(UnixStart),
            bytes,
            Term.String(UnixSeparator),
            echo,
            Term.String(UnixEnd)
        );

        return (name, Cons.From(options), input, new BitString([EndMarker]));
    }
}
