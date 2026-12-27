using System.Globalization;
using static Erlang.Tests.CalendarBackendNames;
using static Erlang.Tests.LibrarySelectionHostData;

namespace Erlang.Tests;

internal static class CalendarBackendChecks
{
    private static Task<ProcessRuntime> Start(bool managed, bool observer)
    {
        var choices = Dependencies.Select(RuntimeModuleSelection.Managed).ToList();
        choices.Add(managed
            ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, Read(Image, ImageHash), Dependencies));
        if (observer)
            choices.Add(RuntimeModuleSelection.Beam(Probe, Read(ProbeImage, ProbeHash), [Module, ErlangModuleNames.Module]));

        return ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(choices));
    }

    internal static async Task ClockRules()
    {
        await using var runtime = await Start(true, false);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task<Term[]> ConvertDate(int year, int month, int day)
            {
                Term input = Term.Tuple(
                    Term.Tuple(Term.I(year), Term.I(month), Term.I(day)),
                    Term.Tuple(Term.I(0), Term.I(0), Term.I(0))
                );

                ValueTask<Term> Call(string function, params Term[] values)
                    => runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        function,
                        values
                    );
                const string inverse = ErlangCalendarNames.LocalToUniversal;
                Term local = await Call(ErlangCalendarNames.UniversalToLocal, input);
                Term utc = await Call(inverse, input);
                Term auto = await Call(inverse, input, Term.A(ErlangCalendarNames.AutomaticDst));
                Term standard = await Call(inverse, input, Term.A(ErlangBooleanAtoms.False));
                Term daylight = await Call(inverse, input, Term.A(ErlangBooleanAtoms.True));
                Require(utc.Equals(auto));

                return [local, utc, auto, standard, daylight];
            }

            foreach (var (first, second) in EquivalentYears)
            {
                foreach (var (month, day) in Samples)
                {
                    var earlier = await ConvertDate(first, month, day);
                    var later = await ConvertDate(second, month, day);
                    // Only Windows applies a single active rule to every
                    // year. Equal weekdays and leap status fix transition
                    // dates. The samples cannot cross a year boundary.
                    if (!OperatingSystem.IsWindows()) continue;
                    for (int i = 0; i < earlier.Length; i++)
                    {
                        var time = (TupleTerm)earlier[i];
                        var date = (TupleTerm)time.Items[0];
                        Require(date.Items[0].Equals(Term.I(first)));
                        var shifted = Term.Tuple(Term.I(second), date.Items[1], date.Items[2]);
                        Require(Term.Tuple(shifted, time.Items[1]).Equals(later[i]));
                    }
                }
            }

            return Nil.Value;
        });
    }

    internal static async Task Refusals()
    {
        await using var runtime = new ProcessRuntime();
        Require(!runtime.Modules.Exports.Any(entry => entry.Module == Module));
        foreach (var dependency in Dependencies)
        {
            bool rejected = false;
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, Dependencies.Where(name => name != dependency));
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Require(rejected);
        }
        bool missing = false;
        try
        {
            _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module, Dependencies)]);
        }
        catch (ArgumentException)
        {
            missing = true;
        }
        Require(missing && !runtime.Modules.Exports.Any(entry => entry.Module == Module));
    }

    internal static async Task ManagedOnly()
    {
        await using var runtime = await Start(true, false);
        Require(runtime.LibrarySelection.Modules.Count == Dependencies.Length + 1);
        foreach (var choice in runtime.LibrarySelection.Modules)
            Require(choice.Backend == RuntimeModuleBackend.Managed && choice.InputSha256 is null && choice.RegistryImports.Count == 0);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var options = Term.List(
                Term.Tuple(Term.A(TimeUnit), Term.A(ErlangClockNames.Millisecond)),
                Term.Tuple(Term.A(Offset), Term.String(Utc))
            );
            var epoch = await runtime.Modules.Call(
                context,
                Module,
                Parse,
                Term.String(BeforeEpoch),
                options
            );
            Require(epoch.Equals(Term.I(-1)));
            Term back = await runtime.Modules.Call(
                context,
                Module,
                Format,
                epoch,
                options
            );
            Require(back.Equals(Term.String(BeforeEpoch)));

            return true;
        });
    }

    internal static async Task Paired(bool managed)
    {
        await using var runtime = await Start(managed, true);
        var receipt = runtime.LibrarySelection.Modules.Single(entry => entry.Module == Module);
        Require(receipt.Backend == (managed ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam));
        Require(receipt.InputSha256 == (managed ? null : ImageHash));
        Require(receipt.NativePrimitives.Count == 0 && receipt.RegistryImports.Count == 0);
        Require(receipt.Dependencies.Select(entry => entry.Module).ToHashSet().SetEquals(Dependencies));
        Require(receipt.Dependencies.All(entry => entry.Backend == RuntimeModuleBackend.Managed));
        if (managed)
            Require(receipt.ManagedAssemblies.Any(entry => entry.AssemblyName.StartsWith(RuntimeManagedLibraryNames.StdlibAssembly, StringComparison.Ordinal)));
        var exports = receipt.Exports.Where(entry => entry.Name != ModuleInfo).ToArray();
        Require(exports.Length == Exports);
        foreach (var export in exports)
        {
            object? owner = runtime.Modules.SourceOwner(Module, export.Name, export.Arity);
            Require(managed ? owner is null : owner is PreparedBeamImage);
        }

        var bytes = Read(Rows, RowsHash);
        var rows = Cons.Items(ExternalTermFormat.Decode(bytes)).Cast<TupleTerm>().ToArray();
        Require(rows.Length == RowCount);
        Require(rows.Count(row => row.Items[2] is TupleTerm { Items.Count: 3 }) == ErrorCount);
        var covered = rows.Select(row => (((Atom)row.Items[0]).Name, Cons.Items(row.Items[1]).Count())).ToHashSet();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var function in new[] { Local, Universal, Week })
        {
            await actor.InvokeAsync(context => Clock(context, function));
            covered.Add((function, 0));
        }
        Require(covered.SetEquals(exports.Select(entry => (entry.Name, entry.Arity))));

        var observed = new List<Term>();
        foreach (var batch in rows.Chunk(Batch))
        {
            await actor.InvokeAsync(async context =>
            {
                foreach (TupleTerm row in batch)
                {
                    Term sent = await runtime.Modules.Call(
                        context,
                        Probe,
                        Worker,
                        context.Self,
                        row.Items[0],
                        row.Items[1]
                    );
                    Term? delivered = await context.ReceiveAsync(static item => item, RuntimeNodeFoundationHostActorParameters.Deadline);
                    Require(sent.Equals(delivered) && sent.Equals(row.Items[2]));
                    observed.Add(Term.Tuple(row.Items[0], row.Items[1], ExternalTermFormat.Decode(ExternalTermFormat.Encode(sent))));
                }

                return true;
            });
        }

        Require(ExternalTermFormat.Encode(Cons.From(observed)).AsSpan().SequenceEqual(bytes));
    }

    private static async Task<bool> Clock(ProcessContext context, string function)
    {
        async ValueTask<Term> Reference()
        {
            var now = (TupleTerm)await context.Runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                function == Universal ? ErlangCalendarNames.Universal : ErlangCalendarNames.Local
            );
            if (function != Week)
                return now;
            var date = ((TupleTerm)now.Items[0]).Items;
            var day = new DateTime(
                (int)((Integer)date[0]).Value,
                (int)((Integer)date[1]).Value,
                (int)((Integer)date[2]).Value
            );

            return Term.Tuple(Term.I(ISOWeek.GetYear(day)), Term.I(ISOWeek.GetWeekOfYear(day)));
        }

        Term first = await Reference();
        Term current = await context.Runtime.Modules.Call(context, Module, function);
        Term last = await Reference();
        Require(first.CompareTo(current) <= 0 && current.CompareTo(last) <= 0);

        return true;
    }
}
