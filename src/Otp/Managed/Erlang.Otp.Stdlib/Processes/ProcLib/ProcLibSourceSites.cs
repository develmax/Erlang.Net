namespace Erlang.Otp;

// Source positions in the pinned OTP 29.2.1 stdlib proc_lib.erl.
// The validation macro and the subsequent spawn have distinct call sites.
internal static class ProcLibSourceSites
{
    internal static readonly Term Callback = Location(317);
    internal static readonly Term InitialApply = Location(333);
    internal static readonly Term Wake = Location(344);
    internal static readonly Term Fun = Location(246);
    internal static readonly Term Mfa = Location(269);
    private static readonly Term[] Checks = [Location(435), Location(512), Location(578)];
    private static readonly Term[] Calls = [Location(436), Location(514), Location(580)];

    internal static Term Validation(bool link, bool monitor) => Checks[link ? 1 : monitor ? 2 : 0];
    internal static Term Start(bool link, bool monitor) => Calls[link ? 1 : monitor ? 2 : 0];

    private static Term Location(int line) => Term.List(
        Term.Tuple(Term.A("file"), Term.String("proc_lib.erl")),
        Term.Tuple(Term.A("line"), Term.I(line))
    );
}
