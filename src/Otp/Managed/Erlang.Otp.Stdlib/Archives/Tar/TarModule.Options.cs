// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private sealed class ReadSettings(Term cwd)
    {
        internal Term Cwd { get; set; } = cwd;
        internal bool Keep { get; set; }
        internal bool Verbose { get; set; }
        internal bool Memory { get; set; }
        internal Term Files { get; set; } = Term.A(N.All);
        internal Term Chunks { get; set; } = Term.I(ChunkSize);
        internal Term Maximum { get; set; } = Term.A(N.Infinity);
        internal List<Term> Modes { get; } = [];

        internal Term Record() => Term.Tuple(
            Term.A(N.ReadOptionsTag),
            Cwd,
            Boolean(Keep),
            Files,
            Term.A(Memory ? N.Memory : N.File),
            Cons.From(Modes),
            Boolean(Verbose),
            Chunks,
            Maximum
        );
    }

    private async ValueTask<ReadSettings> ReadOptions(Term options, bool extract)
    {
        Term cwd;
        using (Frame(N.DefaultOptions, 0, 2449))
            cwd = Result(await File(N.GetCwd));
        var settings = new ReadSettings(cwd);
        while (options is Cons item)
        {
            options = item.Tail;
            switch (item.Head)
            {
                case Atom { Name: N.Compressed or N.Cooked }:
                    settings.Modes.Add(item.Head);
                    break;
                case Atom { Name: N.Verbose }:
                    settings.Verbose = true;
                    break;
                case Atom { Name: N.KeepOldFiles } when extract:
                    settings.Keep = true;
                    break;
                case Atom { Name: N.Memory } when extract:
                    settings.Memory = true;
                    break;
                case TupleTerm { Items: [Atom { Name: N.Cwd }, var directory] } when extract:
                    settings.Cwd = directory;
                    break;
                case TupleTerm { Items: [Atom { Name: N.MaxSize }, var limit] } when extract:
                    settings.Maximum = limit;
                    break;
                case TupleTerm { Items: [Atom { Name: N.Chunk }, var count] } when extract:
                    settings.Chunks = count;
                    break;
                case TupleTerm { Items: [Atom { Name: N.Files }, var files] } when extract:
                    settings.Files = await Call(OrdsetCoreNames.Module, N.FromList, files);
                    break;
            }
        }
        settings.Modes.Reverse();
        if (options is not Nil)
            throw Clause(
                extract ? N.ExtractOptions : N.ReadOptions,
                extract ? 2452 : 2476,
                options,
                settings.Record()
            );

        return settings;
    }

    private async ValueTask<Term> Extract(Term name, Term options)
    {
        if (name is not (Nil or Cons))
        {
            if (name is not (BitString { IsBinary: true }
                or TupleTerm { Items: [Atom { Name: N.Binary or N.File }, _] }
                or TupleTerm { Items: [Atom { Name: N.Reader }, _, _, _, _] })
                || options is not (Nil or Cons))
                throw Clause(
                    N.Extract,
                    335,
                    name,
                    options
                );
        }
        if (options is not (Nil or Cons)) throw Clause(
            N.DoExtract,
            344,
            name,
            options
        );
        var settings = await ReadOptions(options, true);
        if (settings.Maximum is Integer limit
            && name is TupleTerm { Items: [Atom { Name: N.Binary }, BitString { IsBinary: true } data] }
            && settings.Modes.Remove(Term.A(N.Compressed)))
        {
            var output = await Inflate(data, limit.Value);
            if (IsError(output)) return output;
            name = Term.Tuple(Term.A(N.Binary), output);
        }

        return await Fold(name, settings, true);
    }

    private async ValueTask<Term> Table(Term name, Term options)
    {
        if (options is not (Nil or Cons)) throw Clause(
            N.Table,
            570,
            name,
            options
        );

        return await Fold(name, await ReadOptions(options, false), false);
    }
}
