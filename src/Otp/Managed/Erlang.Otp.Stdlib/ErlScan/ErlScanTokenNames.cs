// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_scan.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class ErlScanTokenNames
{
    internal const string Category = "category";
    internal const string Symbol = "symbol";
    internal const string ContinuationLocation = "continuation_location";
    internal const string Continuation = "erl_scan_continuation";
    internal const string NoColumn = "no_col";
    internal const string FormatError = "format_error";
    internal const string Element = "element";
    internal const string Unterminated = "unterminated";
    internal const string Character = "char";
    internal const string Illegal = "illegal";
    internal const string Base = "base";
    internal const string Indentation = "indentation";
    internal const string Whitespace = "white_space";
    internal const string Adjacent = "string_concat";
    internal const string StringThing = "string_thing";
    internal const string String = "string";
    internal const string Atom = "atom";
    internal const string Sigil = "sigil";
    internal const string UnfinishedCharacter = "unterminated character";
    internal const string UnfinishedPrefix = "unterminated ";
    internal const string Starting = " starting with ";
    internal const string IllegalType = "illegal ~w";
    internal const string IllegalBase = "illegal base '~w'";
    internal const string BadIndent = "bad indentation in triple-quoted string";
    internal const string BadWhitespace = "not white space after start of triple-quoted string";
    internal const string BadConcat = "adjacent string literals without intervening white space";
    internal const string Triple = "triple-quoted string";
    internal const string TriplePrefix = "triple-quoted ";
    internal const string SigilSuffix = " sigil string";
    internal const string Flatten = "flatten";
    internal const string Write = "write";
    internal const string WriteString = "write_string";
    internal const string Format = "fwrite";
}
