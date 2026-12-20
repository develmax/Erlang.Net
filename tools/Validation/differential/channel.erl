-module(channel).
-export([value/0]).
value() ->
    try open_port({spawn_executable,"C:/Windows/System32/cmd.exe"},
                  [{args,["/d","/c","exit","0"]},exit_status]) of
        P -> receive {P,{exit_status,N}} -> {status,N} after 3000 -> timeout end
    catch error:Reason -> {error,Reason} end.
