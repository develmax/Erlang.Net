// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule
{
    private ValueTask<Term> Metadata(string operation, IReadOnlyList<Term> args)
    {
        var clause = operation switch
        {
            IsDir => F.DirClause,
            IsFile => F.FileClause,
            IsRegular => F.RegularClause,
            LastModified => F.TimeClause,
            _ => F.SizeClause
        };

        return Inspect(operation, args[0], Backend(args, 1, clause));
    }

    private async ValueTask<Term> Inspect(string operation, Term path, string module)
    {
        var site = operation switch
        {
            IsDir => F.DirInfo,
            IsFile => F.FileInfo,
            IsRegular => F.RegularInfo,
            LastModified => F.TimeInfo,
            _ => F.SizeInfo
        };

        Term result;
        using (site.Enter(context))
            result = await Eval(module, ReadInfo, path);

        if (result is TupleTerm { Items: [Atom { Name: N.Ok }, var value] })
        {
            if (value is TupleTerm { Items.Count: InfoArity } record && record.Items[0] is Atom { Name: Record })
            {
                if (operation == LastModified)
                    return record.Items[InfoModified];
                if (operation == FileSize)
                    return record.Items[InfoSize];
                var type = record.Items[InfoType];

                return CoreModules.Boolean(type switch
                {
                    Atom { Name: DirectoryType } => operation != IsRegular,
                    Atom { Name: RegularType } => operation != IsDir,
                    _ => false
                });
            }
            if (operation is FileSize or LastModified)
                throw (operation == FileSize ? F.SizeValue : F.TimeValue)
                    .Error(context, Term.Tuple(A(BadRecord), value));
        }

        return operation is FileSize or LastModified ? Term.I(0) : A(CommonAtomNames.False);
    }

    private async ValueTask<Term> Ensure(string operation, Term path)
    {
        if (operation == EnsureDir && !path.Equals(Term.String(N.Slash)))
        {
            using var site = F.EnsureName.Enter(context);
            path = await Name(N.Dirname, path);
        }

        // ensure_path ignores a failed parent creation and reports the requested path's result.
        var pending = new Stack<Term>();
        Term result = A(N.Ok);
        while (!path.Equals(Term.String(N.Slash)) && !Yes(await Inspect(IsDir, path, FileNameEncodingNames.Module)))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            using var site = F.EnsureParent.Enter(context);
            var parent = await Name(N.Dirname, path);
            if (parent.Equals(path))
            {
                result = Error(Invalid);
                break;
            }
            pending.Push(path);
            path = parent;
        }

        while (pending.TryPop(out var child))
        {
            result = await Call(FileNameEncodingNames.Module, MakeDir, child);
            if (result.Equals(Error(AlreadyExists)) && Yes(await Inspect(IsDir, child, FileNameEncodingNames.Module)))
                result = A(N.Ok);
        }

        return result;
    }

    private async ValueTask<Term> SafePath(Term path, Term cwd)
    {
        if (cwd is Nil)
            cwd = Term.String(N.Dot);
        Term parts;
        using (F.SafeSplit.Enter(context))
            parts = await Name(N.Split, path);

        var current = new List<Term>();
        var seen = await Call(SetsNames.Module, SetsNames.New);
        while (parts is Cons segment)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            parts = segment.Tail;
            var name = segment.Head;
            if (name is Atom { Name: Clear })
            {
                seen = await Call(SetsNames.Module, SetsNames.New);
                continue;
            }
            if (SameSegment(name, N.Dot))
                continue;
            if (SameSegment(name, ParentDir))
            {
                if (current.Count == 0)
                    return A(Unsafe);
                current.RemoveAt(current.Count - 1);
                continue;
            }
            if (await Name(N.Pathtype, name) is not Atom { Name: N.Relative })
                return A(Unsafe);

            Term directory;
            using (F.SafeJoin.Enter(context))
                directory = await Name(N.Join, new Cons(cwd, Cons.From(current)));
            var response = await Call(FileNameEncodingNames.Module, ReadLink, await Name(N.Join, directory, name));
            if (response is TupleTerm { Items: [Atom { Name: N.Ok }, var target] })
            {
                var full = await Name(N.Join, directory, target);
                if (Yes(await Call(
                    SetsNames.Module,
                    SetsNames.IsElement,
                    full,
                    seen
                )))
                    return A(Unsafe);
                seen = await Call(
                    SetsNames.Module,
                    SetsNames.AddElement,
                    full,
                    seen
                );
                parts = Append(await Name(N.Split, target), new Cons(A(Clear), parts));
            }
            else
                current.Add(name);
        }

        return current.Count == 0 ? Nil.Value : await Name(N.Join, Cons.From(current));
    }

    private static bool SameSegment(Term segment, string text)
        => segment.Equals(Term.String(text)) || segment is BitString bytes
            && bytes.IsBinary && bytes.ToArray().SequenceEqual(System.Text.Encoding.ASCII.GetBytes(text));
}
