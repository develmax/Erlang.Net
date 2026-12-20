using System.Runtime.CompilerServices;

namespace Erlang.Otp;

internal sealed class OtpApplicationEnvironment
{
    private static readonly ConditionalWeakTable<ProcessRuntime, OtpApplicationEnvironment> States = new();
    private readonly object gate = new();
    private readonly Dictionary<(Term Application, Term Key), Term> values = new();

    public static OtpApplicationEnvironment For(ProcessRuntime runtime) => States.GetValue(runtime, _ => new());

    internal void Install(Term application, IReadOnlyDictionary<Term, Term> settings)
    {
        lock (gate)
            foreach (var pair in settings)
                values[(application, pair.Key)] = pair.Value;
    }

    internal void Unload(Term application)
    {
        lock (gate)
            foreach (var key in values.Keys.Where(key => key.Application.Equals(application)).ToArray())
                values.Remove(key);
    }

    public Term Get(Term application, Term key, Term? fallback = null)
    {
        lock (gate)
        {
            if (values.TryGetValue((application, key), out var value))
                return fallback is null ? Term.Tuple(OtpLoggerTerms.Ok, value) : value;
        }

        return fallback ?? OtpLoggerTerms.Undefined;
    }

    public Term Set(Term application, Term key, Term value)
    {
        lock (gate)
            values[(application, key)] = value;

        return OtpLoggerTerms.Ok;
    }

    public Term Unset(Term application, Term key)
    {
        lock (gate)
            values.Remove((application, key));

        return OtpLoggerTerms.Ok;
    }
}
