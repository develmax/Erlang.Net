-module(range_filter).
-export([digits/2,sub/2]).
digits([C|T],A) when 10 =< C, C =< 19 -> digits(T,[C|A]);
digits([C|T],A) when 31 =< C, C =< 34 -> digits(T,[C|A]);
digits([5|T],A) -> digits(T,A);
digits([_|_],_) -> false;
digits([],A) -> {ok,A}.
sub([C|T],A) when C =:= 4; C =:= 6 -> sub(T,[C|A]);
sub([5|T],A) -> sub(T,A);
sub([_|_],_) -> false;
sub([],A) -> {ok,A}.
