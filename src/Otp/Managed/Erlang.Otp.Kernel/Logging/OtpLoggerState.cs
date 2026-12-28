using System.Runtime.CompilerServices;

namespace Erlang.Otp;

internal sealed class OtpLoggerState
{
    private static readonly ConditionalWeakTable<ProcessRuntime, OtpLoggerState> States = new();
    public readonly object Gate = new();
    private MapTerm primary = OtpLoggerTerms.PrimaryDefaults();
    private readonly Dictionary<Atom, Term> inheritedLevels = new();

    public MapTerm Primary
    {
        get => primary;
        set
        {
            primary = value;
            inheritedLevels.Clear();
        }
    }
    public readonly Dictionary<Term, MapTerm> Handlers = new();
    public readonly List<Term> HandlerOrder = new();
    public readonly Dictionary<Atom, Term> ModuleLevels = new();

    private OtpLoggerState()
    {
        Handlers.Add(OtpLoggerTerms.Default, OtpLoggerTerms.HandlerDefaults(
            OtpLoggerTerms.Default,
            Term.A(OtpLoggerNames.LoggerStdH)
        ));
        HandlerOrder.Add(OtpLoggerTerms.Default);
    }

    public static OtpLoggerState For(ProcessRuntime runtime) => States.GetValue(runtime, _ => new());

    public void SetModuleLevel(Atom module, Term level)
    {
        inheritedLevels.Remove(module);
        ModuleLevels[module] = level;
    }

    internal bool Allow(Term level)
    {
        int severity = OtpLoggerTerms.Severity(level);
        lock (Gate)
            return severity <= OtpLoggerTerms.Severity(OtpLoggerTerms.Get(Primary, OtpLoggerNames.Level), true);
    }

    public bool Allow(Term level, Atom module, out bool cached)
    {
        int severity = OtpLoggerTerms.Severity(level);
        lock (Gate)
        {
            cached = ModuleLevels.TryGetValue(module, out var threshold)
                || inheritedLevels.TryGetValue(module, out threshold);
            if (!cached)
            {
                threshold = OtpLoggerTerms.Get(Primary, OtpLoggerNames.Level);
                inheritedLevels[module] = threshold;
            }

            return severity <= OtpLoggerTerms.Severity(threshold!, true);
        }
    }
}
