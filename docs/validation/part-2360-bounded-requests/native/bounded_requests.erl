-module(bounded_requests).
-export([store/3,fetch/3,get/1]).
-record(req,{type,id}).
-define(LIMIT, (1 bsl 7)).
-define(BOUND(X), is_integer(X), X >= -?LIMIT, X < ?LIMIT).
store(#req{type=key,id=Id},N,Data) when is_integer(N) ->
    if ?BOUND(N) ->
            case ask(Id,[<<1,N:8>>|Data]) of
                {ok,_} -> stored;
                Miss -> Miss
            end;
       true -> range
    end;
store(#req{type=key},_,_) -> invalid.
fetch(#req{type=key,id=Id},N,L) when is_integer(N),is_integer(L),L>=0 ->
    if ?BOUND(N),?BOUND(L) ->
            case ask(Id,<<2,N:8,L:8>>) of
                {ok,{0,_}} when L =/= 0 -> empty;
                {ok,{_,D}} -> {data,D};
                Other -> Other
            end;
       true -> range
    end;
fetch(#req{type=key},_,_) -> invalid.
get(#req{type=key,id=Id}) ->
    case ask(Id,[3]) of
        {ok,{_,D}} -> {data,D};
        Other -> Other
    end;
get(#req{}) -> unsupported.
ask(a,_) -> {ok,{0,ts}};
ask(b,_) -> {ok,{1,y}};
ask(c,_) -> {ok,[]};
ask(d,_) -> {error,bad};
ask(_,_) -> miss.
