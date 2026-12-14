-module(protected_choices).
-export([lookup/1, operate/1, fields/2, acquire/1, resume/2]).
seek(K,L) -> lists:keyfind(K,2,L).
lookup(L) ->
    try seek(root,L) of
        {{item,A},_,_} -> {found,A};
        _ -> {miss,absent}
    catch _:_ -> {miss,absent}
    end.
operate(L) when is_list(L) ->
    {Id,_,_} = seek(root,L),
    check(L,Id),
    done(L,Id).
check(_,forbidden) -> throw(blocked);
check(_,_) -> pass.
done(_,Id) -> {done,Id}.

fields(S,A={edge,_}) ->
    try
        {row,#{payload:={spec,read,[_,X]}}} = source(S,{box,A}),
        {field,X}
    catch _:_ -> invalid
    end.
source(fail,_) -> exit(failed);
source(S,{box,{edge,V}}) -> {row,#{payload=>{spec,S,V}}}.
acquire(L) ->
    case lookup(L) of
        {found,A} -> fields(read,A);
        {miss,absent} -> unknown
    end.

resume(L,N) ->
    case lookup(L) of
        {found,A} ->
            try stop(L) of
                yes ->
                    C = step(N),
                    send_result(L,A,C)
            catch
                error:_Reason ->
                    C = step(N),
                    send_result(L,A,C)
            end;
        {miss,R} -> {miss,R}
    end.
stop([{_,_,throw_it}|_]) -> throw(failed);
stop([{_,_,exit_it}|_]) -> exit(stopped);
stop([{_,_,crash}|_]) -> error(problem);
stop([{_,_,unexpected}|_]) -> no;
stop(_) -> yes.
step(N) -> N+2.
send_result(_,A,C) -> {A,C}.
