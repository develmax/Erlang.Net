-module(beam_branch_join).
-export([run/2]).
run(Dir, Db) ->
Split = filename:split(Dir),
case name(Split) of
Name when Name /= "ebin", Name /= "." -> Name;
_ ->
AbsoluteSplit = filename:split(absolute(Dir)),
Name = name(AbsoluteSplit)
end,
AppDir = filename:join(drop(Split)),
sink(Name, AppDir, Db).
name([First | _]) -> First.
absolute(Dir) -> filename:absname(Dir).
drop([_ | Rest]) -> Rest.
sink(Name, Dir, Db) -> {Name, Dir, Db}.
