using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    private async ValueTask<Term> CaptureDevice(string kind)
    {
        string folder = FreshDirectory();
        var path = PathName(folder, Archive);
        if (kind == Long)
        {
            var local = new DateTime(
                2024,
                5,
                3,
                9,
                8,
                6,
                DateTimeKind.Local
            );
            var seconds = new DateTimeOffset(local).ToUnixTimeSeconds();
            var input = Term.List(Term.Tuple(Term.String(Display), new BitString("abc"u8)));
            var options = Append(Metadata, Term.List(Tag(Mtime, new Integer(seconds))));
            Require(await Call(
                Create,
                path,
                input,
                options
            ) is Atom { Name: Ok });
        }
        else
            File.WriteAllBytes(Path.Combine(folder, Archive), ((BitString)SampleData).ToArray());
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
                if (kind == Down) return Nil.Value;
                Term answer = kind == Denied ? FailureValue(Invalid) : Term.A(Ok);
                runtime.Send(from, Term.Tuple(Term.A(IoReply), tag, answer));
            }
        });
        Require(runtime.SetGroupLeader(device.Pid, context.Self));
        var result = await Observe(() => kind switch
        {
            Silent => Call(Table, path),
            Long => Call(Long, path),
            Extract => Call(Extract, path, Flags(Memory, Verbose)),
            Add => Call(
                Create,
                path,
                Term.List(Term.Tuple(Term.String(DataName), new BitString("a"u8))),
                new Cons(Term.A(Verbose), Metadata)
            ),
            _ => Call(Short, path)
        });
        runtime.Send(device.Pid, Term.A(Finish));
        var reason = await device.Completion.WaitAsync(TimeSpan.FromSeconds(DeviceDeadline));
        Require(reason is Atom { Name: Normal });

        return Term.Tuple(result, Cons.From(requests));
    }
}
