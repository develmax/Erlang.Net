// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private sealed record WrittenEntry(BitString Name, Header Header);

    private async ValueTask<Term> WriteArchive(Term destination, Term files, Term arguments)
    {
        Options settings;
        BitString comment;
        using (Frame(N.DoWrite, 3, 656))
        {
            settings = await Parse(Operation.Create, files, arguments);
            (comment, _) = await Encode(settings.Comment);
        }
        var state = await DeviceOpen(settings.Output, destination, settings.Modes(F.Write));
        var output = new OutputChannel(
            this,
            settings.Output,
            destination,
            state
        );
        var entries = new List<WrittenEntry>();
        var stream = await Call(Z.Module, Z.Open);
        bool closed = false;
        try
        {
            BigInteger end;
            using (Frame(N.DoWrite, 3, 663))
                end = await WriteFiles(
                    files,
                    stream,
                    settings,
                    output,
                    entries
                );
            _ = await Call(Z.Module, Z.Close, stream);
            closed = true;
            await WriteDirectory(
                entries,
                output,
                end,
                comment,
                settings
            );
            var result = await output.Close();

            return Success(await Device(settings.Output, Term.A(N.Flush), result));
        }
        catch
        {
            if (!closed)
            {
                try
                {
                    _ = await Call(Z.Module, Z.Close, stream);
                }
                catch (ErlangException)
                {
                    // do_zip/3 catches zlib cleanup failures before closing the output.
                }
            }
            await output.Abort();
            throw;
        }
    }

    private async ValueTask<BigInteger> WriteFiles(
        Term files,
        Term stream,
        Options settings,
        OutputChannel output,
        List<WrittenEntry> entries
    )
    {
        var pending = new Stack<Term>();
        pending.Push(files);
        BigInteger position = 0;
        while (pending.TryPop(out var current))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (current is Nil) continue;
            if (current is not Cons next) throw new ErlangException(ErlangErrorReasons.FunctionClause);
            pending.Push(next.Tail);
            Term file = next.Head;
            Term path = await WithCwd(settings.Cwd, file);
            Term value = await Device(settings.Input, Term.Tuple(Term.A(N.FileInfo), path, TimeMode(N.Posix)), Nil.Value);
            if (!FileInfo(value)) throw Error(
                N.WriteFiles,
                6,
                1302,
                Term.Tuple(Term.A(N.BadRecord), value)
            );
            var info = ((TupleTerm)value).Items;
            bool directory = info[Kind] switch
            {
                Atom { Name: F.Directory } => true,
                Atom { Name: N.Regular } => false,
                _ => throw Choice(info[Kind])
            };
            BigInteger size = directory ? 0 : Number(info[Size]);
            Term name = await SourceName(file, directory);
            var (encoded, flags) = await Encode(name);
            int method = await Compression(
                encoded,
                size,
                settings,
                directory
            );
            var header = new Header
            {
                Version = size >= uint.MaxValue ? Zip64Version : method == Deflated ? DeflateVersion : StoreVersion,
                Flags = flags,
                Method = method,
                Original = size,
                NameLength = encoded.ByteLength,
                ModifiedTime = await Posix(info[Modified]),
                AccessedTime = await Posix(info[Accessed]),
                CreatedTime = await Call(OsNativeNames.Module, N.SystemTime, Term.A(N.Second)),
                Uid = info[User],
                Gid = info[Group],
                Offset = position
            };
            int mode = info[Mode] is Atom { Name: N.Undefined } ? directory ? DirectoryMode : RegularMode
                : (int)(Number(info[Mode]) & Permissions);
            header.Attributes = (uint)mode << 16;
            var extra = ExtraBytes(header, settings, false);
            header.ExtraLength = extra.ByteLength;
            await SetDosDate(header, header.ModifiedTime);
            await output.Write(PackHeader(header, false));
            await output.Write(Latin1(encoded));
            await output.Write(extra);
            var offset = position + LocalLength + encoded.ByteLength;
            if (!directory && size != 0)
                await WriteFile(
                    path,
                    settings,
                    stream,
                    output,
                    header
                );
            if (settings.Verbose)
            {
                using var frame = Frame(N.WriteFiles, 6, 1330);
                _ = await Feedback(name, true);
            }
            await output.Patch(position + CrcOffset, Bytes(writer => writer.Write(header.Checksum)));
            if (size >= uint.MaxValue)
                await output.Patch(offset + Zip64CompressedOffset, Bytes(writer => writer.Write(Low64(header.Compressed))));
            else
                await output.Patch(position + CrcOffset + sizeof(uint), Bytes(writer => writer.Write(Low32(header.Compressed))));
            await output.End();
            entries.Add(new WrittenEntry(encoded, header));
            position = offset + header.ExtraLength + header.Compressed;
            if (directory)
            {
                var children = await Device(settings.Input, Term.Tuple(Term.A(N.List), path), Nil.Value);
                Term reversed = Nil.Value;
                foreach (Term child in Cons.Items(children))
                    reversed = new Cons(await Filename(N.Join, Term.List(file, child)), reversed);
                pending.Push(reversed);
            }
        }

        return position;
    }

    private async ValueTask<int> Compression(
        BitString encoded,
        BigInteger size,
        Options settings,
        bool directory
    )
    {
        if (size < MinCompress || directory) return Stored;
        var suffix = await Filename(N.Extension, Latin1(encoded));

        async ValueTask<bool> Matches(Term filter)
            => filter is Atom { Name: N.All } || IsTrue(await Lists(N.Member, suffix, filter));

        return await Matches(settings.Compress) && !await Matches(settings.Uncompress) ? Deflated : Stored;
    }

    private async ValueTask WriteFile(
        Term path,
        Options settings,
        Term stream,
        OutputChannel output,
        Header header
    )
    {
        var command = Term.Tuple(Term.A(F.Open), path, settings.Modes());
        var input = new InputChannel(this, settings.Input, await Device(settings.Input, command, Nil.Value));
        bool deflate = header.Method == Deflated;
        try
        {
            if (deflate)
                await CheckZlib(
                    Z.DeflateInit,
                    stream,
                    Term.A(Z.DefaultLevel),
                    Term.A(Z.Method),
                    Term.I(RawWindow),
                    Term.I(DeflateMemory),
                    Term.A(Z.DefaultStrategy)
                );
            Term checksum = Term.I(0);
            for (var remaining = header.Original; remaining > 0;)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                int length = (int)BigInteger.Min(WriteChunk, remaining);
                var data = await input.Read(length);
                if (data is Atom { Name: F.Eof })
                    throw Error(
                        N.WriteFile,
                        10,
                        deflate ? 1438 : 1429,
                        Match(Term.Tuple(Nil.Value, new Integer(header.Compressed))).Reason
                    );
                checksum = await Bif(N.Crc, checksum, data);
                var compressed = deflate
                    ? await Call(
                        Z.Module,
                        Z.Deflate,
                        stream,
                        data,
                        Term.A(remaining == length ? Z.Finish : Z.FullFlush)
                    )
                    : data;
                header.Compressed += Number(await Bif(N.IoSize, compressed));
                await output.Write(compressed);
                remaining -= length;
            }
            if (deflate) await CheckZlib(Z.DeflateEnd, stream);
            header.Checksum = (uint)Number(checksum);
        }
        finally
        {
            _ = await input.Close();
        }
    }

    private async ValueTask CheckZlib(string operation, params Term[] args)
    {
        var result = await Call(Z.Module, operation, args);
        if (!result.Equals(Ok)) throw Match(result);
    }
}
