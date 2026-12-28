using static Erlang.Tests.LocalLoggerNames;

namespace Erlang.Tests;

internal sealed class LocalLoggerTranscript
{
    private readonly List<Term> events = [];

    internal static void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidDataException($"{Failure} {line}");
    }

    internal static MapTerm Map(string name, Term value) => new([new(Term.A(name), value)]);

    internal static async Task<LocalLoggerTranscript> Start(ProcessContext caller)
    {
        var result = new LocalLoggerTranscript();
        var vm = caller.Runtime;
        vm.Modules.Register(
            Handler,
            Log,
            2,
            result.Receive
        );
        var settings = Map(Config, Map(Marker, Term.A(Here)));
        Require(await vm.Modules.Call(
            caller,
            Logger,
            Remove,
            Term.A(Default)
        ) is Atom { Name: Ok });
        Require(await vm.Modules.Call(
            caller,
            Logger,
            Add,
            Term.A(StreamId),
            Term.A(Handler),
            settings
        ) is Atom { Name: Ok });

        return result;
    }

    private async ValueTask<Term> Receive(ProcessContext caller, IReadOnlyList<Term> arguments)
    {
        var log = (MapTerm)arguments[0];
        var config = (MapTerm)arguments[1];
        var meta = (MapTerm)log.Get(Term.A(Meta));
        Require(log.Entries.Count == 3 && config.Get(Term.A(Module)) is Atom { Name: Handler });
        Require(meta.Get(Term.A(PidKey)).Equals(caller.Self));
        Require(meta.Get(Term.A(Leader)).Equals(caller.Runtime.GetGroupLeader(caller)));
        Require(meta.Get(Term.A(Time)) is Integer value && value.Value > 0);
        var message = log.Get(Term.A(Message));
        var payload = new List<KeyValuePair<Term, Term>>();
        foreach (var pair in meta.Entries)
        {
            if (pair.Key is Atom { Name: PidKey or Leader or Time }) continue;
            if (pair.Key is Atom { Name: Callback })
            {
                Require(pair.Value is FunctionTerm { Arity: 1 });
                Require(message is TupleTerm { Items: [Atom { Name: Report }, _] });
                var report = ((TupleTerm)message).Items[1];
                payload.Add(new(pair.Key, await ((FunctionTerm)pair.Value).Invoke(caller, [report])));
            }
            else payload.Add(pair);
        }
        var parameters = new MapTerm(config.Entries.Where(entry => !entry.Key.Equals(Term.A(Module))));
        events.Add(Term.Tuple(
            log.Get(Term.A(Level)),
            message,
            new MapTerm(payload),
            parameters
        ));

        return Term.A(Ok);
    }

    internal Term Take()
    {
        var result = Cons.From(events);
        events.Clear();

        return result;
    }
}
