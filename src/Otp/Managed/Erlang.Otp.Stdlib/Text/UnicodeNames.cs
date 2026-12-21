namespace Erlang;

internal static class UnicodeNames
{
    internal const string CharactersToNfcBinary = "characters_to_nfc_binary";
    internal const string CharactersToNfcList = "characters_to_nfc_list";
    internal const string CharactersToNfdBinary = "characters_to_nfd_binary";
    internal const string CharactersToNfdList = "characters_to_nfd_list";
    internal const string CharactersToNfkcBinary = "characters_to_nfkc_binary";
    internal const string CharactersToNfkcList = "characters_to_nfkc_list";
    internal const string CharactersToNfkdBinary = "characters_to_nfkd_binary";
    internal const string CharactersToNfkdList = "characters_to_nfkd_list";
    internal const string Connector = "connector";
    internal const string Letter = "letter";
    internal const string Mark = "mark";
    internal const string Modifier = "modifier";
    internal const string NonSpacing = "non_spacing";
    internal const string Number = "number";
    internal const string Other = "other";
    internal const string Punctuation = "punctuation";
    internal const string SpacingCombining = "spacing_combining";

    internal const string ConversionPrefix = "characters_to_";
    internal const string NormalizationPrefix = "characters_to_nf";
    internal const string BinarySuffix = "_binary";

    internal const int ReadBomClauseLine = 386;
    internal const int WriteBomClauseLine = 416;
    internal const int WhitespaceFastPathLimit = 5000;

    internal const int HighSurrogateEnd = 0xdbff;
    internal const int LowSurrogateStart = 0xdc00;
    internal const int FirstSupplementaryScalar = 0x10000;
    internal const int SurrogatePayloadBits = 10;
    internal const int LastPlane = 16;
    internal const int LastPreSurrogateByte = 0xd7;
    internal const int FirstPostSurrogateByte = 0xe0;
    internal const int HighSurrogatePrefix = 0x36;
    internal const int LowSurrogatePrefix = 0x37;

    internal const string StackErrorInfo = "error_info";
    internal const string StackModule = "module";
    internal const string ErrorFormatter = "erl_stdlib_errors";
    internal const string StackFile = "file";
    internal const string StackLine = "line";
    internal const int BadArgumentLine = 1373;
    internal const int ErrorLine = 1376;

    internal const string Utility = "unicode_util";
    internal const string Binary = "characters_to_binary";
    internal const string List = "characters_to_list";
    internal const string BinaryTrap = "characters_to_binary_int";
    internal const string ListTrap = "characters_to_list_int";
    internal const string Bom = "bom_to_encoding";
    internal const string EncodingBom = "encoding_to_bom";
    internal const string SevenBit = "bin_is_7bit";
    internal const string Category = "category";
    internal const string Whitespace = "is_whitespace";
    internal const string Start = "is_id_start";
    internal const string Continue = "is_id_continue";
    internal const string Latin1 = "latin1";
    internal const string Utf8 = "utf8";
    internal const string Utf16 = "utf16";
    internal const string Utf32 = "utf32";
    internal const string Unicode = "unicode";
    internal const string Big = "big";
    internal const string Little = "little";
    internal const string Incomplete = "incomplete";
    internal const int Maximum = 0x10ffff;
    internal const int SurrogateStart = 0xd800;
    internal const int SurrogateEnd = 0xdfff;
    internal const int ChunkBytes = 8192;
    internal const int NormalizationRow = 200;
    internal const int WorkSlice = 1024;
    internal const int BitsPerByte = 8;
    internal const string SourceFile = "unicode.erl";
}
