using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    private sealed class Operations(TarContract contract, string kind, BitString payload)
    {
        private readonly List<Term> commands = [];
        private readonly byte[] bytes = payload.ToArray();
        private int position = kind == WriterPosition ? 127 : kind == Misaligned ? 3 : 0;
        private int writes;

        internal FunctionTerm Function => new(2, (_, args) => Dispatch(args[0], args[1]));

        internal Term Commands => Cons.From(commands);

        private async ValueTask<Term> Dispatch(Term command, Term message)
        {
            var operation = ((Atom)command).Name;
            if (operation == Close)
            {
                Require(message.Equals(Term.A(Handle)));
                commands.Add(Term.Tuple(command, message));

                return kind == CloseFail ? FailureValue(IoFailure) : Term.A(Ok);
            }
            if (message is not TupleTerm { Items: [Atom { Name: Handle }, var request] })
                throw new InvalidDataException(message.ToString());
            commands.Add(Term.Tuple(command, request));
            switch (operation)
            {
                case Position:
                    if (kind == InitFail) return FailureValue(Invalid);
                    if (request.Equals(Tag(Cur, Term.I(0))))
                        return Success(Term.I(kind == Misaligned && position >= 512 ? position + 1 : position));
                    if (kind == SeekFail) return FailureValue(IoFailure);
                    position = (int)((Integer)request).Value;

                    return Success(Term.I(position));
                case Read2:
                    int size = (int)((Integer)request).Value;
                    if (kind == ReadFail) return FailureValue(IoFailure);
                    if (position >= bytes.Length && size > 0) return Term.A(Eof);
                    int count = Math.Min(size, bytes.Length - position);
                    var content = new BitString(bytes.AsSpan(position, count));
                    position += count;

                    return Success(kind == ReadList ? await contract.Invoke(Runtime, BinaryList, content) : content);
                case Write:
                    writes++;
                    if (kind == WriteFail) return FailureValue(IoFailure);
                    if (kind == BodyFail && writes == 2) return FailureValue(NoSpace);
                    position += (int)((Integer)await contract.Invoke(Runtime, IoSize, request)).Value;

                    return Term.A(Ok);
                default:
                    throw new InvalidDataException(operation);
            }
        }
    }
}
