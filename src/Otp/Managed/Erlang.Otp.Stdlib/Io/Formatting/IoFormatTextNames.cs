// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class IoFormatTextNames
{
    internal const string Format = "format";
    internal const string Fwrite = "fwrite";
    internal const string FwriteG = "fwrite_g";
    internal const string Build = "build";
    internal const string BuildText = "build_text";
    internal const string NewLine = "nl";
    internal const string Limit = "chars_limit";
    internal const string Indent = "indentation";
    internal const string Keyfind = "keyfind";
    internal const string Length = "length";
    internal const string Slice = "slice";
    internal const string Grapheme = "next_grapheme";
    internal const string FloatList = "float_to_list";
    internal const string Short = "short";
    internal const string Iterator = "iterator";
    internal const string HiddenList = "[...]";
    internal const string HiddenTuple = "{...}";
    internal const string EmptyMap = "#{}";
    internal const string Association = " => ";
    internal const string Assignment = " = ";
    internal const string Separator = ",";
    internal const string Ellipsis = "...";
    internal const string DecimalPoint = ".";
    internal const string Exponent = "e";
    internal const string ExponentPlus = "e+";
    internal const string Negative = "-";
    internal const string IolistSize = "iolist_size";
    internal const int DefaultWidth = 80;
    internal const int DefaultPrecision = 6;
    internal const int DefaultBase = 10;
    internal const int MaximumBase = 36;
    internal const int Tab = 8;
    internal const int Latin1Mask = 255;
    internal const int InlineChunk = 4096;
    internal const int MaxFlatField = 1048576;
    internal static readonly (string Function, int Arity)[] LibraryExports = [
        (Format, 2), (Format, 3), (Fwrite, 2), (Fwrite, 3), (BuildText, 1), (BuildText, 2), (NewLine, 0)
    ];
    internal static readonly (string Function, int Arity)[] FormatterExports = [
        (Fwrite, 2), (Fwrite, 3), (FwriteG, 1), (Build, 1), (Build, 2), (Indent, 2)
    ];
}
