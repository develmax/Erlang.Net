// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_scan.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class ErlScannerVocabulary
{
    internal const string True = "true";
    internal const string False = "false";
    internal const string Member = "member";

    private static readonly HashSet<string> Fixed = new(StringComparer.Ordinal)
    {
        "after", "begin", "case", "try", "cond",
        "catch", "andalso", "orelse", "end", "fun",
        "if", "let", "of", "receive", "when",
        "bnot", "not", "div", "rem", "band",
        "and", "bor", "bxor", "bsl", "bsr",
        "or", "xor"
    };

    internal static bool Contains(Term word) => word is Atom atom && Fixed.Contains(atom.Name);
}
