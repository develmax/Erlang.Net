// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class FilelibSearchRules
{
    private const string Ebin = "ebin";
    private const string Priv = "priv";
    private const string Bin = "bin";
    private const string Src = "src";
    private const string Esrc = "esrc";
    private const string CSrc = "c_src";
    private const string Asn = "asn1";
    private const string AnyChild = "*";
    private const string BeamSuffix = ".beam";
    private const string ErlSuffix = ".erl";
    private const string YrlSuffix = ".yrl";
    private const string SourceSuffix = ".src";
    private const string SharedSuffix = ".so";
    private const string ObjectSuffix = ".o";
    private const string CSuffix = ".c";
    private const string InputSuffix = ".in";
    private const string AsnSuffix = ".asn1";

    internal static readonly Term Local = Rule(string.Empty, string.Empty);

    internal static async ValueTask<Term> Defaults(ProcessContext context)
    {
        var erl = Term.List(
            Rule(Ebin, Src),
            Rule(Ebin, Esrc),
            await Children(Src),
            await Children(Esrc)
        );
        var c = Term.List(
            Rule(Priv, CSrc),
            Rule(Priv, Src),
            Rule(Bin, CSrc),
            Rule(Bin, Src),
            Rule(string.Empty, Src)
        );
        var asn = Term.List(Rule(Ebin, Src), Rule(Ebin, Asn));

        return Cons.From(
            [
            Suffix(BeamSuffix, ErlSuffix, erl),
            Suffix(ErlSuffix, YrlSuffix, Nil.Value),
            Suffix(string.Empty, SourceSuffix, erl),
            Suffix(SharedSuffix, CSuffix, c),
            Suffix(ObjectSuffix, CSuffix, c),
            Suffix(string.Empty, CSuffix, c),
            Suffix(string.Empty, InputSuffix, Cons.From(Cons.Items(erl), c)),
            Suffix(BeamSuffix, AsnSuffix, asn),
            Local
        ],
            erl
        );

        async ValueTask<Term> Children(string directory)
            => Term.Tuple(
                Term.String(Ebin),
                await context.Runtime.Modules.Call(
                    context,
                    FilenameLibraryNames.Module,
                    FilenameNames.Join,
                    Term.String(directory),
                    Term.String(AnyChild)
                )
            );
    }

    private static Term Rule(string from, string to) => Term.Tuple(Term.String(from), Term.String(to));

    private static Term Suffix(string from, string to, Term rules)
        => Term.Tuple(Term.String(from), Term.String(to), rules);
}
