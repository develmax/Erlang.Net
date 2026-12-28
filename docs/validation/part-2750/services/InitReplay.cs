using System.Text.Json;
using Erlang;
using Erlang.Tests;
using static Erlang.Term;

internal static class InitReplay
{
    internal static async Task Run()
    {
        using var input = typeof(InitReplay).Assembly.GetManifestResourceStream(InitProtocolNames.Image)
            ?? throw new InvalidDataException(InitProtocolNames.Image);
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        var image = buffer.ToArray();
        var startup = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed("erlang"),
            RuntimeModuleSelection.Managed("lists"),
            RuntimeModuleSelection.BeamWithRegistryImports("init", image, ["erlang", "lists"])
        ]);
        await using var vm = await ProcessRuntime.CreateAsync(startup);
        var init = vm.LibrarySelection.Modules.Single(item => item.Module == "init");
        OsContract.Require(init.Backend == RuntimeModuleBackend.Beam && init.InputSha256 == InitProtocolNames.ImageHash);

        File.WriteAllText("init-imports.json", JsonSerializer.Serialize(init.RegistryImports));
        await OsContract.Exercise(vm, async caller =>
        {
            foreach (string name in new[] { "get_arguments", "get_plain_arguments", "get_plain_arguments", "get_arguments" })
            {
                async Task Missing()
                {
                    var home = await vm.Modules.Call(caller, "init", "get_argument", A("home"));
                    OsContract.Require(home.Equals(A("error")));
                }

                await Missing();
                var reply = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
                var child = vm.Spawn(async process =>
                {
                    try
                    {
                        reply.SetResult(await vm.Modules.Call(process, "init", name));
                    }
                    catch (Exception failure)
                    {
                        reply.SetException(failure);
                        throw;
                    }

                    return Nil.Value;
                });
                var result = await reply.Task.WaitAsync(TimeSpan.FromMilliseconds(700));
                OsContract.Require(result is Nil);
                OsContract.Require((await child.Completion.WaitAsync(TimeSpan.FromSeconds(2))).Equals(A("normal")));
                await Missing();
                Console.WriteLine($"PASS init:{name}/0 returned []");
            }
        });

        var profile = SafeSupervisorContract.Selection(null).ToDictionary(module => module.Module);
        var needed = new HashSet<string>();

        void Include(string name)
        {
            if (!needed.Add(name))
                return;
            foreach (string module in profile[name].Dependencies)
                Include(module);
        }

        Include("kernel");
        Include("proc_lib");
        Include("sys");
        var libraries = needed.Select(name => name == "init"
            ? RuntimeModuleSelection.BeamWithRegistryImports("init", image, ["erlang", "lists", "io_lib", "unicode"])
            : profile[name]);
        await using var service = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(libraries));
        var actual = service.LibrarySelection.Modules.Single(module => module.Module == "init");
        OsContract.Require(actual.Backend == RuntimeModuleBackend.Beam && actual.InputSha256 == InitProtocolNames.ImageHash);
        File.WriteAllText("mixed-imports.json", JsonSerializer.Serialize(actual.RegistryImports));
        await OsContract.Exercise(service, async caller =>
        {
            var descriptor = Term.Tuple(A("application"), A("kernel"), Nil.Value);
            var start = await service.Modules.Call(caller, "application_controller", "start", descriptor);
            if (start is not TupleTerm { Items: [Atom { Name: "ok" }, Pid pid] })
                throw new InvalidDataException("Controller did not start");
            OsContract.Require((await service.Modules.Call(caller, "ets", "info", A("ac_tab"), A("owner"))).Equals(pid));
            OsContract.Require(await service.Modules.Call(caller, "kernel", "init", A("safe"))
                is TupleTerm { Items: [Atom { Name: "ok" }, TupleTerm { Items: [MapTerm, Nil] }] });
            OsContract.Require((await service.Modules.Call(caller, "gen_server", "stop", pid)).Equals(A("ok")));
            OsContract.Require(!service.IsAlive(pid));
        });
    }
}
