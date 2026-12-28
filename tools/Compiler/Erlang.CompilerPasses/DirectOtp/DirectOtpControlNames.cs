internal static class DirectOtpControlNames
{
    internal const string Generated = "generated";
    internal const string Location = "location";
    internal const string True = "true";
    internal const string False = "false";
    internal const string Throw = "throw";
    internal const string Try = "try";
    internal const string Catch = "catch";
    internal const string Ets = "ets";
    internal const string AndAlso = "andalso";
    internal const string Greater = ">";
    internal const string AtLeast = ">=";
    internal const string AtMost = "=<";
    internal const string GreaterCall = "erlang:>/2";
    internal const string AtLeastCall = "erlang:>=/2";
    internal const string AtMostCall = "erlang:=</2";
    internal const string AndAlsoCall = "erlang:andalso/2";
    internal const string ThrowCall = "erlang:throw/1";
    internal const string RaiseCall = "erlang:raise/3";
    internal const string BooleanCall = "erlang:is_boolean/1";
    internal const string AtomListCall = "erlang:atom_to_list/1";
    internal const string LookupCall = "ets:lookup/2";
    internal const string StartLinkCall = "ftp_sup:start_link/0";

    internal static bool Intrinsic(string key) => key is DirectOtpNames.IntegerGuardMfa or DirectOtpTraversalNames.ErrorCall
        or GreaterCall or AtLeastCall or AtMostCall or AndAlsoCall or ThrowCall;
}
