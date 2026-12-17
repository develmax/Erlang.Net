-module(mailbox_paths).
-export([watch/1,any/1,finish/1]).
watch(P) when is_port(P),P =/= undefined -> read_answer(P).
read_answer(P) ->
    receive
        {P,{packet,[H|T]}} -> convert(H,T);
        {gone,P,_Reason} -> {failed,down}
    end.
any(P) ->
    receive
        {P,{packet,[H|T]}} -> convert(H,T);
        {gone,P,_Reason} -> {failed,down}
    end.
convert(H,T) -> {item,H,T}.
finish(P) ->
    try lists:reverse(P) catch error:_ -> ignored end,
    receive
        {gone,P,_} -> consumed
    after 0 -> missing
    end.
