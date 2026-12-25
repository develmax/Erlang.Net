from pathlib import Path
import subprocess as sp
import sys
if len(sys.argv) != 4:
    raise SystemExit("Usage: minimum.py ESCRIPT RELEASE_DIR DOTNET")
p=Path("artifacts/proc-lib-minimum").resolve()
p.mkdir(exist_ok=True,parents=True)
base=Path("docs/validation/part-2717")
(p/"ReportProbe.cs").write_text((base/"ReportProbe.cs").read_text().replace("var results =",'''var configure = runtime.Spawn(async c => {
    await runtime.Modules.Call(c, "erlang", "system_flag", Term.A("min_heap_size"), Term.I(500));
    return Term.A("normal");
});
if (!(await configure.Completion).Equals(Term.A("normal"))) throw new InvalidOperationException("configuration failed");
var results ='''))
(p/"reports.escript").write_text((base/"reports.escript").read_text().replace("Parent = self(),","erlang:system_flag(min_heap_size, 500), Parent = self(),"))
sp.run([sys.argv[1],p/"reports.escript","tests/Erlang.Tests/Resources/ProcLibLifecycle/crash.etf",p/"otp-reports.etf"],check=True,stdout=open(p/"otp.log","w"))
(p/"replay.py").write_text((base/"replay.py").read_text().replace("artifacts/proc-lib-report-replay","artifacts/proc-lib-minimum/result"))
sp.run([sys.executable,p/"replay.py",sys.argv[2],sys.argv[3]],check=True)
sp.run([sys.executable,Path(__file__).with_name("check.py"),p/"result/fields.json","610"],check=True)
