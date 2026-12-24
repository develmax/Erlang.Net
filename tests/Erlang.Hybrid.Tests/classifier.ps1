param([string]$Ide = "$env:ProgramFiles/Microsoft Visual Studio/18/Community/Common7/IDE")
# This probe uses the installed VS 18 editor implementation outside devenv.
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/../.."
try {
    $ed = "$Ide/CommonExtensions/Microsoft/Editor"
    foreach ($file in Get-ChildItem "$Ide/PublicAssemblies" -Recurse -Filter Microsoft.VisualStudio.Threading.dll) {
        [void][reflection.assembly]::LoadFrom($file.FullName)
    }
    $all = foreach ($lib in 'CoreUtility','Text.Data','Text.Logic','Text.Internal','Language.Intellisense','Platform.VSEditor') {
        $a = [reflection.assembly]::LoadFrom("$ed/Microsoft.VisualStudio.$lib.dll")
        try { $a.GetTypes() } catch [Reflection.ReflectionTypeLoadException] { $_.Exception.Types }
    }
    [void][reflection.assembly]::LoadFrom("$Ide/CommonExtensions/Microsoft/VBCSharp/LanguageServices/Core/Microsoft.VisualStudio.Validation.dll")
    function Get-EditorClass($name) {
        $all | Where-Object Name -eq $name | Select-Object -First 1
    }
    $kind = [Activator]::CreateInstance((Get-EditorClass ContentTypeImpl), 52, $null, [object[]]@("CSharp","CSharp",[string[]]@()), $null)
    $text = Get-Content examples/InlineErlang/Program.cs -Raw
    $builder = (Get-EditorClass StringRebuilder)::Create($text)
    $guard = [Activator]::CreateInstance((Get-EditorClass GuardedOperations))
    $factory = [Activator]::CreateInstance((Get-EditorClass BufferFactoryService))
    $ctor = (Get-EditorClass TextBuffer).GetConstructors() | Where-Object { $_.GetParameters().Count -eq 6 }
    $buffer = $ctor.Invoke([object[]]@($kind,$builder,$null,$guard,$false,$factory))
    $registry = [Activator]::CreateInstance((Get-EditorClass ClassificationTypeRegistryService))
    $prop = $registry.GetType().GetProperty('ClassificationTypeDefinitions',60)
    $prop.SetValue($registry,[Activator]::CreateInstance($prop.PropertyType))
    foreach ($k in 'keyword','Erlang variable','number','operator','Erlang library function','string','comment','identifier') {
        [void]$registry.CreateClassificationType($k,[Microsoft.VisualStudio.Text.Classification.IClassificationType[]]@())
    }
    $ext = [reflection.assembly]::LoadFrom((Resolve-Path artifacts/vs2026/package/Erlang.Net.VisualStudio.dll).Path)
    $type = $ext.GetType('Erlang.Net.VisualStudio.InlineLanguage',$true)
    $lang = [Activator]::CreateInstance($type)
    $type.GetProperty('Types',60).SetValue($lang,$registry)
    $classifier = $lang.GetClassifier($buffer)
    $span = [Microsoft.VisualStudio.Text.SnapshotSpan]::new($buffer.CurrentSnapshot,0,$text.Length)
    $tokens = $classifier.GetClassificationSpans($span) | ForEach-Object { $_.Span.GetText() }
    foreach ($token in '@numbers','rem','when','@twice','case','end') {
        if ($tokens -notcontains $token) { throw "Unclassified $token" }
    }
    if ($tokens -contains 'Console') { throw 'Classifier escaped into C#' }
    function Get-Highlight([string]$source, [string]$contentType) {
        $content = [Activator]::CreateInstance((Get-EditorClass ContentTypeImpl), 52, $null, [object[]]@($contentType,$contentType,[string[]]@()), $null)
        $tree = (Get-EditorClass StringRebuilder)::Create($source)
        $doc = $ctor.Invoke([object[]]@($content,$tree,$null,$guard,$false,$factory))
        $detected = $type.GetMethod('HasBlock',40).Invoke($null,@($doc.CurrentSnapshot))
        if ($detected -ne ($contentType -eq 'ErlangMixed')) { throw "Incorrect mode for $source" }
        $range = [Microsoft.VisualStudio.Text.SnapshotSpan]::new($doc.CurrentSnapshot,0,$source.Length)
        $lang.GetClassifier($doc).GetClassificationSpans($range) | ForEach-Object {
            $_.Span.GetText() + '=' + $_.ClassificationType.Classification
        }
    }
    $attr = Get-Highlight (Get-Content examples/InlineErlang/Calculator.cs -Raw) CSharp
    foreach ($expected in 'lists=Erlang library function','sum=Erlang library function','Numbers=Erlang variable','rem=keyword','2=number','=:==operator') {
        if ($attr -cnotcontains $expected) { throw "Missing $expected in $attr" }
    }
    foreach ($source in '[Erlang(@"case X of 1 -> ok end")]', '[Erlang("""case X of 1 -> ok end""")]') {
        if ((Get-Highlight $source CSharp) -notcontains 'case=keyword') { throw "Missing keyword in $source" }
    }
    if (Get-Highlight 'var s = "lists:sum(X)"; // [Erlang("Y")]' CSharp) { throw 'Unrelated C# classified' }
    foreach ($inputText in 'class erl { }', 'var data = new erl { };', '/* erl { ok } */', 'var s = "erl { ok }";') {
        if (Get-Highlight $inputText CSharp) { throw "Unexpected mixed classification for $inputText" }
    }
    $null = Get-Highlight 'return erl(context) { receive {stop} -> ok end };' ErlangMixed
    $mixed = Get-Highlight $text ErlangMixed
    foreach ($expected in 'using=keyword','@numbers=Erlang variable','case=keyword','rem=keyword') {
        if ($mixed -notcontains $expected) { throw "Missing $expected in mixed file" }
    }
    Write-Host 'PASS mixed file, attribute strings and C# boundaries in the packaged VS classifier'
}
finally {
    Pop-Location
}
