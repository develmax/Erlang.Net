namespace Erlang.Tests;

internal static class ZlibContractNames
{
    internal const string Module = "zlib";
    internal const string Runtime = "erlang";
    internal const string Metadata = "module_info";
    internal const string Loader = "on_load";
    internal const string Open = "open";
    internal const string Close = "close";
    internal const string SelfMarker = "$self";
    internal const string StreamMarker = "$z";
    internal const string StreamResult = "stream";
    internal const string Ok = "ok";
    internal const string Normal = "normal";
    internal const string ExceptionTag = "exception";
    internal const string NotInitialized = "not_initialized";
    internal const string Failure = "zlib compatibility check failed";
    internal const string Fixture = "zlib_contract.etf";
    internal const string Digest = "824665734E7BCD8CC967FB2F5321EAC1682E5F54F8E50433853B12CC1020DFD6";
    internal const string LifetimeFixture = "zlib_lifetime.etf";
    internal const string LifetimeDigest = "6F1CA04BB115E152DA9B766552BA06FDC6848C580365EF36F0F4E4396BA3391E";
    internal const int Exports = 28;
    internal const int Groups = 181;
    internal const int Cases = 1227;
    internal const int Episodes = 4;
    internal const int WorkerSeconds = 15;
    internal const int GzipOsIndex = 9;
    internal const int WindowsOs = 10;
    internal const int UnixOs = 3;
    internal const byte MagicFirst = 0x1f;
    internal const byte MagicSecond = 0x8b;
    internal const string Gzip = "gzip";
    internal const string Deflate = "deflate";
}
