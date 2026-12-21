using System.Runtime.InteropServices;
using System.Text.Json;
using Erlang;

var cases = new List<object>();
bool passed = true;
try
{
    if (args.Length != 2 || !OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        throw new PlatformNotSupportedException(PollHarnessNames.Contract);
    string[] selected = args[0] == PollHarnessNames.All ? PollHarnessNames.Cases : [args[0]];
    foreach (string name in selected)
    {
        try
        {
            object result = await PollHarnessCases.Run(name);
            cases.Add(new { Name = name, Passed = true, Result = result });
        }
        catch (Exception error)
        {
            passed = false;
            cases.Add(new
            {
                Name = name,
                Passed = false,
                ErrorType = error.GetType().FullName,
                Error = error.ToString(),
                CleanupSucceeded = error.Data[PollHarnessNames.CleanupSucceeded],
                PhysicalLifetimeEnded = error.Data[PollHarnessNames.PhysicalEnded],
                ActualThreadJoined = error.Data[PollHarnessNames.ThreadJoined],
                LostWakePendingBeforeCleanup = error.Data[PollHarnessNames.LostWakePending]
            });
        }
    }
}
catch (Exception error)
{
    passed = false;
    cases.Add(new { Name = "setup", Passed = false, Error = error.ToString() });
}
var report = new
{
    Passed = passed,
    Cases = cases,
    Host = RuntimeInformation.OSDescription,
    Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    Runtime = Environment.Version.ToString(),
    Scope = "Genuine Linux x64 component poll engine only; actual pipes/kernel thread/syscalls/MSACC. No port/VM integration, OTP equality, active external FD reuse or blocking data-transfer cancellation claim."
};
string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine(json);
if (args.Length == 2) File.WriteAllText(args[1], json);
Environment.ExitCode = passed ? 0 : 1;
