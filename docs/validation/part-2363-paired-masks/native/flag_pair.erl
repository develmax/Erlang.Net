-module(flag_pair).
-export([go/1,unsafe/2]).
go(L) when is_list(L) -> decode(L).
decode(L) when is_list(L) ->
    case fold(L,{0,[]}) of
        {M,F} when M band (2 bor 8) =:= 0 -> {M bor 2,F};
        Other -> Other
    end.
fold([keep|T],{M,F}) -> fold(T,{M,F});
fold([b|T],{M,F}) -> fold(T,{M bor 8,F});
fold([a|T],{M,F}) -> fold(T,{M bor 2,F});
fold([flag|T],{M,F}) -> fold(T,{M,[mark|F]});
fold([],{M,F}) -> {M,F};
fold(_,_) -> {bad,invalid}.
unsafe([keep|T],{M,F}) -> unsafe(T,{M,F});
unsafe([a|T],{M,F}) -> unsafe(T,{M bor 2,F});
unsafe([flag|T],{M,F}) -> unsafe(T,{M,[mark|F]});
unsafe([],{M,F}) -> {M,F};
unsafe(_,_) -> {bad,invalid}.
