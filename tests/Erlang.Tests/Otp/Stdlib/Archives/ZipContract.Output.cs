using static Erlang.Tests.ZipContractNames;

namespace Erlang.Tests;

internal sealed partial class ZipContract
{
    private async ValueTask<Term> Output(string kind)
    {
        var runtime = context.Runtime;
        var requests = new List<Term>();
        var device = runtime.Spawn(async leader =>
        {
            while (true)
            {
                var packet = await leader.ReceiveAsync(message => message);
                if (packet is Atom { Name: Finish }) return Nil.Value;
                if (packet is not TupleTerm { Items: [Atom { Name: IoRequest }, Pid from, var tag, TupleTerm request] })
                    throw new InvalidDataException(Failure);
                requests.Add(ExternalTermFormat.Decode(ExternalTermFormat.Encode(request)));
                if (kind == DeviceDown) return Nil.Value;
                Term answer = kind == Error ? Term.Tuple(Term.A(Error), Term.A(IoFailure)) : Term.A(Ok);
                runtime.Send(from, Term.Tuple(Term.A(IoReply), tag, answer));
            }
        });
        Require(runtime.SetGroupLeader(device.Pid, context.Self));
        var result = await Observe(() => DeviceCall(kind));
        runtime.Send(device.Pid, Term.A(Finish));
        var reason = await device.Completion.WaitAsync(TimeSpan.FromSeconds(DeviceDeadline));
        Require(reason is Atom { Name: Normal });

        return Term.Tuple(result, Cons.From(requests));
    }

    private async ValueTask<Term> DeviceCall(string kind)
    {
        switch (kind)
        {
            case Silent:
                return await Call(Unzip, sample, InMemory);
            case Long:
                return await Call(Long, sample);
            case Extract:
                return await Call(Unzip, sample, Term.List(Term.A(Verbose), Term.A(Memory)));
            case Create:
                return await Call(
                    Create,
                    Term.String(ArchiveFile),
                    files,
                    Term.List(Term.A(Verbose), Term.A(Memory), Term.Tuple(Term.A(Extra), Nil.Value))
                );
            case ServerShort or ServerLong:
                var server = (Pid)Unwrap(await Call(Open, sample, InMemory));
                Require(await Call(kind == ServerShort ? Short : Long, server) is Atom { Name: Ok });

                return await Call(Close, server);
            default:
                return await Call(Short, sample);
        }
    }
}
