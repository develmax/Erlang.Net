-module(bif_order).
-export([match/1,plus/1,minus/1,order/2,mask/1]).
match(X) -> nomatch =/= re:run(unicode:characters_to_nfc_list(X),"^[A-Z]",[unicode,ucp]).
plus(X) -> 23 + erlang:list_to_integer(X).
minus(X) -> 23 - erlang:list_to_integer(X).
order(F,G) -> F() =:= G().
mask(X) -> 1023 band erlang:list_to_integer(X).
