-module(normalized_fields).
-export([run/2,plain/1,blocked/2]).
-record(carrier,{key,owner}).
-define(FITS(X),is_integer(X), X >= -(1 bsl 7), X < (1 bsl 7)).
plain(N) when is_integer(N) -> plain({red,N});
plain(blue) -> plain({blue,1});
plain(red) -> plain({red,3});
plain(green) -> plain({green,2});
plain({green,N}) when is_integer(N) -> {ready,N,9};
plain({red,N}) when is_integer(N) -> {ready,N,2};
plain({blue,N}) when is_integer(N) -> {ready,N,7};
plain(_) -> {bad,unknown}.
run(#carrier{key=selected,owner=P},Q) ->
    case plain(Q) of
        {ready,N,T} when ?FITS(N) -> deliver(P,<<1,N:8,T:8>>);
        {ready,_,_} -> outside;
        Other -> Other
    end.
blocked(#carrier{key=selected,owner=P},Q) ->
    case reject(Q) of
        {ready,N,T} when ?FITS(N) -> deliver(P,<<1,N:8,T:8>>);
        {ready,_,_} -> outside;
        Other -> Other
    end.
reject(a) -> {ready,1,2};
reject(b) -> {other,1,2};
reject(_) -> {ready,wrong,1}.
deliver(P,B) -> {P,B}.
