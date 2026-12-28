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
    private static Term Latin1(BitString data)
        => Term.String(System.Text.Encoding.Latin1.GetString(data.ByteSpan));

    private async ValueTask<Term> Heuristic(BitString data)
    {
        var translated = await Call(UnicodeNativeNames.Module, N.Encode, data);

        return translated.Equals(data) ? await Call(UnicodeNativeNames.Module, N.Decode, data) : Latin1(data);
    }

    private async ValueTask<(BitString Bytes, int Flags)> Encode(Term name)
    {
        if (!Cons.Items(name).Any(item => item.CompareTo(Term.I(127)) > 0))
            return (await Binary(name), 0);
        var bytes = await Call(UnicodeNativeNames.Module, N.Encode, name);
        if (bytes is not BitString encoded) throw Throw(Term.Tuple(Term.A(N.BadUnicode), name));

        return (encoded, Utf8);
    }

    private async ValueTask<bool> IsDirectory(Term name)
        => (await Lists(N.Last, name)).Equals(Term.I('/'));

    private async ValueTask<Term> WithCwd(Term cwd, Term source)
    {
        if (cwd is Nil || source is TupleTerm { Items.Count: 2 }) return source;
        bool slash = await IsDirectory(source);

        return await WithTrailingSlash(await Filename(N.Join, cwd, source), slash);
    }

    private async ValueTask<Term> WithTrailingSlash(Term name, bool slash)
    {
        var trimmed = await Call(
            StringFloatNativeNames.Module,
            N.Trim,
            name,
            Term.A(N.Trailing),
            Term.String(N.Slash)
        );

        return slash ? await Bif(N.Append, trimmed, Term.String(N.Slash)) : trimmed;
    }

    private async ValueTask<Term> SourceName(Term file, bool directory)
    {
        while (file is TupleTerm { Items.Count: 2 or 3 } tuple) file = tuple.Items[0];
        if (directory && (file is Nil || !await IsDirectory(file)))
            file = await Bif(N.Append, file, Term.String(N.Slash));

        return await Sanitize(file);
    }

    private async ValueTask<Term> Sanitize(Term name)
    {
        if (await Filename(N.PathType, name) is Atom { Name: N.Relative }) return name;
        var components = await Filename(N.Split, name);
        if (components is not Cons first) throw new ErlangException(F.Bad);
        var relative = await Filename(N.Join, first.Tail);
        _ = await Call(
            ErrorLoggerLibraryNames.Module,
            N.Format,
            Term.String(N.AbsoluteWarning),
            Term.List(name, relative)
        );
        var type = await Filename(N.PathType, relative);
        if (type is not Atom { Name: N.Relative }) throw Match(type);

        return relative;
    }

    private async ValueTask<(bool Valid, Term Name)> CheckLocation(Term cwd, Term name)
    {
        bool slash = await IsDirectory(name);
        var parts = new List<Term>();
        var dot = Term.String(N.Current);
        foreach (var part in Cons.Items(await Filename(N.Split, name)))
            if (!IsTrue(await Call(
                StringFloatNativeNames.Module,
                N.Equal,
                part,
                dot
            )))
                parts.Add(part);
        var parent = Term.String(N.Parent);
        bool valid = parts.Count != 0;
        Term result = valid ? name : dot;
        int depth = 0;
        for (int index = 0; index < parts.Count; index++)
        {
            if (!parts[index].Equals(parent))
            {
                depth++;
                continue;
            }
            if (index == parts.Count - 1 || depth == 0 && parts[^1].Equals(parent))
                throw Error(
                    N.CheckName,
                    1,
                    2394,
                    Term.Tuple(Term.A(N.InvalidName), name)
                );
            if (depth == 0)
            {
                result = parts[^1];
                valid = false;
                break;
            }
            depth--;
        }
        if (!valid)
        {
            var target = cwd is Nil ? Term.String(N.EmptyDirectory) : cwd;
            _ = await Call(
                ErrorLoggerLibraryNames.Module,
                N.Format,
                Term.String(N.LocationWarning),
                Term.List(await WithCwd(cwd, name), target)
            );
        }

        return (valid, await WithTrailingSlash(result, slash));
    }
}
