param([Parameter(Mandatory)][int]$ProcessId, [Parameter(Mandatory)][string]$Sample)
$ErrorActionPreference = 'Stop'
$Sample = (Resolve-Path $Sample).Path
$file = Join-Path $Sample 'src/demo.erl'
$header = Join-Path $Sample 'include/steps.hrl'
$procId = $ProcessId
$proc = Get-CimInstance Win32_Process -Filter "ProcessId=$procId"
if ($proc.Name -ne 'devenv.exe' -or $proc.CommandLine -notmatch '/RootSuffix ErlangNet2662\s' -or !$proc.CommandLine.Contains('demo.erl')) {
    throw 'Start the dedicated ErlangNet2662 experimental instance with the compiler debug sample.'
}
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
public static class VisualStudioTestInstance {
[DllImport("ole32.dll")] public static extern int GetRunningObjectTable(int reserved,out IRunningObjectTable rot);
[DllImport("ole32.dll")] public static extern int CreateBindCtx(int reserved,out IBindCtx ctx);
public static object Find(int id){
IRunningObjectTable rot;GetRunningObjectTable(0,out rot);
IBindCtx ctx;CreateBindCtx(0,out ctx);
IEnumMoniker en;rot.EnumRunning(out en);
IMoniker[] m=new IMoniker[1];
while(en.Next(1,m,IntPtr.Zero)==0){
string name;
try{m[0].GetDisplayName(ctx,null,out name);}catch{continue;}
if(name.Contains("VisualStudio.DTE") && name.EndsWith(":"+id)){
object obj;rot.GetObject(m[0],out obj);return obj;
}
}
return null;
}
}
'@
$dte=[VisualStudioTestInstance]::Find($procId);if(!$dte){throw "test DTE not ready"};
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$ae = [System.Windows.Automation.AutomationElement]
$scope = [System.Windows.Automation.TreeScope]
$cond = [System.Windows.Automation.PropertyCondition]
function Wait-Editor([scriptblock]$Check, [string]$Expected) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 90) {
        try {
            if (& $Check) { return }
        } catch [System.Runtime.InteropServices.COMException] {
            # The IDE can temporarily reject automation during a mode change.
        }
        Start-Sleep -Milliseconds 200
    }
    throw "Timed out waiting for $Expected"
}
if ($dte.Debugger.CurrentMode -ne 1 -or $dte.Debugger.Breakpoints.Count -ne 0 -or
    $dte.ActiveDocument.FullName -ne $file -or !$dte.ActiveDocument.Saved) {
    throw 'Expected a saved active demo.erl with no existing breakpoints or debug sessions.'
}
$dte.Debugger.Breakpoints.Add('', $file, 6) | Out-Null
try {
    foreach ($backend in 'CLR','BEAM') {
        $dte.Documents.Item($file).Activate()
        $window = $ae::RootElement.FindAll($scope::Children, $cond::new($ae::ProcessIdProperty, $procId)) |
            Where-Object { $_.Current.Name -like '*demo.erl*Visual Studio*' } | Select-Object -First 1
        $button = $window.FindFirst($scope::Descendants, $cond::new($ae::NameProperty, "Debug $backend"))
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-Editor { $dte.Debugger.CurrentMode -eq 2 -and $dte.ActiveDocument.Selection.ActivePoint.Line -eq 6 } 'entry breakpoint'
        Wait-Editor { $dte.Debugger.CurrentStackFrame.FunctionName -eq "demo:main/1 [$backend]" -and
            $dte.Debugger.GetExpression('Args').Value -eq '[]' } 'entry frame and variables'
        Write-Output "PASS Visual Studio 2026 $backend toolbar, breakpoint in demo.erl line 6 and Args=[]"
        $dte.Debugger.StepInto($false)
        Wait-Editor { $dte.ActiveDocument.FullName -eq $header -and $dte.ActiveDocument.Selection.ActivePoint.Line -eq 9 } 'included source'
        Wait-Editor { $dte.Debugger.CurrentStackFrame.FunctionName -eq "demo:loop/2 [$backend]" -and
            $dte.Debugger.GetExpression('N').Value -eq '20000' } 'loop frame and variables'
        Write-Output "PASS Visual Studio 2026 $backend step into steps.hrl line 9 and N=20000"
        $dte.Debugger.Go($false)
        Wait-Editor { $dte.Debugger.CurrentMode -eq 1 } 'session exit'
        Write-Output "PASS Visual Studio 2026 $backend continue and return to design mode"
    }
} finally {
    if ($dte.Debugger.Breakpoints.Count -eq 1) {
        $bp = $dte.Debugger.Breakpoints.Item(1)
        if ($bp.File -eq $file -and $bp.FileLine -eq 6) { $bp.Delete() }
    }
}
