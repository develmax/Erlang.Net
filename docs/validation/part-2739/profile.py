from pathlib import Path
import subprocess as sp
import sys
from xml.sax.saxutils import escape

work = Path(sys.argv[1]).resolve()
work.mkdir(parents=True, exist_ok=True)
project = Path("src/Runtime/Erlang.Runtime.Core").resolve()
source = project / "Processes/Memory/ProcessTermHeap.Generations508.cs"
code = source.read_text()
anchors = ["bool major = requestedMajor", "MarkResourceBinaryNodes577(seen",
           "using var evacuation =", "nativeCollection?.Commit524();",
           "evacuation?.Commit();", "if (major)\n                oldBlocks508.Clear();"]
for i, anchor in enumerate(anchors):
    assert code.count(anchor) == 1
    code = code.replace(anchor, f"long t{i} = System.Diagnostics.Stopwatch.GetTimestamp();\n            " + anchor)
fields = " ".join("{t%d-t%d}" % (i+1, i) for i in range(5))
code = code.replace("            return new(\n                major,",
    '            if (blocks.Count == 10000) System.Console.WriteLine($"phase {System.Diagnostics.Stopwatch.Frequency} ' + fields + '");\n            return new(\n                major,')
assert "phase " in code
probe = work / source.name
probe.write_text(code)
target = work / "profile.targets"
target.write_text(f"""<Project>
<ItemGroup Condition="'$(MSBuildProjectName)' == 'Erlang.Runtime.Core'">
<Compile Remove="Processes/Memory/{source.name}" />
<Compile Include="{escape(str(probe))}" />
</ItemGroup>
</Project>""")
sp.run(["dotnet","build", project / "Erlang.Runtime.Core.csproj","--no-restore","-t:Rebuild","-c","Release","-f","net10.0","-m:1","-p:BuildProjectReferences=false","-p:UseSharedCompilation=false",f"-p:CustomAfterMicrosoftCommonTargets={target}","-p:GenerateDependencyFile=false",f"-p:OutputPath={work}/out"],cwd=Path.cwd().parent,check=True)
