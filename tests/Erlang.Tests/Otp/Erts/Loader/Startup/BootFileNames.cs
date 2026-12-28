namespace Erlang.Tests;

internal static class BootFileNames
{
    internal const string Selection = "otp/loader-boot-file-selection";
    internal const string Admission = "otp/loader-boot-file-admission";
    internal const string Race = "otp/loader-boot-file-race";
    internal const string ServerCase = "otp/loader-boot-code-server";
    internal const string CodeCase = "otp/loader-boot-code-loading";
    internal const string Failure = "Code loader boot handoff mismatch";
    internal const string Root = "erl-boot-origin-";
    internal const string Source = "Erlang.Tests.LoaderBoot.";
    internal const string Extension = ".beam";
    internal const string Runtime = "erlang";
    internal const string Init = "init";
    internal const string Server = "code_server";
    internal const string Code = "code";
    internal const string Dictionary = "orddict";
    internal const string Pending = "dict";
    internal const string PairedCase = "otp/loader-boot-paired";
    internal const string Contract = "boot_file_contract.etf";
    internal const string Digest = "320373A4FA638F3961D64EB066CB81E8286CB5A5407B2CFB258891DAAE74D02A";
    internal const string Fetch = "fetch_loaded";
    internal const string Loader = "erl_prim_loader";
    internal const string StartLink = "start_link";
    internal const string SetPath = "set_path";
    internal const string Start = "start";
    internal const string Inspect = "process_info";
    internal const string Messages = "messages";
    internal const string Stack = "current_stacktrace";
    internal const string Choice = "code_path_choice";
    internal const string Strict = "strict";
    internal const string Embedded = "embedded";
    internal const string Ets = "ets";
    internal const string PrimZip = "prim_zip";
    internal const string PrimFile = "prim_file";
    internal const string Zlib = "zlib";
    internal const string Maps = "maps";
    internal const string Lists = "lists";
    internal const string Filename = "filename";
    internal const string Persistent = "persistent_term";
    internal const string Os = "os";
    internal const string FileApi = "file";
    internal const string Unicode = "unicode";
    internal const string Io = "io";
    internal const string Library = "io_lib";
    internal const string Features = "erl_features";
    internal const string Stop = "stop";
    internal const string Ok = "ok";
    internal const string Error = "error";
    internal const string Normal = "normal";
    internal const string False = "false";
    internal const string Loaded = "is_loaded";
    internal const string Which = "which";
    internal const string Ensure = "ensure_modules_loaded";
    internal const string New = "new";
    internal const string Missing = "missing_synthetic_loader_probe_2750";
    internal const string NoFile = "nofile";
    internal const string BadName = "not_orddict.beam";
    internal const int Deadline = 15;
    internal static readonly Dictionary<string, string> Images = new()
    {
        [Code] = "0493E0BA475921396DC6098A0572CE22203AF6285DDFFA9013819C8A3E88ECD4",
        [Server] = "5C82EA136BDDBC5CDC57454AB6ED3ED6125442ED6444FAF519C2D9CFA566ADE7",
        [Pending] = "BEB076B842BCAC4B2B4F6FA1FBC7A6D8DC3DD7AD79BDD5FB89B8BD78909C2C85",
        [Dictionary] = "596EFA8ED50C9344D9D6A169D96B0312B49301DC409F264A5C956472B6BD2825"
    };
}
