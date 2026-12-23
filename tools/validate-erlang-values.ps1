param([Parameter(Mandatory)][string]$Feed, [Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$absoluteFeed = (Resolve-Path $Feed).Path
$feedPath = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
if (Test-Path $Work) { throw 'Choose an unused work directory.' }
New-Item -ItemType Directory $Work | Out-Null
$old = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$PWD/packages"
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    "<configuration><packageSources><clear/><add key='local' value='$feedPath'/></packageSources></configuration>" | Set-Content NuGet.Config
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Erlang.Net.Terms" Version="0.1.0" />
    <Compile Include="Program.cs" />
  </ItemGroup>
</Project>
'@ | Set-Content Preview.csproj
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $absoluteFeed 'Erlang.Net.Sdk.0.1.0.nupkg'))
    try {
        $reader = [IO.StreamReader]::new($archive.GetEntry('Sdk/DebugValues.cs.txt').Open())
        try { $reader.ReadToEnd() | Set-Content Program.cs } finally { $reader.Dispose() }
    } finally { $archive.Dispose() }
    @'
internal sealed partial class DebugSession
{
    private int nextId;
    private readonly Dictionary<int,int> owners = new();
    private const int activeOwner = 1;
    private readonly Dictionary<int, Func<int, IEnumerable<(string Name,Term Value)>>> handles = new();
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    static void Main()
    {
        var session = new DebugSession();
        Term deep = Term.I(1), wide = Term.I(2), list = Term.List();
        for (int i = 0; i < 100000; i++)
        {
            deep = new TupleTerm([deep]);
            list = new Cons(Term.I(i),list);
        }
        for (int i = 0; i < 40; i++) wide = new TupleTerm([wide,wide,wide]);
        var map = new MapTerm([new(Term.A("id"),deep)]);
        var bytes = new BitString(new byte[8*1024*1024]);
        var data = new[] { deep, list, wide, map, bytes, new Integer(System.Numerics.BigInteger.One << 100000) };
        foreach (var term in data)
        {
            var preview = Display(term);
            Check(preview.Contains("…") && preview.Length <= 512, term.GetType().Name + " bounded preview");
        }
        int handle = session.Children(deep);
        Check(handle != 0 && session.Children(deep) == handle,"stable handles without structural hashing");
        Check(session.Items(list,0).Count()==128 && session.Items(list,0).Last().Item1=="tail","bounded list with tail continuation");
        Check(session.Items(map,0).Single().Item2 == deep,"expand complex map value");
        Check(session.Items(bytes,8388607).Single().Item1=="[8388607]","direct binary seek");
        Check(Display(new BitString(new byte[]{255,160},11))=="<<255,5:3>>","partial byte width and value");
        Check(Display(new Cons(Term.I(1),Term.A("tail")))=="[1|tail]","improper list");
        var tuple = new TupleTerm([Term.A("sample"),Term.I(42)]);
        session.LearnRecord("sample",["age"]);
        Check(session.Items(tuple,1).Single().Item1=="[2] age","record field label");
        session.LearnRecord("sample",["amount"]);
        Check(session.Items(tuple,1).Single().Item1=="[2]","ambiguous record uses tuple indices");
        int binary = session.Children(bytes);
        var first = session.Page(binary,0,0);
        Check(first.Length == 129 && session.pages.Count == 1,"continuation for clients without paging");
        int next = session.pages.Single().Key;
        for (int i=0;i<256;i++)
        {
            session.Page(next,0,0);
            next = session.nextId;
        }
        Check(session.pages[next] == (binary,257*128),"flat continuation chain without recursive delegates");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i=0;i<1000;i++) foreach (var term in data) Display(term);
        Console.WriteLine($"6000 previews in {watch.ElapsedMilliseconds} ms");
    }
}
'@ | Add-Content Program.cs
    dotnet run --project Preview.csproj -c Release
    if ($LASTEXITCODE) { throw 'Preview regression failed.' }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $old
}
