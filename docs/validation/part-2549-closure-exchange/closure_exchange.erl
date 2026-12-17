-module(closure_exchange).
-export([plain/1,tagged/1,typed/1,protected/1]).
plain(Rows) -> lists:map(fun({_,V}) -> V end,Rows).
tagged(Rows) -> lists:map(fun({item,V,_}) -> V end,Rows).
typed(Rows) -> lists:map(fun({_,V}) -> {ok,V} end,Rows).
protected(Fs) -> lists:map(fun(F) -> catch F() end,Fs).
