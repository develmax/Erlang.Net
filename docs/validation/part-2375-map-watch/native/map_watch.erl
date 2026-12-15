-module(map_watch).
-export([start/1,stop/1,late/1]).
start(#{mode:=auto}=Options) ->
    Parent = self(),
    case whereis(watcher_fixture) of
        undefined ->
            {Worker,Ref} = spawn_opt(fun() -> init(Parent) end,[monitor]),
            receive
                {'DOWN',Ref,process,Worker,Why} -> {failed,Why};
                {Worker,online} ->
                    erlang:demonitor(Ref),
                    {ready,Options}
            end;
        _ -> {error,busy}
    end.
stop(#{mode:=auto}) ->
    case whereis(watcher_fixture) of
        undefined -> idle;
        Pid ->
            Ref = erlang:monitor(process,Pid),
            Pid ! finish,
            receive {'DOWN',Ref,process,Pid,_} -> stopped end
    end.
late(#{mode:=auto}) ->
    case whereis(watcher_fixture) of
        undefined -> idle;
        Pid ->
            Ref = erlang:monitor(process,Pid),
            Pid ! finish,
            receive {'DOWN',Ref,process,Pid,_} -> stopped after 0 -> late end
    end.
init(Parent) ->
    register(watcher_fixture,self()),
    Parent ! {self(),online},
    receive finish -> ok end.
