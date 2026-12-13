-module(guard_site).
-export([safe/1,bound/2,read/1,open/1,go/1,span/1,utf/1,clean/1,pack/3,format/1]).
safe(X) -> try inner(X) of {ok,E} -> E catch throw:E -> E end.
inner(X) -> throw(X).
bound(E,X) -> try other(X) of {ok,E} -> E catch throw:E -> E end.
other(X) -> throw(X).
read(L) -> sizes([X || X <- L]).
sizes([A,B]=S) when A>=1,B>=0 -> S;
sizes([A,B,C]=S) when A>=1,B>=0,C>0 -> S;
sizes([A,B,C|[_|_]=R]=S) when A>=1,B>=0,C>=0 -> check(R), S.
check([])->ok;
check([0])->error(trailing);
check([N|Ns]) when N>=0 -> check(Ns).
open([A,B]=S) when A>=1,B>=0 -> S;
open([A,B,C]=S) when A>=1,B>=0,C>0 -> S;
open([A,B,C|[_|_]=R]=S) when A>=1,B>=0,C>=0 -> outside(R), S.
outside(R) -> is_list(R).
go(T) -> F=fun(N) -> parts(N) end, render(T,F).
render({_,_,C}=T,F) when is_tuple(T) andalso is_function(F) ->
    {A,B}=F(T), join(A,B,C).
parts({A,B,_}) -> {B,A}.
join(A,B,C) -> {A,B,C}.
span(X) -> 5 =< X andalso X =< 11.
utf(S) ->
    B=clean(S),
    case B of <<97/utf8,_/utf8,_/binary>> -> error(prefix); _ -> ok end,
    {I,R}=pair(B),
    true=empty(R), I.
clean(X)->X.
pair(X)->{X,[]}.
empty([])->true.
pack(Data,From,To) ->
    Flag=get(enabled),
    Limit=case To of latin1->255; _->16#10ffff end,
    case catch unicode:characters_to_list(Data,From) of
        L when is_list(L) ->
            unicode:characters_to_binary(
                [case X of
                    10 when Flag -> [13,10];
                    High when High>Limit -> ["\\x{",erlang:integer_to_list(X,16),125];
                    Low -> Low
                 end || X <- L],unicode,To);
        _ -> error
    end.
format({L,lists,L})->io_lib:format("~w",[L]);
format({_,M,V})->M:reverse(V);
format(V)->erlang:atom_to_list(V).
