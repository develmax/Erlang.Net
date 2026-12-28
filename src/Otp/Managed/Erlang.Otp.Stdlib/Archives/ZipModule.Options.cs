// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private enum Operation
    {
        Create,
        Extract,
        List,
        Open,
        Short,
        Long
    }

    private sealed class Options
    {
        internal bool Input;
        internal bool Output;
        internal bool Cooked;
        internal bool Skip;
        internal bool Names;
        internal bool Verbose;
        internal Term Cwd = Nil.Value;
        internal Term Comment = Nil.Value;
        internal Term Compress = Term.A(N.All);
        internal Term Uncompress = Cons.From(N.Suffixes.Select(Term.String));
        internal Term Extra = Term.List(Term.A(N.Extended), Term.A(N.Owners));
        internal Term? Filter;

        internal bool Extended => Cons.Items(Extra).Contains(Term.A(N.Extended));
        internal bool Owners => Cons.Items(Extra).Contains(Term.A(N.Owners));

        internal Term Modes(string? access = null)
        {
            Term modes = access is null ? Nil.Value : Term.List(Term.A(access));

            return Cooked ? modes : new Cons(Term.A(N.Raw), modes);
        }
    }

    private static bool InputType(Term archive) => archive switch
    {
        BitString { IsBinary: true } => true,
        Cons or Nil => false,
        _ => throw Throw(F.Invalid)
    };

    private static bool FileInfo(Term value)
        => value is TupleTerm { Items: [Atom { Name: N.FileInfo }, ..], Items.Count: FileInfoLength };

    private static bool SourceType(Term files)
    {
        if (files is Nil) return true;
        if (files is not Cons first) throw Throw(F.Invalid);

        return first.Head switch
        {
            TupleTerm { Items: [Cons or Nil, BitString { IsBinary: true }] } => true,
            TupleTerm { Items: [Cons or Nil, BitString { IsBinary: true }, var last] } when FileInfo(last) => true,
            TupleTerm { Items: [Cons or Nil, var middle, BitString { IsBinary: true }] } when FileInfo(middle) => true,
            Cons or Nil => false,
            _ => throw Throw(F.Invalid)
        };
    }

    private async ValueTask<Options> Parse(Operation operation, Term source, Term arguments)
    {
        var settings = new Options();
        if (operation != Operation.Open)
            settings.Input = operation == Operation.Create ? SourceType(source) : InputType(source);
        if (operation is Operation.List or Operation.Extract)
            settings.Extra = Term.List(Term.A(N.Extended));
        if (operation == Operation.Extract) settings.Filter = Functions.Bind(N.All);
        bool afterExtra = false;
        while (arguments is Cons next)
        {
            var option = next.Head;
            arguments = next.Tail;
            if (afterExtra && operation != Operation.Create)
                throw OptionRecord(operation, option, settings);
            switch (option)
            {
                case Atom { Name: N.Cooked }:
                    settings.Cooked = true;
                    break;
                case Atom { Name: N.Verbose } when operation is Operation.Create or Operation.Extract:
                    settings.Verbose = true;
                    break;
                case Atom { Name: N.Skip } when operation != Operation.Create:
                    settings.Skip = true;
                    break;
                case Atom { Name: N.Names } when operation == Operation.List:
                    settings.Names = true;
                    break;
                case Atom { Name: N.Memory } when operation != Operation.List:
                    settings.Output = true;
                    break;
                case TupleTerm { Items: [Atom { Name: N.Cwd }, var directory] } when operation != Operation.List:
                    settings.Cwd = directory;
                    break;
                case TupleTerm { Items: [Atom { Name: N.Comment }, var comment] } when operation == Operation.Create:
                    settings.Comment = comment;
                    break;
                case TupleTerm { Items: [Atom { Name: N.Compress or N.Uncompress } key, var which] }
                    when operation == Operation.Create:
                    using (Frame(N.ZipOptions, 2, 1050))
                    {
                        if (key.Name == N.Compress)
                            settings.Compress = await Suffixes(
                                option,
                                which,
                                settings.Compress,
                                true
                            );
                        else
                            settings.Uncompress = await Suffixes(
                                option,
                                which,
                                settings.Uncompress,
                                false
                            );
                    }
                    break;
                case TupleTerm { Items: [Atom { Name: N.Filter or N.Files } filter, var argument] }
                    when operation == Operation.Extract:
                    var user = Functions.Bind(filter.Name == N.Filter ? N.FilterFile : N.FileInList, argument);
                    settings.Filter = Functions.Bind(N.Both, user, settings.Filter!);
                    break;
                case Atom { Name: N.Keep } when operation == Operation.Extract:
                    settings.Filter = Functions.Bind(N.Both, Functions.Bind(N.KeepFile), settings.Filter!);
                    break;
                case TupleTerm { Items: [Atom { Name: N.Extra }, Cons or Nil] } extra
                    when Cons.Items(extra.Items[1]).All(item => item is Atom { Name: N.Extended or N.Owners }):
                    settings.Extra = extra.Items[1];
                    // All three non-creation parsers tail call get_zip_opt/2 here.
                    afterExtra = true;
                    break;
                default:
                    throw BadOption(option);
            }
        }
        if (arguments is not Nil)
        {
            var (function, line) = (afterExtra ? Operation.Create : operation) switch
            {
                Operation.List => (N.ListOptionsLoop, 934),
                Operation.Extract => (N.ReadOptionsLoop, 900),
                Operation.Open => (N.OpenOptionsLoop, 1886),
                _ => (N.WriteOptionsLoop, 957)
            };
            throw Clause(
                function,
                line,
                arguments,
                OptionTerms(operation, settings)
            );
        }
        if (operation == Operation.Open) settings.Input = InputType(source);

        return settings;
    }

    private static ErlangException BadOption(Term option) => Throw(Term.Tuple(Term.A(N.BadOption), option));

    private async ValueTask<Term> Suffixes(
        Term option,
        Term which,
        Term current,
        bool compress
    )
    {
        if (which is Atom { Name: N.All }) return which;
        if (which is TupleTerm { Items: [Atom { Name: N.Include or N.Remove } change, Cons or Nil] } command)
        {
            bool add = change.Name == N.Include;
            using var frame = Frame(N.WriteOptionsLoop, 2, compress ? add ? 977 : 979 : add ? 992 : 994);
            which = await Bif(add ? N.Append : N.Subtract, current, command.Items[1]);
        }
        if (which is not (Cons or Nil)) throw BadOption(option);

        return await Lists(N.Sort, which);
    }

    private ErlangException OptionRecord(Operation operation, Term option, Options settings)
    {
        int line = option switch
        {
            Atom { Name: N.Verbose } => 960,
            Atom { Name: N.Memory } => 964,
            TupleTerm { Items: [Atom { Name: N.Cwd }, _] } => 966,
            TupleTerm { Items: [Atom { Name: N.Comment }, _] } => 968,
            TupleTerm { Items: [Atom { Name: N.Compress }, Atom { Name: N.All } or Cons or Nil] } => 983,
            TupleTerm { Items: [Atom { Name: N.Uncompress }, Atom { Name: N.All } or Cons or Nil] } => 998,
            TupleTerm { Items: [Atom { Name: N.Compress }, TupleTerm { Items: [Atom { Name: N.Include }, Cons or Nil] }] } => 977,
            TupleTerm { Items: [Atom { Name: N.Compress }, TupleTerm { Items: [Atom { Name: N.Remove }, Cons or Nil] }] } => 979,
            TupleTerm { Items: [Atom { Name: N.Uncompress }, TupleTerm { Items: [Atom { Name: N.Include }, Cons or Nil] }] } => 992,
            TupleTerm { Items: [Atom { Name: N.Uncompress }, TupleTerm { Items: [Atom { Name: N.Remove }, Cons or Nil] }] } => 994,
            TupleTerm { Items: [Atom { Name: N.Extra }, Cons or Nil] } extra
                when Cons.Items(extra.Items[1]).All(item => item is Atom { Name: N.Extended or N.Owners }) => 1002,
            _ => throw BadOption(option)
        };

        return Error(
            N.WriteOptionsLoop,
            2,
            line,
            Term.Tuple(Term.A(N.BadRecord), OptionTerms(operation, settings))
        );
    }

    private Term OptionTerms(Operation operation, Options settings)
    {
        var input = Functions.Bind(settings.Input ? N.Input : N.Disk);
        var output = Functions.Bind(settings.Output ? N.Input : N.Disk);
        var feedback = Functions.Bind(settings.Verbose ? operation == Operation.Create ? N.WriteFeedback : N.Feedback : N.Silent);

        return operation switch
        {
            Operation.Extract => Term.Tuple(
                Term.A(N.ReadOptions),
                output,
                input,
                settings.Filter!,
                settings.Modes(),
                feedback,
                settings.Cwd,
                Boolean(settings.Skip),
                settings.Extra
            ),
            Operation.List => Term.Tuple(
                Term.A(N.ListOptions),
                input,
                Functions.Bind(settings.Names ? N.RawNames : N.RawInfo),
                settings.Modes(),
                Boolean(settings.Skip),
                settings.Extra
            ),
            Operation.Open => Term.Tuple(
                Term.A(N.OpenOptions),
                output,
                settings.Modes(F.Read),
                settings.Cwd,
                Boolean(settings.Skip),
                settings.Extra
            ),
            _ => Term.Tuple(
                Term.A(N.WriteOptions),
                output,
                input,
                settings.Comment,
                settings.Modes(F.Write),
                feedback,
                settings.Cwd,
                settings.Compress,
                settings.Uncompress,
                settings.Extra
            )
        };
    }
}
