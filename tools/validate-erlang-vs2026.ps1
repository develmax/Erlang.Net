param(
    [Parameter(Mandatory)][string]$Feed,
    [string]$VsRoot = "$env:ProgramFiles\Microsoft Visual Studio\18\Community",
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("Erlang VS " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Work = [IO.Path]::GetFullPath($Work)
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
New-Item -ItemType Directory $Work | Out-Null
$oldCache = $env:NUGET_PACKAGES
try {
    $env:NUGET_PACKAGES = "$Work/packages"
    dotnet msbuild "$PSScriptRoot/../src/Integration/Erlang.Net.VisualStudio/Pack.proj" "-p:Destination=$Work/vsix" "-p:VsRoot=$VsRoot" -v:q
    if ($LASTEXITCODE) { throw 'VSIX build failed' }
    Expand-Archive "$Work/vsix/Erlang.Net.VS2026.vsix" "$Work/content"
    if (!(Test-Path "$Work/content/server/Erlang.LanguageServer.dll")) { throw 'Missing language server' }
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content "$Work/NuGet.Config"
    '<Project />' | Set-Content "$Work/Directory.Build.props","$Work/Directory.Build.targets"
    $solution = @('<Solution>')
    foreach ($kind in 'console','lib','test') {
        Expand-Archive "$Work/content/ProjectTemplates/Erlang/$kind.zip" "$Work/templates/$kind"
        $template = ([xml](Get-Content "$Work/templates/$kind/$kind.vstemplate" -Raw)).VSTemplate.TemplateContent.Project
        $dest = "$Work/$kind"
        New-Item -ItemType Directory $dest | Out-Null
        Copy-Item "$Work/templates/$kind/$($template.File)" "$dest/$kind.erlproj"
        foreach ($item in $template.ProjectItem) {
            $path = Join-Path $dest $item.TargetFileName
            New-Item -ItemType Directory (Split-Path $path) -Force | Out-Null
            Copy-Item "$Work/templates/$kind/$($item.InnerText)" $path
        }
        $solution += "  <Project Path=""$kind/$kind.erlproj"" Type=""89329eb4-1664-4e2d-bfc1-5881f97f1d01"" />"
    }
    $solution + '</Solution>' | Set-Content "$Work/Workspace.slnx"
    Push-Location $Work
    try {
        & "$VsRoot/MSBuild/Current/Bin/amd64/MSBuild.exe" Workspace.slnx -restore -t:Build -v:q
        if ($LASTEXITCODE) { throw 'Desktop MSBuild failed' }
        'PASS VSIX templates and desktop MSBuild'
        dotnet test test/test.erlproj --no-build
        if ($LASTEXITCODE) { throw 'Template tests failed' }
        'PASS EUnit test template'
    } finally { Pop-Location }
} finally { $env:NUGET_PACKAGES = $oldCache }
