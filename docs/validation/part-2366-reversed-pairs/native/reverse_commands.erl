-module(reverse_commands).
-export([run/2,exposed/3]).
-define(I(X), is_integer(X), X >= -128, X < 128).
run(Id,L) -> make(Id,L,[]).
make(Id,[],A) -> use(Id,lists:reverse(A),[]);
make(Id,[{X,N}|T],A) when is_integer(X),is_integer(N),N>=0 ->
    if ?I(X), ?I(N) -> make(Id,T,[{N,<<3,X:8,N:8>>}|A]);
       true -> limit
    end;
make(_,_,_) -> invalid.
use(_,[],R) -> {items,lists:reverse(R)};
use(Id,[{N,C}|T],R) ->
    case ask(Id,C) of
        {ok,{0,_}} when N =/= 0 -> use(Id,T,[short|R]);
        {ok,{_,D}} -> use(Id,T,[D|R]);
        Other -> Other
    end.
exposed(_,[],R) -> {items,lists:reverse(R)};
exposed(Id,[{N,C}|T],R) ->
    case ask(Id,C) of
        {ok,{0,_}} when N =/= 0 -> exposed(Id,T,[short|R]);
        {ok,{_,D}} -> exposed(Id,T,[D|R]);
        Other -> Other
    end.
ask(a,C) -> {ok,{0,C}};
ask(b,C) -> {ok,{2,C}};
ask(c,_) -> {error,denied};
ask(_,_) -> gone.
