-module(protected_calls).
-export([route/2,call/3,unproved/1]).
route(F,X) ->
    invoke([F,X]).
invoke([Target|Args]) ->
    try apply(Target,Args) of
        V -> {value,V}
    catch
        throw:{{tag},{Reason}} -> {caught,Reason}
    end.
call(List,Count,Start) ->
    try
        lists:sublist(List,Start,Count)
    catch
        error:Reason:Stack ->
            erlang:error({Reason,Count,Stack})
    end.
unproved([Target|Args]) ->
    try apply(Target,Args) of
        V -> {value,V}
    catch
        throw:{{tag},{Reason}} -> {caught,Reason}
    end.
