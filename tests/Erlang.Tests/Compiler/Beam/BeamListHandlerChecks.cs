using static Erlang.Tests.BeamHandlerRoutingNames;
using static Erlang.Tests.BeamListHandlerNames;
using static Erlang.Tests.BeamOpcodeEdgeBytes;
using Body = Erlang.Tests.BeamOpcodeEdgeNames;

namespace Erlang.Tests;

internal static class BeamListHandlerChecks
{
    private static BeamModule Prepare(
        byte[] moves,
        string function = Flatten,
        int arity = 1,
        string module = Lists,
        bool wrongSlot = false,
        bool badRoot = false
    )
    {
        int slot = badRoot ? 1 : 0;
        byte[] image = Image(
            [
                .. Start(
                    1,
                    2,
                    2,
                    1
                ),
                Allocate, U(slot + 1), U(1), Try, Y(slot), F(3),
                .. moves, BeamOpaqueJoinNames.ExternalCall, U(arity), U(0),
                Label, U(3), TryCase, Y(wrongSlot ? 1 : slot), Move, A(7), X(0),
                Deallocate, U(slot + 1), Return
            ],
            importFunction: function,
            importArity: arity,
            importModule: module
        );

        return BeamModule.Prepare(image, new BeamDependencySelection([module]));
    }

    private static void Refuse(Func<BeamModule> prepare)
    {
        try
        {
            if (!prepare().Supports(Body.Run, 1)) return;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return;
        }
        throw new InvalidOperationException(Failure);
    }

    internal static Task Admission()
    {
        byte[] atom = [Move, A(8), X(0)];
        byte[] nil = [Move, A(0), X(0)];
        byte[] second = [Move, A(8), X(1)];
        byte[] bothNil = [.. nil, Move, A(0), X(1)];
        foreach (var proof in new[]
        {
            Prepare(atom), Prepare([.. nil, .. atom], Reverse), Prepare(second, Member, 2),
            Prepare([.. atom, .. second], Append, 2), Prepare([.. atom, .. second], Duplicate, 2),
            Prepare([.. atom, Move, A(0), X(1)], Map, 2)
        })
            if (!proof.Supports(Body.Run, 1))
                throw new InvalidOperationException(Failure);
        Refuse(() => Prepare([]));
        Refuse(() => Prepare(nil));
        Refuse(() => Prepare([.. atom, .. nil]));
        Refuse(() => Prepare([Move, X(0), X(1), .. atom, Move, X(1), X(0)]));
        Refuse(() => Prepare(atom, Unknown));
        Refuse(() => Prepare(atom, module: OtherModule));
        Refuse(() => Prepare(atom, wrongSlot: true));
        Refuse(() => Prepare(atom, badRoot: true));
        Refuse(() => Prepare([.. atom, Jump, F(3)]));
        Refuse(() => Prepare([.. nil, .. second], Append, 2));
        Refuse(() => Prepare(bothNil, Zip, 2));
        Refuse(() => Prepare([Move, A(0), X(1)], Map, 2));
        Refuse(() => Prepare([.. atom, Move, A(0), X(1)], Member, 2));

        return Task.CompletedTask;
    }

    internal static async Task CaughtAndOverride()
    {
        var selection = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Lists)]);
        var startup = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, startup, CancellationToken.None);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var module = Prepare([Move, A(8), X(0)]);
        var result = await actor.InvokeAsync(context => module.Invoke(context, Body.Run, Term.I(1)).AsTask());
        if (!result.Equals(Term.A(Body.Marker)))
            throw new InvalidOperationException(Failure);

        int calls = 0;
        runtime.Modules.Apply(registry =>
        {
            registry.DeleteModule(Lists);
            registry.Register(
                Lists,
                Flatten,
                1,
                (_, _) =>
                {
                    Interlocked.Increment(ref calls);

                    return ValueTask.FromResult<Term>(Term.A(Body.Other));
                }
            );
        });
        try
        {
            _ = await actor.InvokeAsync(context => module.Invoke(context, Body.Run, Term.I(1)).AsTask());
        }
        catch (InvalidDataException) when (calls == 1)
        {
            return;
        }
        throw new InvalidOperationException(Failure);
    }
}
