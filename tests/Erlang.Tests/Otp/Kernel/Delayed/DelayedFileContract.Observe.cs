using static Erlang.Tests.DelayedFileNames;

namespace Erlang.Tests;

internal sealed partial class DelayedFileContract
{
    private async ValueTask<Term> Observe(ProcessContext caller, Term operation)
    {
        var vm = caller.Runtime;

        ValueTask<Term> Call(string name, params Term[] args) => vm.Modules.Call(
            caller,
            Module,
            name,
            args
        );

        ValueTask<Term> FileCall(string name, params Term[] args) => vm.Modules.Call(
            caller,
            FileApi,
            name,
            args
        );

        try
        {
            if (operation is TupleTerm { Items: [Atom command, var input] })
            {
                switch (command.Name)
                {
                    case Open:
                        descriptor = Nil.Value;
                        var response = await FileCall(Open, Filename, input);
                        if (response is not TupleTerm { Items: [Atom { Name: Ok }, var fd] }) return response;
                        descriptor = fd;

                        return Term.Tuple(Term.A(Ok), await Describe(caller, descriptor));
                    case AwaitBytes:
                        for (int i = 0; i < Attempts; i++)
                        {
                            var snapshot = await FileCall(ReadFile, Filename);
                            if (snapshot is TupleTerm { Items: [Atom { Name: Ok }, var bytes] } && bytes.Equals(input))
                                return Term.A(Ok);
                            await Task.Delay(Interval, caller.Cancellation);
                        }
                        throw new TimeoutException(Failure);
                    case ReadInfo:
                        var result = await FileCall(DelayedFileNames.FileInfo, descriptor);

                        return result is TupleTerm { Items: [Atom { Name: Ok }, TupleTerm info] }
                            ? Term.Tuple(Term.A(Ok), info.Items[1]) : result;
                    case Indirect:
                        return await Call(IndirectCall, [descriptor, .. Cons.Items(input)]);
                    case Internal:
                        return await Call(Resource, descriptor);
                    case SendFile:
                        return await Call(
                            SendFile,
                            descriptor,
                            Term.A(Undefined),
                            Term.I(0),
                            Term.I(0),
                            Term.I(0),
                            Nil.Value,
                            Nil.Value,
                            Nil.Value
                        );
                    default:
                        return await FileCall(command.Name, [descriptor, .. Cons.Items(input)]);
                }
            }

            static MapTerm Field(string key, Term value) => new(new Dictionary<Term, Term> { [Term.A(key)] = value });
            var empty = new MapTerm(new Dictionary<Term, Term>());
            var secret = Field(Secret, Term.A(Token));
            switch (((Atom)operation).Name)
            {
                case Visible: return await FileCall(ReadFile, Filename);
                case Delete: return await FileCall(Delete, Filename);
                case Mode: return await Call(Callback);
                case Init:
                    var opts = Term.List(Term.A(Delayed),
                        Term.Tuple(Term.A(Delayed), Term.I(10), Term.I(40)), Term.Tuple(Term.A(Delayed), Term.I(20), Term.I(30)));
                    var started = await Call(Init, Term.Tuple(caller.Self, Term.A(Token), opts));
                    if (started is not TupleTerm { Items: [Atom { Name: Ok }, Atom { Name: Opening }, MapTerm data] })
                        throw new InvalidDataException($"{Failure} {started}");
                    Require(data.Get(Term.A(TimerKey)) is Atom { Name: None } && data.Get(Term.A(Secret)) is Atom { Name: Token });
                    var used = await vm.Modules.Call(
                        caller,
                        PrimBuffer,
                        Size,
                        data.Get(Term.A(BufferKey))
                    );

                    return Term.Tuple(
                        Boolean(caller.Self.Equals(data.Get(Term.A(PidKey)))),
                        Boolean(caller.Self.Equals(data.Get(Term.A(Owner)))),
                        Boolean(data.Get(Term.A(DelayedFileNames.Monitor)) is ReferenceTerm),
                        data.Get(Term.A(Delay)),
                        data.Get(Term.A(Time)),
                        used,
                        Term.I(data.Entries.Count)
                    );
                case Postpone:
                    return await Call(
                        Opening,
                        Term.Tuple(Term.A(CallTag), Term.A(From)),
                        Term.Tuple(
                            Term.A(OpenMessage),
                            Term.A(Other),
                            Filename,
                            Nil.Value
                        ),
                        secret
                    );
                case Unrelated:
                    return await Call(
                        Opened,
                        Term.A(Info),
                        Term.Tuple(Term.A(TimedOut), Term.A(Other)),
                        secret
                    );
                case IgnoreCast:
                    return await Call(
                        Opened,
                        Term.A(Cast),
                        Term.A(Other),
                        empty
                    );
                case Unauthorized:
                    return await Call(
                        Opened,
                        Term.Tuple(Term.A(CallTag), Term.Tuple(Term.A(Other), Term.A(Tag))),
                        Term.List(Term.A(Close)),
                        Field(Owner, caller.Self)
                    );
                case Terminate:
                    return await Call(
                        Terminate,
                        Term.A(Normal),
                        Term.A(Opened),
                        empty
                    );
                default: throw new InvalidDataException(Failure);
            }
        }
        catch (ErlangException error)
        {
            return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
        }
    }
}
