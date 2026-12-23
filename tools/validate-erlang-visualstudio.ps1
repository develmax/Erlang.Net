param([Parameter(Mandatory)][int]$ProcessId, [Parameter(Mandatory)][string]$Sample, [switch]$InlineValues, [switch]$IntelliSense, [switch]$Semantics, [string]$PackageProject, [string]$PolymorphicProject)
$ErrorActionPreference = 'Stop'
$Sample = (Resolve-Path $Sample).Path
$file = Join-Path $Sample 'src/demo.erl'
$header = Join-Path $Sample 'include/steps.hrl'
$procId = $ProcessId
$proc = Get-CimInstance Win32_Process -Filter "ProcessId=$procId"
if ($proc.Name -ne 'devenv.exe' -or $proc.CommandLine -notmatch '/RootSuffix ErlangNetValidation\s' -or !$proc.CommandLine.Contains('demo.erl')) {
    throw 'Start the dedicated ErlangNetValidation experimental instance with the compiler debug sample.'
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
        } catch {
            # Selection, CurrentStackFrame and debugger expressions are transient during a step.
            if ($_.FullyQualifiedErrorId -notlike 'InvokeMethodOnNull*') { throw }
        }
        Start-Sleep -Milliseconds 200
    }
    throw "Timed out waiting for $Expected"
}
function Test-FrameLocal([string]$Function, [string]$Name, [string]$Value) {
    $frame = $dte.Debugger.CurrentStackFrame
    if (!$frame -or $frame.FunctionName -ne $Function) { return $false }
    $locals = $frame.Locals
    for ($i = 1; $i -le $locals.Count; $i++) {
        $local = $locals.Item($i)
        if ($local.Name -eq $Name) { return $local.Value -eq $Value }
    }
    return $false
}
function Test-DebugRow([string]$Pane, [string]$Name) {
    foreach ($window in $ae::RootElement.FindAll($scope::Children,$cond::new($ae::ProcessIdProperty,$procId))) {
        foreach ($view in $window.FindAll($scope::Descendants,$cond::new($ae::NameProperty,$Pane))) {
            if ($view.Current.ClassName -ne 'ViewPresenter') { continue }
            foreach ($item in $view.FindAll($scope::Descendants,$cond::new($ae::NameProperty,$Name))) {
                if ($item.Current.ClassName -eq 'TreeGridItem') { return $true }
            }
        }
    }
    return $false
}
function Test-EditorPopup([string]$Pattern) {
    foreach ($window in $ae::RootElement.FindAll($scope::Children, $cond::new($ae::ProcessIdProperty, $procId))) {
        foreach ($element in $window.FindAll($scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
            if ($element.Current.Name -match $Pattern -or ($element.Current.HelpText -like 'Erlang inline:*' -and $element.Current.HelpText.Substring(15) -match $Pattern)) { return $true }
        }
    }
    return $false
}
if ($dte.Debugger.CurrentMode -ne 1 -or $dte.Debugger.Breakpoints.Count -ne 0 -or
    $dte.ActiveDocument.FullName -ne $file -or !$dte.ActiveDocument.Saved) {
    throw 'Expected a saved active demo.erl with no existing breakpoints or debug sessions.'
}
$dte.Debugger.Breakpoints.Add('', $file, 6) | Out-Null
try {
    foreach ($backend in 'CLR','BEAM') {
        Wait-Editor {
            $dte.Documents.Item($file).Activate()
            return $dte.ActiveDocument.FullName -eq $file
        } 'source activation after debug mode change'
        $window = $ae::RootElement.FindAll($scope::Children, $cond::new($ae::ProcessIdProperty, $procId)) |
            Where-Object { $_.Current.Name -like '*demo.erl*Visual Studio*' } | Select-Object -First 1
        $button = $window.FindAll($scope::Descendants, $cond::new($ae::NameProperty, "Debug $backend")) |
            Where-Object { $_.Current.ClassName -eq 'Button' } | Select-Object -First 1
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-Editor { $dte.Debugger.CurrentMode -eq 2 -and $dte.ActiveDocument.Selection.ActivePoint.Line -eq 6 } 'entry breakpoint'
        Wait-Editor { Test-FrameLocal "demo:main/1 [$backend]" 'Args' '[]' } 'entry frame and variables'
        Write-Output "PASS Visual Studio 2026 $backend toolbar, breakpoint in demo.erl line 6 and Args=[]"
        if ($InlineValues) {
            Wait-Editor { Test-EditorPopup '^Args = \[\]$' } 'inline Args'
        } elseif (Test-EditorPopup '^Args = \[\]$') { throw 'Unexpected inline values' }
        $button = $window.FindAll($scope::Descendants, $cond::new($ae::NameProperty, 'Processes')) |
            Where-Object { $_.Current.ClassName -eq 'Button' } | Select-Object -First 1
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-Editor {
            foreach ($node in $window.FindAll($scope::Descendants, $cond::new($ae::ClassNameProperty, 'TreeViewItem'))) {
                if ($node.Current.Name -like '*paused*queue*demo:main/1*') {
                    $node.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
                    return $true
                }
            }
            return $false
        } 'Erlang Processes paused frame'
        Wait-Editor {
            foreach ($node in $window.FindAll($scope::Descendants, $cond::new($ae::ClassNameProperty, 'TreeViewItem'))) {
                if ($node.Current.Name -like 'Mailbox*') {
                    $node.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
                    return $true
                }
            }
            return $false
        } 'process mailbox'
        Wait-Editor {
            $null -ne $window.FindFirst($scope::Descendants, $cond::new($ae::NameProperty, 'Empty'))
        } 'empty queue'
        Write-Output "PASS Visual Studio $backend Erlang Processes paused main and mailbox"
        $button = $window.FindAll($scope::Descendants, $cond::new($ae::NameProperty, 'Observer')) |
            Where-Object { $_.Current.ClassName -eq 'Button' } | Select-Object -First 1
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-Editor {
            foreach ($label in 'Managed heap','Busy schedulers','Mailbox messages','ETS objects') {
                if (!$window.FindFirst($scope::Descendants, $cond::new($ae::NameProperty, $label))) { return $false }
            }
            return $true
        } 'observer charts'
        Write-Output "PASS Visual Studio $backend Observer memory, schedulers, queues and ETS"
        $dte.ExecuteCommand('Debug.Autos')
        Wait-Editor { Test-DebugRow 'Autos' 'Args' } 'Autos Args'
        Write-Output "PASS Visual Studio $backend Autos Args (inline=$InlineValues)"
        $dte.Debugger.StepInto($false)
        Wait-Editor { $dte.ActiveDocument.FullName -eq $header -and $dte.ActiveDocument.Selection.ActivePoint.Line -eq 9 } 'included source'
        Wait-Editor { Test-FrameLocal "demo:loop/2 [$backend]" 'N' '20000' } 'loop frame and variables'
        Write-Output "PASS Visual Studio 2026 $backend step into steps.hrl line 9 and N=20000"
        if ($InlineValues) { Wait-Editor { Test-EditorPopup 'N = 20000' } 'inline header N' }
        Wait-Editor { Test-DebugRow 'Autos' 'N' } 'Autos N'
        $dte.ExecuteCommand('Debug.Locals')
        Wait-Editor { Test-DebugRow 'Locals' 'Acc' } 'Locals Acc'
        $dte.ActiveDocument.Activate()
        $dte.ActiveDocument.Selection.MoveToLineAndOffset(8,6)
        $dte.ActiveDocument.Selection.MoveToLineAndOffset(8,7,$true)
        Wait-Editor { $dte.Commands.Item('Debug.AddWatch').IsAvailable } 'Add Watch command'
        $dte.ExecuteCommand('Debug.AddWatch')
        Wait-Editor { Test-DebugRow 'Watch 1' 'N' } 'Watch 1 N'
        Write-Output "PASS Visual Studio $backend Autos N, Locals Acc and Watch 1 N"
        $dte.Debugger.Go($false)
        Wait-Editor { $dte.Debugger.CurrentMode -eq 1 } 'session exit'
        Write-Output "PASS Visual Studio 2026 $backend continue and return to design mode"
    }
} finally {
    # VS rebinds pending breakpoints as the session leaves run mode.
    Start-Sleep -Seconds 2
    Wait-Editor {
        if ($dte.Debugger.Breakpoints.Count -eq 0) { return $true }
        $bp = $dte.Debugger.Breakpoints.Item(1)
        if ($bp -and $bp.File -eq $file -and $bp.FileLine -eq 6) { $bp.Delete() | Out-Null }
        return $false
    } 'test breakpoint cleanup'
}

if ($IntelliSense) {
    # Use the separate language fixture after debugging. The debug project is unchanged.
    $source = (Resolve-Path "$Sample/insight.erl").Path
    if ((Get-Content $source)[2] -ne 'run(X) -> lists:map(fun(A) -> A end, X).') {
        throw 'Use the editor fixture documented in ERLANG_SDK.md'
    }
    $dte.ItemOperations.OpenFile($source) | Out-Null
    Wait-Editor {
        if ($dte.ActiveDocument.FullName -ne $source -or !$dte.ActiveDocument.Selection) { return $false }
        $dte.ActiveDocument.Selection.MoveToLineAndOffset(3, 38)
        $dte.ExecuteCommand('Edit.ParameterInfo')
        return $true
    } 'language fixture selection'
    Wait-Editor { Test-EditorPopup 'OTP-29\.2\.1 .*lists:map/2' } 'OTP documentation'
    Write-Output 'PASS Visual Studio 2026 OTP signature help and documentation'
    $dte.ActiveDocument.Selection.MoveToLineAndOffset(3, 17)
    try {
        $dte.ExecuteCommand('Edit.ListMembers')
    } catch [System.Runtime.InteropServices.COMException] {
        # When completion is already visible the command can return E_FAIL.
        if ($_.Exception.HResult -ne -2147467259) { throw }
    }
    Wait-Editor { Test-EditorPopup '^mapfoldl/3' } 'module completion'
    Write-Output 'PASS Visual Studio 2026 lists module completion'
}

if ($Semantics) {
    if (!$IntelliSense) { throw 'Use -Semantics together with -IntelliSense.' }
    $fixture = Join-Path $Sample 'semantic.erl'
    if (Test-Path $fixture) { throw 'Run in a fresh disposable sample directory.' }
    @('-module(inferred).', '-export([value/0]).', 'value() -> bad.') | Set-Content (Join-Path $Sample 'inferred.erl')
    @('-module(semantic).', '-behaviour(gen_server).', '-export([run/0]).',
      '-spec run() -> integer().', 'run() -> inferred:value().') | Set-Content $fixture
    $dte.ItemOperations.OpenFile($fixture) | Out-Null
    Wait-Editor { $dte.ActiveDocument.FullName -eq $fixture } 'semantic fixture'
    $doc = $dte.ActiveDocument
    $dte.ExecuteCommand('View.ErrorList')
    Wait-Editor { (Test-EditorPopup 'gen_server callback handle_cast/2 is missing') -and
        (Test-EditorPopup 'run/0 returns bad, expected integer') } 'callback and type warnings'
    Write-Output 'PASS Visual Studio Error List callback and inferred remote return warnings'
    Wait-Editor {
        if (Test-EditorPopup 'Implement gen_server callbacks') { return $true }
        $active = $dte.Documents.Item($fixture)
        if (!$active) { return $false }
        $active.Activate()
        if (!$active.Selection) { return $false }
        $active.Selection.MoveToLineAndOffset(2, 3)
        $dte.ExecuteCommand('View.QuickActions')
        return $false
    } 'callback action'
    $doc = $dte.Documents.Item($fixture)
    Wait-Editor {
        foreach ($window in $ae::RootElement.FindAll($scope::Children, $cond::new($ae::ProcessIdProperty, $procId))) {
            foreach ($item in $window.FindAll($scope::Descendants, $cond::new($ae::ClassNameProperty, 'LightBulbMenuItem'))) {
                if ($item.Current.Name -notlike 'Implement gen_server callbacks*') { continue }
                $invoke = $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                if (!$invoke) { continue }
                $invoke.Invoke()
                return $true
            }
        }
        return $false
    } 'callback action ready'
    Wait-Editor { $doc.Saved -eq $false -and !(Test-EditorPopup 'gen_server callback handle_cast/2 is missing') } 'callback edit'
    if (!(Test-EditorPopup 'run/0 returns bad, expected integer')) { throw 'Type warning must remain' }
    Write-Output 'PASS Visual Studio applied callback action and preserved independent type warning'
    $doc.Selection.MoveToLineAndOffset(6, 10)
    $doc.Selection.MoveToLineAndOffset(6, 26, $true)
    if ($doc.FullName -ne $fixture -or $doc.Selection.Text -ne 'inferred:value()') { throw 'Unexpected editor state' }
    $doc.Selection.Text = '42'
    $doc.Save() | Out-Null
    Wait-Editor { !(Test-EditorPopup 'run/0 returns bad, expected integer') } 'type recovery'
    Write-Output 'PASS Visual Studio type diagnostic cleared after correction'
    if ($PackageProject) {
        $consumer = (Resolve-Path "$PackageProject/src/client.erl").Path
        Wait-Editor {
            if ($dte.ActiveDocument.FullName -ne $consumer) {
                $dte.ItemOperations.OpenFile($consumer) | Out-Null
                return $false
            }
            $dte.ExecuteCommand('View.ErrorList')
            return $true
        } 'NuGet consumer'
        Wait-Editor { (Test-EditorPopup 'No clause of numeric:accept/1') -and
            (Test-EditorPopup 'Arguments do not match any spec for numeric:typed/1') } 'package warnings'
        Write-Output 'PASS Visual Studio source-free NuGet argument and inferred call diagnostics'
    }
    if ($PolymorphicProject) {
        $consumer = (Resolve-Path "$PolymorphicProject/src/poly_client.erl").Path
        Wait-Editor {
            if ($dte.ActiveDocument.FullName -ne $consumer) {
                $dte.ItemOperations.OpenFile($consumer) | Out-Null
                return $false
            }
            $dte.ExecuteCommand('View.ErrorList')
            return $true
        } 'polymorphic consumer'
        Wait-Editor { Test-EditorPopup 'No clause of poly:add/1 accepts' } 'polymorphic return type'
        Write-Output 'PASS Visual Studio polymorphic type propagation through NuGet'
    }
}
