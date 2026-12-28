internal static class DirectOtpUtilityNames
{
    internal const string Environment = "rec_env";
    internal const string Versions = "versions";
    internal const string NameServer = "asn1ct_name";
    internal const string Rand = "rand";
    internal const string Unicode = "unicode";
    internal const string SpawnBody = "-start/0-fun-0-";
    internal const string Receive = "receive";
    internal const string Requests = "req";
    internal const string ServerLoop = "name_server_loop";
    internal const string NewKey = "new_key";
    internal const string Get = "get";
    internal const string RecursiveBinder = "-bind_recursive/4-anonymous-1-";
    internal const string RecursiveValue = "-bind_recursive/4-anonymous-0-";
    internal const string OuterEnvironment = "Env";
    internal const string Binder = "F";
    internal const string BoundValue = "V";
    internal const string TruncateCall = "erlang:trunc/1";

    internal static bool Allowed(string module, string key) => module switch
    {
        Environment => key is DirectOtpSsaNames.MapPut or "maps:take/2" or "maps:merge/2"
            or "rand:export_seed/0" or "rand:seed/2" or "rand:uniform/1",
        Versions => key is "erlang:integer_to_binary/1" or "string:is_empty/1" or "string:split/3"
            or "string:to_integer/1" or "unicode:characters_to_binary/1",
        NameServer => key is "erlang:list_to_atom/1" or "erlang:list_to_integer/1" or "erlang:monitor/2"
            or "erlang:self/0" or "erlang:spawn_link/1" or "lists:concat/1",
        _ => false
    };
}
