// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.

namespace Erlang.Otp;

internal sealed partial class ProcLibReportPrettyPrinter
{
    private readonly Func<MapTerm, IReadOnlyList<KeyValuePair<Term, Term>>>? formatEntries;

    private readonly Func<Term, Term, Term>? formatAtom;

    private Term AtomText(Term value, Term encoding)
        => formatAtom is null ? ProcLibReportAtomWriter.Write(value, encoding) : formatAtom(value, encoding);

    internal ProcLibReportPrettyPrinter(
        ProcessRuntime owner,
        bool strings,
        Func<MapTerm, IReadOnlyList<KeyValuePair<Term, Term>>> entries,
        Func<Term, Term, Term>? atom = null
    ) : this(owner, strings, owner.PrintableRange == RuntimePrintableRange.Unicode)
    {
        formatEntries = entries;
        formatAtom = atom;
    }
}
