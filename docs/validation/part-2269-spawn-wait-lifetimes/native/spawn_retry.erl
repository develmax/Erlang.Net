-module(spawn_retry).
-export([run/1]).
run(Name) -> attempt(Name,2).
attempt(Name,N) when N > 0 ->
    case whereis(Name) of
        undefined ->
            Parent = self(),
            Pid = spawn(fun() -> reply(Name,Parent) end),
            receive
                {Pid,ready} -> Pid;
                {Pid,retry} -> receive after 1 -> attempt(Name,N-1) end
            end;
        Other -> Other
    end;
attempt(_,_) -> throw(exhausted).
reply(ok_name,Parent) -> Parent ! {self(),ready};
reply(_,Parent) -> Parent ! {self(),retry}.
