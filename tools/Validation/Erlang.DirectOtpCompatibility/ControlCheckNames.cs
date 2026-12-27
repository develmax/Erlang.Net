internal static class ControlCheckNames
{
    internal const string Run = "--control";
    internal const string Report = "report";
    internal const string Snmp = "snmpa_error";
    internal const string FtpSupervisor = "ftp_sup";
    internal const string Bits = "erl_bits";
    internal const string Validator = "megaco_config_misc";
    internal const string Ftp = "ftp_app";
    internal const string Handler = "direct_otp_report_probe";
    internal const string MissingModule = "missing_reporter";
    internal const string User = "user_err";
    internal const string Configuration = "config_err";
    internal const string Table = "snmp_agent_table";
    internal const string Setting = "error_report_mod";
    internal const string Ets = "ets";
    internal const string New = "new";
    internal const string Insert = "insert";
    internal const string Delete = "delete";
    internal const string Named = "named_table";
    internal const string Empty = "empty";
    internal const string Malformed = "malformed";
    internal const string Missing = "missing";
    internal const string NonAtom = "invalid";
    internal const string Installed = "handler";
    internal const string Extra = "extra";
    internal const string Ignore = "ignored";
    internal const int Modules = 4;
    internal const int Entries = 19;
    internal const int Cases = 6810;

    internal static bool Expected(string module, string[] imports) => module switch
    {
        Snmp => imports is [Ets],
        Ftp => imports is [FtpSupervisor],
        Bits => imports is [DirectCheckNames.ErlangModule],
        Validator => imports.Length == 0,
        _ => false
    };
}
