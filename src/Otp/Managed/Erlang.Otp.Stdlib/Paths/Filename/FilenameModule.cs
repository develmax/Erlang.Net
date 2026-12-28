// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule(ProcessContext context)
{
    private static readonly (string Function, int Arity)[] Exports =
    [
        (Absname, 1), (Absname, 2), (AbsnameJoin, 2), (Append, 2),
        (Basedir, 2), (Basedir, 3), (Basename, 1), (Basename, 2),
        (Dirname, 1), (Extension, 1), (Flatten, 1), (Join, 1), (Join, 2),
        (Nativename, 1), (Pathtype, 1), (Rootname, 1), (Rootname, 2),
        (Split, 1), (Validate, 1)
    ];

    private bool windows;
    private bool darwin;

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity) in Exports)
            {
                target.Register(
                    FilenameLibraryNames.Module,
                    function,
                    arity,
                    (caller, arguments) => new FilenameModule(caller).Invoke(function, arguments)
                );
            }
        }));

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(FilenameLibraryNames.Module, function);
        if (function == Flatten)
            return Flat(args[0]);
        if (function == Append)
            return await AppendPair(args[0], args[1]);
        if (function == Validate && args[0] is BitString { IsBinary: true } binary)
            return CoreModules.Boolean(binary.BitLength != 0 && !binary.ToArray().Contains((byte)0));

        Term type = await Call(OsNativeNames.Module, OsNativeNames.Type);
        windows = type is TupleTerm { Items: [Atom { Name: Win32 }, _] };
        darwin = type is TupleTerm { Items: [Atom { Name: Unix }, Atom { Name: Darwin }] };

        return (function, args.Count) switch
        {
            (Absname, 1) => await AbsoluteFromCwd(args[0]),
            (Absname, 2) => await AbsoluteFrom(args[0], args[1]),
            (AbsnameJoin, _) => await JoinAbsolute(args[0], args[1]),
            (Basedir, _) => await BaseDirectory(args),
            (Basename, 1) => await Base(args[0]),
            (Basename, 2) => await BaseWithoutSuffix(args[0], args[1]),
            (Dirname, _) => DirectoryName(args[0]),
            (Extension, _) => FileExtension(args[0]),
            (Join, 1) => await JoinAll(args[0]),
            (Join, 2) => await JoinPair(args[0], args[1]),
            (Nativename, _) => await Native(args[0]),
            (Pathtype, _) => await PathType(args[0]),
            (Rootname, 1) => Root(args[0]),
            (Rootname, 2) => await RootWithoutSuffix(args[0], args[1]),
            (Split, _) => Components(args[0]),
            (Validate, _) => await IsValid(args[0]),
            _ => throw new ErlangException(ErlangErrorReasons.UndefinedFunction)
        };
    }

    private ValueTask<Term> Call(string module, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            arguments
        );

    private static Atom A(string value) => Term.A(value);

    private static bool IsList(Term value) => value is Nil or Cons;

    private static bool IsBinary(Term value) => value is BitString { IsBinary: true };

    private static bool Is(Term value, char character) => value is Integer number && number.Value == character;

    private static bool IsUpper(Term value) => value is Integer number && number.Value >= 'A' && number.Value <= 'Z';

    private static bool IsLetter(Term value) => IsUpper(value) || value is Integer number && number.Value >= 'a' && number.Value <= 'z';

    private static Term Lower(Term value) => IsUpper(value) ? Term.I((int)((Integer)value).Value + 'a' - 'A') : value;

    private bool Separator(Term value) => Is(value, '/') || windows && Is(value, '\\');

    private static Term Rev(IEnumerable<Term> items) => Cons.From(items.Reverse());

    private static Term Chars(BitString value) => Cons.From(value.ToArray().Select(character => Term.I(character)));

    private static BitString Bytes(IEnumerable<Term> items)
        => new(items.Select(value => (byte)((Integer)value).Value).ToArray());

    private static Term Output(IEnumerable<Term> items, bool binary)
        => binary ? Bytes(items) : Cons.From(items);

    private Atom Platform => A(windows ? Win32 : Unix);
    private Term SecondSeparator => windows ? Term.I('\\') : A(False);
    private Term Separators => Term.Tuple(SecondSeparator, windows ? Term.I(':') : A(False));
}
