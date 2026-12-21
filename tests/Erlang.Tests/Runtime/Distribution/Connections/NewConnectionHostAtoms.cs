using Erlang;

namespace Erlang.Tests;

internal static class NewConnectionHostAtoms
{
    internal static readonly Atom Remote = Term.A(NewConnectionHostNames.Remote);
    internal static readonly Atom Local = Term.A(NewConnectionHostNames.Local);
    internal static readonly Atom BadArgument = Term.A(ErlangErrorReasons.BadArgument);
    internal static readonly Atom SystemLimit = Term.A(ErlangErrorReasons.SystemLimit);
    internal static readonly Atom Killed = Term.A(ProcessExitReasons.Killed);
}
