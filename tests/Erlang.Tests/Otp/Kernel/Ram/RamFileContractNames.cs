namespace Erlang.Tests;

internal static class RamFileContractNames
{
    internal const string Module = "ram_file";
    internal const string Runtime = "erlang";
    internal const string FileApi = "file";
    internal const string Lists = "lists";
    internal const string Metadata = "module_info";
    internal const string Descriptor = "file_descriptor";
    internal const string Open = "open";
    internal const string PortInfo = "port_info";
    internal const string Connected = "connected";
    internal const string Missing = "undefined";
    internal const string NoHandle = "none";
    internal const string Flag = "process_flag";
    internal const string TrapExit = "trap_exit";
    internal const string Enabled = "true";
    internal const string Returned = "returned";
    internal const string Raised = "raised";
    internal const string Ok = "ok";
    internal const string Line = "line";
    internal const string Other = "other";
    internal const string Fixture = "ram_file_contract.etf";
    internal const string ImageHash = "3EDFD3FBBFFC0C41BCE1115BA584234525158266DCC70F8C9CA97B75613BC351";
    internal const string Digest = "2244EF2E9FA4717E7521D2F3A4481794ABB87695908432CA87E73D91FEE8C494";
    internal const string Failure = "In-memory file contract mismatch";
    internal const int Signatures = 18;
    internal const int Groups = 19;
    internal const int Operations = 354;
    internal static readonly string[] Dependencies = [Runtime, FileApi, Lists];
}
