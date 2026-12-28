using System.Text.RegularExpressions;

namespace Erlang;

// A VM-owned managed reference. The separately admitted PCRE provider has its own resource kind.
internal sealed record ManagedFilenamePattern(Regex Expression, bool Unicode)
{
    internal Term CaptureCount => Term.I(Expression.GetGroupNumbers().Length - 1);
    internal Term UnicodeFlag => Term.I(Unicode ? 1 : 0);
}
