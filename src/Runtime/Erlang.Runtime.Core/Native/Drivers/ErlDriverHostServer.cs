using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;

namespace Erlang;

internal static class ErlDriverHostServer
{
    internal static async Task<int> RunAsync(string[] arguments)
    {
        if (!OperatingSystem.IsWindows()) return 1;
        ErlDriverHostPeer? peer = null;
        ErlDriverHostEngine? engine = null;
        var peerReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var initialized = new SemaphoreSlim(1, 1);
        var shutdown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task nativeFailureObserver = Task.CompletedTask;
        try
        {
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            if (arguments.Length % ErlDriverHostNames.OptionPairWidth != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            for (int index = 0; index < arguments.Length; index += ErlDriverHostNames.OptionPairWidth) options.Add(arguments[index], arguments[index + 1]);
            if (options.Count != ErlDriverHostNames.OptionCount) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            string session = options[ErlDriverHostNames.SessionArgument];
            if (session.Length != ErlDriverHostNames.SessionHexLength || !session.All(character => char.IsAsciiHexDigit(character)))
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            int parentId = int.Parse(options[ErlDriverHostNames.ParentArgument], CultureInfo.InvariantCulture);
            int maximumFrame = int.Parse(options[ErlDriverHostNames.MaximumFrameArgument], CultureInfo.InvariantCulture);
            if (maximumFrame < ErlDriverHostNames.MinimumFrameBytes || parentId <= 0 || parentId == Environment.ProcessId)
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            using var parent = Process.GetProcessById(parentId);
            var configuration = ErlDriverServerConfiguration.Read();
            using var control = new NamedPipeClientStream(
                ErlDriverHostNames.LocalPipeServer,
                options[ErlDriverHostNames.ControlArgument],
                PipeDirection.InOut,
                PipeOptions.Asynchronous
            );
            using var events = new NamedPipeClientStream(
                ErlDriverHostNames.LocalPipeServer,
                options[ErlDriverHostNames.EventsArgument],
                PipeDirection.InOut,
                PipeOptions.Asynchronous
            );
            using var startup = new CancellationTokenSource(ErlDriverHostNames.PipeConnectTimeout);
            await Task.WhenAll(control.ConnectAsync(startup.Token), events.ConnectAsync(startup.Token)).ConfigureAwait(false);
            ErlDriverHostPipeIdentity.RequireParent(control, parentId);
            ErlDriverHostPipeIdentity.RequireParent(events, parentId);
            peer = new(
                new(control, session, maximumFrame),
                new(events, session, maximumFrame),
                session,
                true,
                async (request, cancellation) =>
                {
                    await peerReady.Task.ConfigureAwait(false);
                    if (request.Operation == ErlDriverHostOperation.Initialize)
                    {
                        await initialized.WaitAsync(cancellation).ConfigureAwait(false);
                        try
                        {
                            if (Volatile.Read(ref engine) is not null || request.Driver != 0 || request.Port != 0 || request.Actor != 0
                                || request.Command != 0 || request.Name is not null || request.SchedulerThread)
                                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                            var input = ErlDriverPrimitiveWire.Decode<ErlDriverInitializeRequest>(request.Data);
                            if (!Path.IsPathFullyQualified(input.StartupDirectory))
                                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                            Directory.SetCurrentDirectory(input.StartupDirectory);
                            ErlDriverWindowsLoader.InitializeSearchPath(input.StartupDirectory);
                            var created = await ErlDriverHostEngine.CreateAsync(peer!, session, configuration.Input(input.SystemInfo)).ConfigureAwait(false);
                            Volatile.Write(ref engine, created);
                            nativeFailureObserver = ObserveFailure(created, peer!, shutdown.Task);

                            return request with { Kind = ErlDriverHostKind.Response, NativeResult = 0, Name = null, Data = null };
                        }
                        finally
                        {
                            initialized.Release();
                        }
                    }
                    var active = Volatile.Read(ref engine) ?? throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                    var response = await active.Handle(request, cancellation).ConfigureAwait(false);
                    if (request.Operation == ErlDriverHostOperation.Shutdown)
                    {
                        await peer!.SealEventsAsync().ConfigureAwait(false);
                        shutdown.TrySetResult();
                    }

                    return response;
                },
                static (_, _) => throw new InvalidDataException(ErlDriverHostNames.InvalidFrame)
            );
            peerReady.TrySetResult();
            Task parentExit = parent.WaitForExitAsync();
            Task first = await Task.WhenAny(peer.Completion, parentExit).ConfigureAwait(false);
            if (first == parentExit) return 1;
            await peer.Completion.ConfigureAwait(false);
            // Parent closes pipes only AFTER receiving the native cleanup reply
            // and all ordered events. EOF before that is a failed host session.
            if (!shutdown.Task.IsCompletedSuccessfully) return 1;
            await peer.DisposeAsync().ConfigureAwait(false);
            await nativeFailureObserver.ConfigureAwait(false);

            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);

            return 1;
        }
        // On lost parent/transport do not wait indefinitely for callbacks that
        // need that parent. This dedicated process exits; its OS-owned images
        // and threads die with it. No successful unload/cleanup is advertised.
    }

    private static async Task ObserveFailure(ErlDriverHostEngine engine, ErlDriverHostPeer peer, Task shutdown)
    {
        var failure = engine.Failure;
        if (await Task.WhenAny(failure, shutdown).ConfigureAwait(false) == failure)
            await peer.AbortAsync(await failure.ConfigureAwait(false)).ConfigureAwait(false);
    }

}
