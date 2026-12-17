-module(select_maps).
-export([field/1,maps_only/1,marked/1,filter/2,strict/1,by_key/2,checked/1]).
field(Xs) -> [V || #{k := V} <- Xs].
maps_only(Xs) -> [M || #{}=M <- Xs].
marked(Xs) -> [M || #{flag := ok}=M <- Xs].
filter(Xs,K) -> [M || #{k := V}=M <- Xs, V =:= K].
strict(Xs) -> [V || #{k := V} <:- Xs].
by_key(Xs,K) -> [V || #{K := V} <- Xs].
checked(Xs) -> N=length(Xs), L=[M || #{flag := ok}=M <- Xs], {N,L}.
