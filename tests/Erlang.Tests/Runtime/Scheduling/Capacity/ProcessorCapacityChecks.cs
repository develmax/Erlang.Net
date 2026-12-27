using static Erlang.Tests.ProcessorCapacityTestNames;
using Cpu = Erlang.ProcessorCapacityNames;
using Proc = Erlang.LinuxProcessorInfoNames;

namespace Erlang.Tests;

internal static class ProcessorCapacityChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Read, Queries);
        test(Windows, GroupMasks);
        test(Linux, CpuSets);
        test(Groups, Quotas);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Failure);
    }

    private static async Task Queries()
    {
        await using var runtime = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var expected = ProcessorCapacity.Detect();

            async Task Check()
            {
                foreach (string selector in new[] { Cpu.Configured, Cpu.Online, Cpu.Available, Cpu.Quota })
                {
                    var result = await runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        CpuTopologyStateNames.SystemInfo,
                        Term.A(selector)
                    );
                    Require(result.Equals(expected.Read(selector)));
                }
            }

            await Check();
            var previous = await runtime.ChangeSchedulersOnline(context, Term.I(1));
            await Check();
            await runtime.ChangeSchedulersOnline(context, previous);
            await Check();

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static Task GroupMasks()
    {
        Require(ProcessorCapacity.FromWindowsMasks(64, ulong.MaxValue, 0x100000005) == new ProcessorCapacity(
            64,
            32,
            2,
            0
        ));
        Require(ProcessorCapacity.FromWindowsMasks(8, 0xff, 0) == new ProcessorCapacity(
            8,
            8,
            8,
            0
        ));
        Require(ProcessorCapacity.FromWindowsMasks(4, 0xff, 0xff) == new ProcessorCapacity(
            4,
            4,
            4,
            0
        ));
        Require(ProcessorCapacity.FromWindowsMasks(16, 0x100000000, 0).Read(Cpu.Available).Equals(Term.A(Cpu.Unknown)));

        return Task.CompletedTask;
    }

    private static Dictionary<string, string> Machine() => new(StringComparer.Ordinal)
    {
        [Proc.Present] = "0-127\n",
        [Proc.Online] = "0-7,64-67\n",
        [Proc.Status] = Allowed
    };

    private static ProcessorCapacity Inspect(Dictionary<string, string> files) => LinuxProcessorInfo.Read(key => files.GetValueOrDefault(key));

    private static Task CpuSets()
    {
        var files = Machine();
        Require(Inspect(files) == new ProcessorCapacity(
            128,
            12,
            7,
            0
        ));
        files.Remove(Proc.Present);
        files[Proc.Possible] = "0-255";
        Require(Inspect(files) == new ProcessorCapacity(
            256,
            12,
            7,
            0
        ));
        files.Remove(Proc.Status);
        Require(Inspect(files) == new ProcessorCapacity(
            256,
            12,
            12,
            0
        ));
        foreach (string invalid in new[] { "", "3-1", "1-4,4-8", "1-2147483648", "0-2147483647", "0,xx,2" })
        {
            files[Proc.Online] = invalid;
            Require(Inspect(files) == new ProcessorCapacity(
                256,
                0,
                0,
                0
            ));
        }
        files.Clear();
        foreach (string key in new[] { Cpu.Configured, Cpu.Online, Cpu.Available, Cpu.Quota })
            Require(Inspect(files).Read(key).Equals(Term.A(Cpu.Unknown)));

        return Task.CompletedTask;
    }

    private static Task Quotas()
    {
        var files = Machine();
        files[Proc.Groups] = V2;
        files[Proc.Mounts] = UnifiedMount;
        files[Controller] = "cpuset cpu io memory\n";
        foreach (var (maximum, expected) in new[]
        {
            ("50000 100000", 1),
            ("250000 100000", 2),
            ("3000000 100000", 12),
            ("max 100000", 12),
            ("-1 100000", 12),
            ("1 0", 12),
            ("max", 0),
            ("invalid 100000", 0)
        })
        {
            files[Maximum] = maximum;
            Require(Inspect(files).Quota == expected);
        }
        files[Maximum] = "100000 100000";
        files[Controller] = "cpuacct cpuset";
        Require(Inspect(files).Quota == 0);
        files[Controller] = "cpu";
        files[Proc.Groups] = V2 + V1;
        files[Proc.Mounts] = UnifiedMount + Mount;
        files[Quota] = "350000";
        files[Period] = "100000";
        Require(Inspect(files) == new ProcessorCapacity(
            128,
            12,
            7,
            3
        ));
        files[Proc.Mounts] = NestedMount;
        files[NestedQuota] = "10000";
        files[NestedPeriod] = "100000";
        Require(Inspect(files).Quota == 1);
        files[Proc.Mounts] = UnifiedMount;
        files[Proc.Groups] = "0::/../../container";
        var refused = LinuxProcessorInfo.Read(path =>
        {
            Require(!path.Contains("..", StringComparison.Ordinal));

            return files.GetValueOrDefault(path);
        });
        Require(refused.Quota == 0);

        return Task.CompletedTask;
    }
}
