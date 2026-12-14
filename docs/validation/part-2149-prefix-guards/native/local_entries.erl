-module(local_entries).
-export([test/1,load_nif/2]).
load_nif(X,Y) -> {X,Y}.
test(Arg) -> load_nif(local,Arg).
