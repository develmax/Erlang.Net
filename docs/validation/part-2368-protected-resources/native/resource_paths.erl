-module(resource_paths).
-export([start/2,send/2,unsafe/2]).
-record(handle,{kind,id}).
start(D,M) when is_list(M) ->
    case decode(M) of
        {I,O} when is_integer(I) ->
            case acquire(D,I,O) of
                {ready,P} -> {ready,#handle{kind=test,id=P}};
                E -> E
            end;
        {fail,_}=E -> E
    end.
decode(M) when is_list(M) ->
    case flags(M,{0,[]}) of
        {I,O} when I band 5 =:= 0 -> {I bor 1,O};
        Other -> Other
    end.
flags([a|T],{I,O}) -> flags(T,{I bor 1,O});
flags([b|T],{I,O}) -> flags(T,{I bor 4,O});
flags([x|T],{I,O}) -> flags(T,{I,[x|O]});
flags([],{I,O}) -> {I,O};
flags(_,_) -> {fail,input}.
acquire(D,I,O) ->
    try create(token,O) of
        P ->
            case request(P,[<<8,I:16>>|D]) of
                {fail,_}=E -> release(P), E;
                {ready,_} -> {ready,P}
            end
    catch error:R -> {fail,R} end.
create(_,[]) -> get(target);
create(_,_) -> error(unavailable).
request(_,[_|pass]) -> {ready,data};
request(_,[_|other]) -> gone;
request(_,_) -> {fail,bad}.
release(P) -> put(released,P).
send(retry,X) ->
    if is_integer(X) ->
        C = <<X:8>>,
        case deliver(a,C) of
            {got,_} -> erlang:garbage_collect(), deliver(a,C);
            Other -> Other
        end;
       true -> ignored
    end;
send(Id,X) -> deliver(Id,[X]).
unsafe(Id,X) -> raw(Id,X).
deliver(Id,B) when is_atom(Id), is_binary(B) ->
    try post(Id,B) of
        done -> answer(Id)
    catch error:badarg -> {fail,invalid};
          error:R -> {fail,R}
    end;
deliver(Id,L) ->
    try erlang:iolist_to_binary(L) of
        B -> deliver(Id,B)
    catch error:R -> {fail,R} end.
raw(Id,B) when is_atom(Id), is_binary(B) ->
    try post(Id,B) of
        done -> answer(Id)
    catch error:badarg -> {fail,invalid};
          error:R -> {fail,R}
    end;
raw(Id,L) ->
    try erlang:iolist_to_binary(L) of
        B -> raw(Id,B)
    catch error:R -> {fail,R} end.
post(a,_) -> done;
post(b,_) -> error(badarg);
post(c,_) -> error(broken);
post(d,_) -> throw(external);
post(_,_) -> no.
answer(Id) -> {got,Id}.
