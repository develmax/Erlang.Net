-module(cursor_values).
-export([read/2]).
read([A,B|Cs],P) when A >= 48,A =< 51,B >= 48,B =< 55 ->
    V=A*8+B-432, {V,Cs,P};
read([A|Cs],P) when A >= 48,A =< 55 ->
    {A-48,Cs,P};
read([120,C|Cs],P) ->
    if C >= 65,C =< 75 -> {C-65,Cs,P}; true -> error end;
read([94,C|Cs],P) ->
    if C >= 64,C =< 95 -> {C-64,Cs,P}; true -> error end;
read([C|Cs],P) ->
    case decode(C) of X when X > 0 -> {X,Cs,P}; _ -> error end;
read([],_) -> empty.
decode(90) -> 42;
decode(_) -> 0.
