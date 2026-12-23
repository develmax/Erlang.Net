param([Parameter(Mandatory)][string]$Feed, [Parameter(Mandatory)][string]$Work, [int]$Workers=1000)
$ErrorActionPreference = 'Stop'
$feedPath = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
if (Test-Path $Work) { throw 'Use a fresh work directory' }
New-Item -ItemType Directory "$Work/src" | Out-Null
$old = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$PWD/packages"
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    "<configuration><packageSources><clear/><add key='sdk' value='$feedPath'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType><ErlangBackend>Both</ErlangBackend></PropertyGroup></Project>' | Set-Content DebugDemo.erlproj
    @'
-module(demo).
-export([main/1,worker/1,park/1]).
main(_) ->
    Parent = self(),
    Child = spawn_link(?MODULE,worker,[Parent]),
    register(debug_worker, Child),
    Ref = monitor(process, Child),
    Child ! queued,
    start(WORKERS,Parent),
    ready(WORKERS),
    Child ! ping,
    receive pong -> ok end,
    Child ! finish,
    receive {'DOWN',Ref,process,Child,normal} -> ok end,
    done.
worker(Parent) ->
    put('$ancestors',[Parent]),
    receive ping -> ok end,
    Parent ! pong,
    receive finish -> ok end,
    receive queued -> ok end.
start(0,_) -> ok;
start(N,P) -> spawn(?MODULE,park,[P]), start(N-1,P).
park(P) -> P ! ready, receive quit -> ok end.
ready(0) -> ok;
ready(N) -> receive ready -> ready(N-1) end.
'@.Replace('WORKERS',"$Workers") | Set-Content -NoNewline src/demo.erl
    dotnet build DebugDemo.erlproj -p:ErlangDebug=true -v:q
    if ($LASTEXITCODE) { throw 'Build failed' }
    py -3 "$PSScriptRoot/validate-erlang-debug.py" Processes $Workers
    if ($LASTEXITCODE) { throw 'Debugger scenario failed' }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $old
}
