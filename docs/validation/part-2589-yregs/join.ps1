param($bin,$file,$src)
$assembly=[Reflection.Assembly]::LoadFrom("$bin/Erlang.Compiler.dll")
$method=$assembly.GetType("Erlang.Compiler.CodeGeneration").GetMethod("CompileBeamModule",[Reflection.BindingFlags]"Static,Public")
[IO.File]::WriteAllBytes($file,$method.Invoke($null,@([IO.File]::ReadAllText($src),'beam_branch_join.erl')))
