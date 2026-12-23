using System.Diagnostics;
using System.Text.Json;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Adapter;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Logging;

namespace Erlang.TestAdapter;

[FileExtension(".dll")]
[DefaultExecutorUri(Executor)]
[ExtensionUri(Executor)]
public sealed class ErlangAdapter : ITestDiscoverer, ITestExecutor
{
    private const string Executor = "executor://erlang.net/eunit/v1";
    private readonly CancellationTokenSource cancellation = new();

    internal sealed record Entry(
        string Module,
        string Function,
        string Backend,
        string File,
        int Line
    )
    {
        internal string Id => $"{Module}.{Function}.{Backend}";

        internal TestCase Case(string source)
        {
            var test = new TestCase(Id, new Uri(Executor), source) { CodeFilePath = File, LineNumber = Line };
            test.Traits.Add("Backend", Backend);

            return test;
        }
    }

    internal sealed record Catalog(
        Entry[] Cases,
        bool Compare,
        int Timeout,
        string Root,
        string Include,
        string[] Sources,
        string[] References
    )
    {
        internal IEnumerable<Entry> Entries()
        {
            foreach (var group in Cases.GroupBy(test => (test.Module, test.Function)))
            {
                if (Compare)
                    yield return group.First() with { Backend = "Otp" };
                foreach (var test in group)
                    yield return test;
            }
        }
    }

    private static Catalog? Read(string source)
    {
        string path = source + ".erltests.json";

        return File.Exists(path) ? JsonSerializer.Deserialize<Catalog>(File.ReadAllBytes(path)) : null;
    }

    public void DiscoverTests(
        IEnumerable<string> sources,
        IDiscoveryContext discoveryContext,
        IMessageLogger logger,
        ITestCaseDiscoverySink sink
    )
    {
        foreach (string source in sources)
            if (Read(source) is { } catalog)
                foreach (var entry in catalog.Entries())
                    sink.SendTestCase(entry.Case(source));
    }

    public void RunTests(IEnumerable<string>? sources, IRunContext? context, IFrameworkHandle? handle)
    {
        var filter = context!.GetTestCaseFilter(["FullyQualifiedName", "Name", "Backend"], _ => null);
        foreach (var source in sources!)
            Run(
                source,
                (test, entry) => filter == null || filter.MatchTestCase(
                    test,
                    name => name.ToLowerInvariant() switch
            {
                "fullyqualifiedname" => test.FullyQualifiedName,
                "name" => test.DisplayName,
                "backend" => entry.Backend,
                _ => null
            }
                ),
                handle!
            );
    }

    public void RunTests(IEnumerable<TestCase>? tests, IRunContext? context, IFrameworkHandle? handle)
    {
        foreach (var source in tests!.GroupBy(t => t.Source))
        {
            var selected = source.Select(t => t.FullyQualifiedName).ToHashSet(StringComparer.Ordinal);
            Run(source.Key, (test, _) => selected.Contains(test.FullyQualifiedName), handle!);
        }
    }

    public void Cancel() => cancellation.Cancel();

    private void Run(string source, Func<TestCase, Entry, bool> selected, IFrameworkHandle handle)
    {
        if (Read(source) is not { } catalog)
            return;
        using var session = new TestSession(source, catalog, cancellation.Token);
        foreach (var entry in catalog.Entries())
        {
            var test = entry.Case(source);
            if (cancellation.IsCancellationRequested)
                break;
            if (!selected(test, entry))
                continue;
            handle.RecordStart(test);
            var result = new TestResult(test) { StartTime = DateTimeOffset.UtcNow };
            var time = Stopwatch.StartNew();
            try
            {
                string output = session.Execute(entry);
                result.Messages.Add(new TestResultMessage(TestResultMessage.StandardOutCategory, output));
                result.Outcome = TestOutcome.Passed;
            }
            catch (Exception error)
            {
                result.ErrorMessage = error.Message;
                result.ErrorStackTrace = $"at {entry.Module}:{entry.Function}/0 in {entry.File}:line {entry.Line}";
                result.Outcome = cancellation.IsCancellationRequested ? TestOutcome.Skipped : TestOutcome.Failed;
            }
            result.Duration = time.Elapsed;
            result.EndTime = DateTimeOffset.UtcNow;
            handle.RecordResult(result);
            handle.RecordEnd(test, result.Outcome);
        }
    }
}
