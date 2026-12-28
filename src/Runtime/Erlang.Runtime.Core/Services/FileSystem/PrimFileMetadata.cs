// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 erts/preloaded/src/prim_file.erl, read_info_1/3 and adjust_times/2.
namespace Erlang;

internal static partial class PrimFileMetadata
{
    internal const string ReadFile = "read_file_info";
    internal const string ReadLink = "read_link_info";
    internal const string MissingSupport = "Metadata server requires file and prim_file read_file_info/1,2 and read_link_info/1,2";
    private const string Local = "local";
    private const string Universal = "universal";
    private const string Posix = "posix";
    private const string Time = "time";
    private const string Ok = "ok";
    private const int AccessTime = 4;
    private const int ChangeTime = 6;
    internal static readonly (string Name, int Arity)[] Exports =
        [(ReadFile, 1), (ReadFile, 2), (ReadLink, 1), (ReadLink, 2)];

    private static Term TimeType(Term options)
    {
        while (options is Cons cell)
        {
            if (cell.Head is TupleTerm { Items: [Atom { Name: Time }, var value] })
                return value;
            if (cell.Head is Atom { Name: Time })
                return Term.A(ErlangBooleanAtoms.True);
            options = cell.Tail;
        }
        if (options is not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return Term.A(Local);
    }

    internal static async ValueTask<Term> Read(ProcessContext context, string operation, IReadOnlyList<Term> arguments)
    {
        var time = TimeType(arguments.Count == 1 ? Nil.Value : arguments[1]);
        try
        {
            Term result;
            if (operation == LocalFileNames.ReadInfo)
                result = PrimFileStorage.Invoke(context, PrimFileBuiltinNames.HandleInfo, [arguments[0]]);
            else
            {
                var path = await new PrimFileEncodingWork(context).Run(PrimFileEncodingNames.ToNative, arguments[0]);
                result = PrimFilePlatformOperations.ReadInfo(path, Term.I(operation == ReadFile ? 1 : 0), context.Cancellation);
            }
            if (result is TupleTerm { Items: [Atom { Name: CommonAtomNames.Error }, _] })
                return result;
            if (time is Atom { Name: Posix })
                return Term.Tuple(Term.A(Ok), result);
            if (time is not Atom { Name: Local or Universal })
                throw new ErlangException(ErlangErrorReasons.BadArgument);

            var info = ((TupleTerm)result).Items.ToArray();
            for (int index = ChangeTime; index >= AccessTime; index--)
            {
                var utc = await context.Runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ErlangCalendarNames.EpochToUniversal,
                    info[index]
                );
                info[index] = time is Atom { Name: Local }
                    ? await context.Runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        ErlangCalendarNames.UniversalToLocal,
                        utc
                    )
                    : utc;
            }

            return Term.Tuple(Term.A(Ok), Term.Tuple(info));
        }
        catch (ErlangException error) when (error.ExceptionClass == CommonAtomNames.Error)
        {
            return Term.Tuple(Term.A(CommonAtomNames.Error), Term.A(ErlangErrorReasons.BadArgument));
        }
    }
}
