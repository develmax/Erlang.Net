$n=Split-Path $PSScriptRoot
$ErrorActionPreference='Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='0'
foreach($dep in Get-ChildItem "$n/bin/Erlang*.dll"|Where-Object {$_.Name -in 'Erlang.Terms.dll','Erlang.Serialization.dll','Erlang.Runtime.dll'}){[void][Reflection.Assembly]::LoadFrom($dep.FullName)}
$assembly=[Reflection.Assembly]::LoadFrom("$n/second/Erlang.Compiler.dll")
$all=[Reflection.BindingFlags]"Instance,Public,NonPublic,Static"
$compiler=$assembly.GetType("Erlang.Compiler.BeamModuleCompiler")
$em=$compiler.GetNestedType("GeneralEmitter",$all)
$gen=$assembly.GetType("Erlang.Compiler.CodeGeneration")
$ErrorActionPreference='Stop'
$parser=$assembly.GetType("Erlang.Compiler.Parser")
$parserObject=$parser.GetConstructors($all)[0].Invoke(@([IO.File]::ReadAllText("$n/flag_pair.erl"),$false))
$m=$parser.GetMethod('ParseModule',$all).Invoke($parserObject,$null)
$owner=$compiler.GetConstructors($all)[0].Invoke(@('flag_pair','flag_pair.erl',$m,$true,$false,$true,$false))
$fn=$assembly.GetType("Erlang.Compiler.FunctionDefinition")
$tuple=[System.ValueTuple[string,int]]
$entries=[System.Collections.Generic.Dictionary[System.ValueTuple[string,int],int]]::new()
$local=[Activator]::CreateInstance([System.Collections.Generic.Dictionary`2].MakeGenericType($tuple,$fn))
$pass=$compiler.GetMethod('ReuseEntryTupleCarriers',$all)
foreach($orig in $m.Functions){$f=$pass.Invoke($owner,@($orig));$key=$tuple::new($f.Name,$f.Arity);$entries.Add($key,($entries.Count+1));$local.Add($key,$f)}
$fold=$local[$tuple::new("fold",2)]
$decode=$local[$tuple::new('decode',1)]
$emitter=$em.GetConstructors($all)[0].Invoke(@($owner,$entries,$local,$null,0,0,0,$fold,$null,0,$null,$null,$false))

$plan=$em.GetMethod('ReadPairFold',$all).Invoke($emitter,@($fold))
$state=$fold.Clauses[0].Patterns[1]
[pscustomobject]@{Compiler=(Get-FileHash "$n/second/Erlang.Compiler.dll").Hash;AfterReuse=$state.GetType().Name;Returned=$fold.Clauses[0].Body.Arguments[1].GetType().Name;Range=if($plan){$plan.Bounds.ToString()}else{$null};Guard=$em.GetMethod('TryEmitPairFoldGuard',$all).Invoke($emitter,@($decode))}|ConvertTo-Json
