-module(mailbox_transfer).
-export([report_to/1, forward/1, choose_peer/2, wait_id/1, announce/2, exchange/7]).
note(A,B) -> {A,B}.
reject(X) -> {rejected,X}.
report_to({bad,X}) ->
    note(detail,[self(),X]),
    reject(X);
report_to(empty) ->
    note(none,[self()]),
    reject(empty);
report_to(P) when is_pid(P) -> forward(P).
forward(P) ->
    receive X -> P ! X end,
    forward(P).
choose_peer(P,Q) when is_pid(P), is_pid(Q) -> choose_loop(P,Q).
choose_loop(P,Q) ->
    receive
        {peer,P,_} ->
            reject(Q),
            Q ! {ready,node()};
        {peer,Q,_} -> reject(P);
        _ -> choose_loop(P,Q)
    end.
wait_id(Id) ->
    receive
        {ready,Id} -> complete();
        _ -> wait_id(Id)
    end.
complete() -> finished.
announce(Destination,Address) ->
    note(enabled,true),
    note(Destination,true),
    {Address,Destination} ! {self(),ready},
    wait_id(Destination).
seed(N) -> {token,N}.
source_mode(missing) -> {err,empty};
source_mode(Mode) -> {valid,Mode}.
request(Host,Name,Args,Token,Mode) ->
    case source_mode(Mode) of
        {valid,X} -> {valid,{Host,Name,Args,Token,X}};
        Other -> Other
    end.
acknowledge(P,Extra,Id) -> {received,P,Extra,Id}.
exchange(P,Host,Name,Id,Args,Extra,Mode) ->
    Token = seed(2),
    case request(Host,Name,Args,Token,Mode) of
        {valid,Data} ->
            note({started,Data},[only]),
            receive
                {Ref,arrived} ->
                    reject(Token),
                    acknowledge(P,Extra,Ref)
            after 1 ->
                Id = list_to_atom(lists:concat([Name,"_",Host])),
                case reject(Id) of
                    confirm -> note(Id,left), ok;
                    _ -> ok
                end,
                P ! {out,{err,expired}}
            end;
        Other -> P ! {out,Other}
    end.
