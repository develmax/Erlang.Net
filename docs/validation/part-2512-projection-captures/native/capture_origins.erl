-module(capture_origins).
-export([run/2,route/4,plain/3]).
run(Tab,{Pos,M,F}) -> fun(Obj) -> M:F(Tab,Pos,Obj) end;
run(_,_) -> error.
route(Mod,Pair,Data,Mode) ->
    {Work,Args}=case Mode of
        first -> {fun() -> Mod:append([Data],[Pair]) end,[]};
        second ->
            {Z,A}=Pair,
            {fun() -> Mod:append(Z,A,Data) end,[Z,A,Data]}
    end,
    {Work,Args}.
plain(Mod,Arg,Other) -> fun() -> Mod:append(Arg,Other) end.
