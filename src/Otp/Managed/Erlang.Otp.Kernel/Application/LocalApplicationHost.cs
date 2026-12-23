namespace Erlang;

/// <summary>Local OTP controller for a host with a catalog of application specifications.</summary>
public sealed class LocalApplicationHost
{
    private readonly SourceApplicationController controller;
    private readonly ProcessRuntime runtime;

    private LocalApplicationHost(ProcessRuntime runtime, SourceApplicationController controller)
    {
        this.runtime = runtime;
        this.controller = controller;
    }

    public static LocalApplicationHost? Attach(ProcessRuntime runtime)
        => SourceApplicationController.Attach(runtime.Modules) is { } local ? new(runtime, local) : null;

    public Term Install(Term descriptor) => controller.Install(runtime, descriptor);

    public Task<Term> Completion(string name) => controller.Completion(name);

    public Task<Term> Shutdown => controller.Shutdown;

    public async Task StopAsync()
    {
        var worker = runtime.Spawn(async context =>
        {
            await controller.StopAll(context);

            return Nil.Value;
        });
        var reason = await worker.Completion;
        if (reason is not Atom { Name: ApplicationProtocol.Normal })
            throw new InvalidOperationException(reason.ToString());
    }
}
