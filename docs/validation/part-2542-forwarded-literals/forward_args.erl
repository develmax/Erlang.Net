-module(forward_args).
-export([slice/1,match/1,other/2,copy/1]).
slice(X) -> lists:sublist(lists:reverse(X),2,3).
match(X) -> nomatch =/= re:run(unicode:characters_to_nfc_list(X),"^[A-Z]",[unicode,ucp]).
other(X,N) -> lists:sublist(lists:reverse(X),N,2).
copy(X) -> re:replace(lists:reverse(X),"a","b",[{return,list}]).
