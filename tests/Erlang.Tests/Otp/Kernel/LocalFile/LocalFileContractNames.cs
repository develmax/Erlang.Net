namespace Erlang.Tests;

internal static class LocalFileContractNames
{
    internal const string FileApi = "file";
    internal const string Raw = "raw_file_io";
    internal const string ListLayer = "raw_file_io_list";
    internal const string Server = "file_io_server";
    internal const string PrimFile = "prim_file";
    internal const string PrimBuffer = "prim_buffer";
    internal const string Io = "io";
    internal const string Network = "net_kernel";
    internal const string Runtime = "erlang";
    internal const string Unicode = "unicode";
    internal const string ListsApi = "lists";
    internal const string Filename = "filename";
    internal const string GenServer = "gen_server";
    internal const string Proplists = "proplists";
    internal const string Root = "local-file-contract-";
    internal const string Folder = "dir";
    internal const string Open = "open";
    internal const string New = "new";
    internal const string Ok = "ok";
    internal const string ExceptionTag = "exception";
    internal const string DescriptorKey = "$fd";
    internal const string SelfKey = "$self";
    internal const string BufferKey = "$buf";
    internal const string PathKey = "p";
    internal const string BinaryKey = "b";
    internal const string NestedKey = "deep";
    internal const string Handle = "handle";
    internal const string Owner = "owner";
    internal const string BufferField = "r_buffer";
    internal const string SizeField = "r_ahead_size";
    internal const string Process = "process";
    internal const string Descriptor = "file_descriptor";
    internal const string ListType = "list";
    internal const string True = "true";
    internal const string False = "false";
    internal const string Undefined = "undefined";
    internal const string FileInfo = "file_info";
    internal const string Metadata = "module_info";
    internal const string Failure = "OTP local file contract failed";
    internal const int ModeIndex = 7;
    internal const int InfoArity = 14;
    internal const int ExportCount = 69;
    internal const int CaseCount = 1473;
    internal const int Exceptions = 90;
    internal const int GroupCount = 51;
    internal const string Fixture = "local_file_contract.etf";
    internal const string FixtureHash = "8D2AFF9464D53F821B3AB1691F3F0D7D65C50BBF68C82F2F4A5EFFABED1AC555";
    internal const string ImageRoot = "Erlang.Tests.LocalFiles.";
    internal const string ImageEnd = ".beam";
    internal const string RequestTag = "io_request";
    internal const string ReplyTag = "io_reply";
    internal const string Units = "units";
    internal const string Refusal = "otp/local-file-selection-and-access";
    internal const string ManagedCase = "otp/local-file-managed";
    internal const string OriginalCase = "otp/local-file-original";
    internal const string ManagedOwner = "otp/local-file-owner-managed";
    internal const string OriginalOwner = "otp/local-file-owner-original";
    internal static readonly string[] FileImports = ["epp", "erl_eval", "erl_posix_msg", "gen_tcp", "io_lib", "ram_file", "socket"];
    internal static readonly string[] IoImports = ["erl_parse", "io_lib"];
    internal static readonly Dictionary<string, string> Images = new()
    {
        [FileApi] = "FFA402956B4511DCDC9163E83721EF1F6581105F329C1AF50B2A9DDE4FDE4DCD",
        [Raw] = "4AD9E66184E4DC747E08CCE880DE2B0E8A503023CD34B63BAD90F30FDA4700B8",
        [ListLayer] = "F28187AAF1B10CBCF7CBA1BA479713F50ACE4139E3AAE83D7CF4241DA3B9C23A",
        [Io] = "3D6BB9FE8D202FD283376522A8F66E9D09D60D95F2A64235CB0FB4AB4B13FE23"
    };
}
