// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class IoTermWriterNames
{
    internal const string Write = "write";
    internal const string WriteMap = "write_map";
    internal const string WriteOne = "write1";
    internal const string WriteAtom = "write_atom";
    internal const string AtomLatin = "write_atom_as_latin1";
    internal const string MaybeQuoted = "write_possibly_quoted_atom";
    internal const string QuoteAtom = "quote_atom";
    internal const string NameChars = "name_chars";
    internal const string WriteString = "write_string";
    internal const string LatinString = "write_latin1_string";
    internal const string UnicodeString = "write_unicode_string";
    internal const string EscapeString = "write_string_as_latin1";
    internal const string StringBody = "write_string1";
    internal const string StringChar = "string_char";
    internal const string WriteChar = "write_char";
    internal const string UnicodeChar = "write_unicode_char";
    internal const string LatinChar = "write_latin1_char";
    internal const string EscapeChar = "write_char_as_latin1";
    internal const string CharList = "char_list";
    internal const string LatinList = "latin1_char_list";
    internal const string DeepChars = "deep_char_list";
    internal const string DeepLatin = "deep_latin1_char_list";
    internal const string DeepUnicode = "deep_unicode_char_list";
    internal const string PrintableLatin = "printable_latin1_list";
    internal const string PrintableUnicode = "printable_unicode_list";
    internal const string AllowUnicode = "unicode_as_unicode";
    internal const string AllowLatin = "latin1";
    internal const string EscapeUnicode = "unicode_as_latin1";
    internal const string True = "true";
    internal const string False = "false";
    internal const string EmptyList = "[]";
    internal const string EmptyTuple = "{}";
    internal const string EmptyMap = "#{}";
    internal const string MapArrow = " => ";
    internal const string RecordAssign = " = ";
    internal const string Comma = ",";
    internal const string PortList = "port_to_list";
    internal const string PidList = "pid_to_list";
    internal const string MapIterator = "iterator";
    internal const string MapNext = "next";
    internal const string MapEnd = "none";
    internal const string MapOrder = "undefined";
    internal const string EscapeStart = "\\x{";
    internal const string SpaceLiteral = "$\\s";
    internal const int MinNonAscii = 160;
    internal const int LatinMax = 255;
    internal const int HighSurrogate = 55296;
    internal const int LowSurrogateEnd = 57343;
    internal const int LastBmpCodePoint = 65533;
    internal const int SupplementaryStart = 65536;
    internal const int UnicodeMax = 1114111;

    internal static readonly (string Function, int Arity)[] Exports =
    [
        (Write, 1),
        (WriteAtom, 1),
        (AtomLatin, 1),
        (QuoteAtom, 2),
        (WriteString, 1),
        (WriteString, 2),
        (LatinString, 1),
        (LatinString, 2),
        (EscapeString, 1),
        (EscapeString, 2),
        (UnicodeString, 1),
        (WriteChar, 1),
        (UnicodeChar, 1),
        (LatinChar, 1),
        (EscapeChar, 1),
        (CharList, 1),
        (LatinList, 1),
        (DeepChars, 1),
        (DeepLatin, 1),
        (DeepUnicode, 1),
        (PrintableLatin, 1),
        (PrintableUnicode, 1)
    ];
}
