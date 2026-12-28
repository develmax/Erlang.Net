using static Erlang.Tests.CompressedFileNames;

namespace Erlang.Tests;

internal sealed partial class CompressedFileContract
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
                    case Seed:
                        return await FileCall(WriteFile, Filename, input);
                    case WaitBytes:
                        for (int i = 0; i < Attempts; i++)
                        {
                            if (await FileCall(ReadFile, Filename) is TupleTerm { Items: [Atom { Name: Ok }, var bytes] })
                            {
                                try
                                {
                                    var plain = await vm.Modules.Call(
                                        caller,
                                        Zlib,
                                        Gunzip,
                                        bytes
                                    );
                                    Require(plain.Equals(input));

                                    return Term.A(Ok);
                                }
                                catch (ErlangException error) when (error.Reason is Atom { Name: DataError })
                                {
                                    // A DOWN flush may still be writing the trailer.
                                }
                            }
                            await Task.Delay(Interval, caller.Cancellation);
                        }
                        throw new TimeoutException(Failure);
                    case ReadInfo:
                        var result = await FileCall(CompressedFileNames.FileInfo, descriptor);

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

            switch (((Atom)operation).Name)
            {
                case Visible:
                    return Platform(await FileCall(ReadFile, Filename));
                case Unpack:
                    var file = await FileCall(ReadFile, Filename);
                    if (file is not TupleTerm { Items: [Atom { Name: Ok }, var payload] })
                        throw new InvalidDataException(Failure);

                    return await vm.Modules.Call(
                        caller,
                        Zlib,
                        Gunzip,
                        payload
                    );
                case Delete:
                    return await FileCall(Delete, Filename);
                default:
                    throw new InvalidDataException(Failure);
            }
        }
        catch (ErlangException error)
        {
            return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
        }
    }

    private static Term Platform(Term snapshot)
    {
        if (OperatingSystem.IsWindows() || snapshot is not TupleTerm { Items: [Atom { Name: Ok }, BitString data] })
            return snapshot;
        var bytes = data.ToArray();
        if (bytes.Length <= PlatformIndex) return snapshot;
        Require(bytes[0] == First && bytes[1] == Second && bytes[PlatformIndex] == Unix);
        bytes[PlatformIndex] = Windows;

        return Term.Tuple(Term.A(Ok), new BitString(bytes));
    }
}
