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
    private async ValueTask<Term> Extract(Term source, Term arguments)
    {
        Options settings;
        using (Frame(N.DoExtract, 2, 419))
            settings = await Parse(Operation.Extract, source, arguments);
        var state = await DeviceOpen(settings.Input, source, settings.Modes());
        var input = new InputChannel(this, settings.Input, state);
        try
        {
            Directory directory;
            using (Frame(N.DoExtract, 2, 425))
                directory = await Central(input, settings, Operation.Extract);
            var stream = await Call(Z.Module, Z.Open);
            try
            {
                using var frame = Frame(N.DoExtract, 2, 429);

                return Success(await ReadFiles(
                    input,
                    directory.Entries,
                    stream,
                    settings
                ));
            }
            finally
            {
                _ = await Call(Z.Module, Z.Close, stream);
            }
        }
        finally
        {
            _ = await input.Close();
        }
    }

    private async ValueTask<bool> Accepted(Options settings, TupleTerm entry, Term extra)
    {
        if (settings.Filter == null) return true;
        var result = await Apply(settings.Filter, Term.Tuple(entry, extra, settings.Cwd));

        return IsTrue(result);
    }

    private async ValueTask<Term> ReadFiles(
        InputChannel input,
        IEnumerable<Term> entries,
        Term stream,
        Options settings
    )
    {
        var pending = new Stack<Term>();
        foreach (var item in entries)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var pair = Pair(item);
            var entry = (TupleTerm)pair.Items[0];
            using (Frame(N.ReadFiles, 5, 2253))
                if (!await Accepted(settings, entry, pair.Items[1])) continue;
            using var frame = Frame(N.ReadFiles, 5, 2257);
            var result = await ReadEntry(
                input,
                pair,
                stream,
                settings
            );
            if (result != null) pending.Push(result.Value.Value);
        }
        Term files = Nil.Value;
        while (pending.TryPop(out var output))
        {
            var result = await Device(settings.Output, Term.A(N.Flush), output);
            files = new Cons(result, files);
        }

        return files;
    }

    private async ValueTask<(bool Directory, Term Value)?> ReadEntry(
        InputChannel input,
        TupleTerm pair,
        Term stream,
        Options settings
    )
    {
        var entry = (TupleTerm)pair.Items[0];
        var extra = Pair(pair.Items[1]);
        await input.Seek(N.Bof, Number(entry.Items[EntryOffset]));
        var bytes = await input.Read(LocalLength);
        if (bytes is Atom { Name: F.Eof }) return null;
        if (bytes is not BitString block || block.ByteLength < sizeof(uint) || U32(block.ByteSpan) != LocalSignature)
            throw Throw(Term.Tuple(Term.A(N.BadLocalHeader), Term.Tuple(bytes, input.State)));
        var header = ParseHeader(block.ByteSpan, false);
        var fields = await input.Read(header.NameLength + header.ExtraLength);
        var (name, extras, _) = await NameAndExtras(header, fields, false);
        Update(header, extras, settings);
        if ((header.Flags & Descriptor) != 0)
        {
            header.Compressed = Number(entry.Items[EntryCompressed]);
            header.Checksum = (uint)Number(extra.Items[1]);
        }
        var (valid, location) = await CheckLocation(settings.Cwd, name);
        bool include = valid || await Accepted(settings, Term.Tuple(With(entry, EntryName, location)), extra);
        var path = await WithCwd(settings.Cwd, location);
        bool directory = await IsDirectory(name);
        if (!include || directory && settings.Skip) return null;
        Term output;
        if (directory)
            output = await Device(settings.Output, Term.Tuple(Term.A(N.EnsurePath), path), Nil.Value);
        else
        {
            uint checksum;
            using (Frame(N.ReadFile, 11, 2321))
                (output, checksum) = await ReadContents(
                    input,
                    stream,
                    path,
                    settings,
                    header
                );
            if ((header.Flags & Descriptor) != 0) await input.Seek(N.Cur, DescriptorBytes);
            if (settings.Verbose)
            {
                using var frame = Frame(N.ReadFile, 11, 2325);
                _ = await Feedback(name, false);
            }
            if (checksum != header.Checksum) throw Throw(Term.Tuple(name, Term.A(N.BadCrc)));
        }
        var info = await Device(settings.Output, Term.Tuple(Term.A(N.FileInfo), path), output);
        if (!FileInfo(info)) throw new ErlangException(Term.Tuple(Term.A(N.BadRecord), info));
        var metadata = With((TupleTerm)info, Mode, ((TupleTerm)entry.Items[EntryInfo]).Items[Mode]);
        metadata[Modified] = await ModifiedDate(header);
        metadata[Accessed] = await AccessedDate(header);
        metadata[Created] = await CreatedDate(header);
        var updated = Term.Tuple(metadata);
        if (directory)
        {
            var write = Functions.Bind(settings.Output ? N.Input : N.Disk);
            var delay = Functions.Bind(
                N.SetLater,
                write,
                updated,
                path
            );
            output = await Device(settings.Output, Term.Tuple(Term.A(N.Delay), delay), output);
        }
        else
            output = await Device(settings.Output, MetadataCommand(path, updated), output);

        return (directory, output);
    }

    private async ValueTask<(Term File, uint Checksum)> ReadContents(
        InputChannel input,
        Term stream,
        Term path,
        Options settings,
        Header header
    )
    {
        bool compressed = header.Method == Deflated;
        if (!compressed && header.Method != Stored) throw Throw(N.BadFile);
        if (compressed) await CheckZlib(Z.InflateInit, stream, Term.I(RawWindow));
        var modes = new Cons(Term.A(F.Write), settings.Modes());
        var initial = await Device(settings.Output, Term.Tuple(Term.A(F.Open), path, modes), Nil.Value);
        var output = new OutputChannel(
            this,
            settings.Output,
            path,
            initial
        );
        Term checksum = Term.I(0);
        try
        {
            for (BigInteger remaining = header.Compressed; remaining > 0;)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                int count = (int)BigInteger.Min(ReadChunk, remaining);
                var bytes = await input.Read(count);
                if (bytes is Atom { Name: F.Eof })
                    throw Error(
                        N.ReadArchive,
                        8,
                        compressed ? 2445 : 2452,
                        Match(Term.Tuple(initial, input.State)).Reason
                    );
                Term expanded = compressed ? await Call(
                    Z.Module,
                    Z.Inflate,
                    stream,
                    bytes
                ) : bytes;
                checksum = await Bif(N.Crc, checksum, expanded);
                await output.Write(expanded);
                remaining -= count;
            }
            if (compressed)
            {
                try
                {
                    _ = await Call(Z.Module, Z.InflateEnd, stream);
                }
                catch (ErlangException)
                {
                    // OTP checks the CRC after closing the output even when
                    // inflateEnd reports a truncated stream.
                }
            }

            return (await output.Close(), (uint)Number(checksum));
        }
        catch
        {
            await output.Abort();
            throw;
        }
    }
}
