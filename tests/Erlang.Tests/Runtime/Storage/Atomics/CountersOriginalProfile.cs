using System.Reflection;
using System.Text.Json;

namespace Erlang.Tests;

internal static class CountersOriginalProfile
{
    internal const string DebugPrefix = "Erlang.Tests.CountersOriginal421Debug.";
    private const string DebugProfileFile = "profile.json";
    private const int RequiredSchedulers = 1;
    private const int RequiredOnline = 1;

    internal static async Task<(string Prefix, bool DebugCompiled, int WordSize, int Schedulers, int Online, bool DebugHeader)> Select(
        ProcessContext context
    )
    {
        async Task<Term> Info(string field) => await context.Runtime.Modules.Call(
            context,
            OriginalCountersFields.Erlang,
            OriginalCountersFields.SystemInfo,
            Term.A(field)
        );
        int wordSize = OriginalCountersProtocol.Int(await Info(OriginalCountersFields.Wordsize));
        int schedulers = OriginalCountersProtocol.Int(await Info(OriginalCountersFields.Schedulers));
        int online = OriginalCountersProtocol.Int(await Info(OriginalCountersFields.SchedulersOnline));
        Term debugValue = await Info(OriginalCountersFields.DebugCompiled);
        CountersOriginalAccess.Require(debugValue is Atom { Name: OriginalCountersFields.True or OriginalCountersFields.False });
        bool debug = ((Atom)debugValue).Name == OriginalCountersFields.True;
        Type header = typeof(ProcessRuntime).Assembly.GetType(OriginalCountersFields.ErlangCountersMagicHeader421, true)!;
        bool debugHeader = CountersPrefixChecks.PayloadType(header).GetField(
            OriginalCountersFields.CacheLineCount,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        ) is not null;
        CountersOriginalAccess.Require(wordSize == OriginalCountersNames.RequiredWordSize
            && schedulers == RequiredSchedulers && online == RequiredOnline && debug == debugHeader);
        if (debug)
        {
            using var original = JsonDocument.Parse(CountersOriginalAccess.ProfileResource616(DebugProfileFile, DebugPrefix));
            JsonElement profile = original.RootElement;
            CountersOriginalAccess.Require(profile.GetProperty(OriginalCountersFields.DebugCompiled).GetBoolean() == debug
                && profile.GetProperty(OriginalCountersFields.Wordsize).GetInt32() == wordSize
                && profile.GetProperty(OriginalCountersFields.Schedulers).GetInt32() == schedulers
                && profile.GetProperty(OriginalCountersFields.SchedulersOnline).GetInt32() == online);
        }

        return (debug ? DebugPrefix : CountersOriginalNames.Prefix, debug, wordSize, schedulers, online, debugHeader);
    }
}
