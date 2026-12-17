-module(checked_generator).
-export([run/1,skip/1]).
-record(row,{key,value}).
run(Items) -> [I#row.value || I <- Items].
skip(Items) -> [V || #row{value=V} <- Items].
