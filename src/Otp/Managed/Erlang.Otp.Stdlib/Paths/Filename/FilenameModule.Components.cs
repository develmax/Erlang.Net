// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule
{
    private Term SkipDrive(Term value)
        => windows && value is Cons { Head: var first, Tail: Cons second }
            && IsLetter(first) && Is(second.Head, ':') ? second.Tail : value;

    private async ValueTask<Term> Base(Term input)
    {
        if (input is BitString { IsBinary: true } bytes)
        {
            var data = bytes.ToArray();
            bool drive = windows && data.Length >= 2 && char.IsAsciiLetter((char)data[0]) && data[1] == ':';
            Term name = drive ? new BitString(data.AsSpan(2)) : input;
            var slash = new BitString("/"u8);
            Term separators = windows ? Term.List(slash, new BitString("\\"u8)) : Term.List(slash);
            var parts = await Call(
                BinaryModuleNames.Module,
                Split,
                name,
                separators,
                Term.List(A(Global))
            );
            var nonempty = Cons.From(Cons.Items(parts).Where(item => item is not BitString { BitLength: 0 }));

            return nonempty is Nil ? new BitString([]) : await Call(ListModuleNames.Module, Last, nonempty);
        }

        Term cursor = SkipDrive(FlatAt(
            input,
            Basename,
            1,
            L.BasenameFlatten
        ));
        Term start = cursor;
        var component = new List<Term>();
        while (cursor is Cons cell)
        {
            if (Separator(cell.Head))
            {
                if (cell.Tail is Nil)
                    break;
                component.Clear();
                start = cell.Tail;
            }
            else if (cell.Head is Integer)
                component.Add(cell.Head);
            else
                throw Clause(
                    Basename1,
                    L.BasenameClause,
                    cursor,
                    start,
                    SecondSeparator
                );
            cursor = cell.Tail;
        }

        return Cons.From(component);
    }

    private async ValueTask<Term> BaseWithoutSuffix(Term input, Term suffix)
    {
        if (IsBinary(input) && IsList(suffix))
            suffix = await Encode(suffix, Basename, L.BasenameExtBytes);
        if (IsList(input) && IsBinary(suffix))
            input = await Encode(input, Basename, L.BasenamePathBytes);
        if (IsBinary(input) && IsBinary(suffix))
        {
            var part = (BitString)await Base(input);
            int width = part.BitLength / 8;
            byte[] bytes = ((BitString)input).ToArray();
            byte[] extension = ((BitString)suffix).ToArray();
            // OTP tests the suffix against the original binary, including trailing separators.
            if (extension.Length <= width && bytes.AsSpan().EndsWith(extension))
                return new BitString(bytes.AsSpan(bytes.Length - width, width - extension.Length));

            return part;
        }

        Term name = SkipDrive(FlatAt(
            input,
            Basename,
            2,
            L.BasenameArg
        ));
        suffix = FlatAt(
            suffix,
            Basename,
            2,
            L.BasenameSuffix
        );
        var component = new List<Term>();
        while (!name.Equals(suffix) && name is not Nil)
        {
            if (name is not Cons cell || cell.Head is not Integer)
                throw Clause(
                    Basename,
                    L.BasenameSuffixClause,
                    name,
                    suffix,
                    Rev(component),
                    SecondSeparator
                );
            if (Separator(cell.Head))
            {
                if (cell.Tail is not Nil)
                    component.Clear();
            }
            else
                component.Add(cell.Head);
            name = cell.Tail;
        }

        return Cons.From(component);
    }

    private Term DirectoryName(Term input)
    {
        bool binary = IsBinary(input);
        Term name = binary ? Chars((BitString)input) : FlatAt(
            input,
            Dirname,
            1,
            L.DirnameFlatten
        );
        var directory = new List<Term>();
        var file = new List<Term>();
        var slash = Term.I('/');
        if (windows && name is Cons { Head: var drive, Tail: Cons colon } && IsLetter(drive) && Is(colon.Head, ':'))
        {
            directory.Add(drive);
            directory.Add(colon.Head);
            name = colon.Tail;
        }
        while (name is Cons cell)
        {
            if (Separator(cell.Head))
            {
                directory.AddRange(file);
                file.Clear();
                file.Add(slash);
            }
            else if (cell.Head is Integer)
                file.Add(cell.Head);
            else
                throw Clause(
                    Dirname,
                    L.DirnameClause,
                    name,
                    Rev(directory),
                    Rev(file),
                    Separators
                );
            name = cell.Tail;
        }

        while (directory.Count > 0 && Is(directory[^1], '/'))
            directory.RemoveAt(directory.Count - 1);

        bool root = file.Count > 0 && Is(file[0], '/');
        if (directory.Count == 0)
            directory.Add(root ? slash : Term.I('.'));
        else if (windows && directory.Count == 2 && Is(directory[1], ':') && root
            && (!binary || IsLetter(directory[0])))
            directory.Add(slash);

        return Output(directory, binary);
    }

    private Term FileExtension(Term input)
    {
        bool binary = IsBinary(input);
        Term cursor = binary ? Chars((BitString)input) : FlatAt(
            input,
            Extension,
            1,
            L.ExtensionFlatten
        );
        Term extension = Nil.Value;
        bool afterSeparator = true;
        while (cursor is Cons cell)
        {
            if (cell.Head is not Integer)
                throw Clause(
                    Extension,
                    L.ExtensionClause,
                    cursor,
                    extension,
                    Platform
                );
            if (Is(cell.Head, '.') && !afterSeparator)
                extension = cursor;
            afterSeparator = Separator(cell.Head);
            if (afterSeparator)
                extension = Nil.Value;
            cursor = cell.Tail;
        }

        return binary ? Bytes(Cons.Items(extension)) : extension;
    }

    private Term Root(Term input)
    {
        bool binary = IsBinary(input);
        Term cursor = binary ? Chars((BitString)input) : FlatAt(
            input,
            Rootname,
            1,
            L.RootFlatten
        );
        var root = new List<Term>();
        var extension = new List<Term>();
        while (cursor is Cons cell)
        {
            if (cell.Head is not Integer)
                throw Clause(
                    Rootname,
                    L.RootClause,
                    cursor,
                    Rev(root),
                    Rev(extension),
                    Platform
                );
            if (Separator(cell.Head))
            {
                root.AddRange(extension);
                extension.Clear();
                root.Add(Term.I('/'));
            }
            else if (Is(cell.Head, '.') && !(extension.Count == 0 && root.Count > 0 && Is(root[^1], '/')))
            {
                root.AddRange(extension);
                extension.Clear();
                extension.Add(cell.Head);
            }
            else
                (extension.Count == 0 ? root : extension).Add(cell.Head);
            cursor = cell.Tail;
        }

        return Output(root, binary);
    }

    private async ValueTask<Term> RootWithoutSuffix(Term input, Term suffix)
    {
        if (IsBinary(input) && !IsBinary(suffix))
            suffix = await Encode(suffix, Rootname, L.RootSuffixBytes);
        if (IsBinary(suffix) && !IsBinary(input))
            input = await Encode(input, Rootname, L.RootNameBytes);

        bool binary = IsBinary(input);
        Term name = binary ? Chars((BitString)input) : FlatAt(
            input,
            Rootname,
            2,
            L.RootArg
        );
        suffix = binary ? Chars((BitString)suffix) : FlatAt(
            suffix,
            Rootname,
            2,
            L.RootSuffix
        );
        var root = new List<Term>();
        while (name is Cons cell)
        {
            if (name.Equals(suffix))
            {
                if (root.Count != 0 && Separator(root[^1]))
                    root.AddRange(Cons.Items(suffix));
                break;
            }
            if (cell.Head is not Integer)
                throw Clause(
                    Rootname2,
                    L.RootSuffixClause,
                    name,
                    suffix,
                    Rev(root),
                    Platform
                );
            root.Add(cell.Head);
            name = cell.Tail;
        }

        return Output(root, binary);
    }
}
