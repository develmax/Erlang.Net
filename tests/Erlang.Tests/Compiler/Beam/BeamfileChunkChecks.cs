using System.Buffers.Binary;

namespace Erlang.Tests;

internal static class BeamfileChunkChecks
{
    internal static async Task Valid()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ErlangFunction body = BeamfileChunkAccess.Capture(runtime);
        await actor.InvokeAsync(async context =>
        {
            byte[] data = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
            byte[] good = BeamfileChunkAccess.Form(BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, data));
            foreach (BitString input in new[] { new BitString(good), BeamfileChunkAccess.Unaligned(good) })
                BeamfileChunkAccess.Require((await body(context, [input, BeamfileChunkAccess.Identifier])).Equals(new BitString(data)));
            byte[] duplicate = BeamfileChunkAccess.Form(
                BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, [1]),
                BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, [2, 3])
            );
            BeamfileChunkAccess.Require((await body(context, [new BitString(duplicate.Concat(new byte[] { 255 }).ToArray()), BeamfileChunkAccess.Identifier]))
                .Equals(new BitString(new byte[] { 2, 3 })));
            byte[] high = BeamfileChunkAccess.Form(BeamfileChunkAccess.Chunk(0x80000001, [7]));
            Term highExpected = IntPtr.Size == 8 ? Term.A(BeamfileChunkNames.Undefined) : new BitString(new byte[] { 7 });
            BeamfileChunkAccess.Require((await body(context, [new BitString(high), Term.List(
                Term.I(128),
                Term.I(0),
                Term.I(0),
                Term.I(1)
            )])).Equals(highExpected));
            byte[] positive = BeamfileChunkAccess.Form(BeamfileChunkAccess.Chunk(0x7FFFFFFF, [9]));
            BeamfileChunkAccess.Require((await body(context, [new BitString(positive), Term.List(
                Term.I(127),
                Term.I(255),
                Term.I(255),
                Term.I(255)
            )])).Equals(new BitString(new byte[] { 9 })));
            byte[] allHigh = BeamfileChunkAccess.Form(BeamfileChunkAccess.Chunk(0xFFFFFFFF, [8]));
            Term allHighExpected = IntPtr.Size == 8 ? Term.A(BeamfileChunkNames.Undefined) : new BitString(new byte[] { 8 });
            BeamfileChunkAccess.Require((await body(context, [new BitString(allHigh), Term.List(
                Term.I(255),
                Term.I(255),
                Term.I(255),
                Term.I(255)
            )])).Equals(allHighExpected));
            byte[] emptyLast = BeamfileChunkAccess.Form(
                BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, [1]),
                BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, [])
            );
            BeamfileChunkAccess.Require((await body(context, [new BitString(emptyLast), BeamfileChunkAccess.Identifier])).Equals(Term.A(BeamfileChunkNames.Undefined)));
            byte[] padded = BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, [7]);
            padded[^1] = 255;
            BeamfileChunkAccess.Require((await body(context, [new BitString(BeamfileChunkAccess.Form(padded)), BeamfileChunkAccess.Identifier])).Equals(new BitString(new byte[] { 7 })));

            return true;
        });
    }

    internal static async Task Malformed()
    {
        await using var runtime = new ProcessRuntime(1);
        ErlangFunction body = BeamfileChunkAccess.Capture(runtime);
        await runtime.InitializeModulesAsync(registry => registry.InstallPreloaded(target =>
            target.Register(
                BeamfileChunkNames.Module,
                BeamfileChunkNames.Function,
                BeamfileChunkNames.Arity,
                body
            )));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            byte[] chunk = BeamfileChunkAccess.Chunk(BeamfileChunkNames.DataId, [5]);
            byte[] negative = chunk.ToArray();
            BinaryPrimitives.WriteInt32BigEndian(negative.AsSpan(BeamfileChunkNames.WordBytes), -1);
            byte[] huge = chunk.ToArray();
            BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(BeamfileChunkNames.WordBytes), int.MaxValue);
            foreach (byte[] input in new[] {
                Array.Empty<byte>(), BeamfileChunkAccess.Form(chunk, [1]),
                BeamfileChunkAccess.Form(negative), BeamfileChunkAccess.Form(huge),
                BeamfileChunkAccess.Form(chunk[..^1]) })
                BeamfileChunkAccess.Require((await body(context, [new BitString(input), BeamfileChunkAccess.Identifier])).Equals(Term.A(BeamfileChunkNames.Undefined)));
            foreach (var arguments in new Term[][] {
                [Term.I(1), BeamfileChunkAccess.Identifier],
                [new BitString([128], 1), BeamfileChunkAccess.Identifier],
                [new BitString(chunk), Term.List(Term.I(68), Term.I(65), Term.I(84))],
                [new BitString(chunk), new Cons(Term.I(68), Term.A(BeamfileChunkNames.Identifier))],
                [Term.I(1), Term.A(BeamfileChunkNames.Identifier)] })
            {
                bool failed = false;
                try
                {
                    _ = await runtime.Modules.Call(
                        context,
                        BeamfileChunkNames.Module,
                        BeamfileChunkNames.Function,
                        arguments
                    );
                }
                catch (ErlangException error)
                {
                    failed = error.Reason.Equals(Term.A(BeamfileChunkNames.BadArgument))
                        && error.StackTraceTerm is Cons { Head: TupleTerm frame }
                        && frame.Items[0].Equals(Term.A(BeamfileChunkNames.Module))
                        && frame.Items[1].Equals(Term.A(BeamfileChunkNames.Function))
                        && frame.Items[2].Equals(Cons.From(arguments));
                }
                BeamfileChunkAccess.Require(failed);
            }

            return true;
        });
    }

    internal static async Task Owner()
    {
        var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            ErlangFunction body = BeamfileChunkAccess.Capture(runtime);
            await using (var other = new RuntimeNodeFoundationHostActor(foreign))
                await other.InvokeAsync(async context =>
                {
                    bool failed = false;
                    try
                    {
                        _ = await body(context, [new BitString([]), BeamfileChunkAccess.Identifier]);
                    }
                    catch (InvalidOperationException)
                    {
                        failed = true;
                    }
                    BeamfileChunkAccess.Require(failed);

                    return true;
                });
            actor = new(runtime);
            ProcessContext saved = await actor.Ready;
            await actor.InvokeAsync(async context =>
            {
                ((CancellationTokenSource)typeof(ProcessContext).GetProperty(PersistentArenaHostNames.Stop,
                    PersistentArenaHostNames.Members)!.GetValue(context)!).Cancel();
                bool failed = false;
                try
                {
                    _ = await body(context, [new BitString([]), BeamfileChunkAccess.Identifier]);
                }
                catch (OperationCanceledException)
                {
                    failed = true;
                }
                BeamfileChunkAccess.Require(failed);

                return true;
            });
            await runtime.DisposeAsync();
            bool closed = false;
            try
            {
                _ = await body(saved, [new BitString([]), BeamfileChunkAccess.Identifier]);
            }
            catch (ObjectDisposedException)
            {
                closed = true;
            }
            BeamfileChunkAccess.Require(closed);
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            finally
            {
                await runtime.DisposeAsync();
            }
        }
    }
}
