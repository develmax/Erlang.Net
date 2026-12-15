-module(send_rows).
-export([dispatch/1,collect/1,notify/1]).
dispatch(L) -> _ = [P ! {K,done} || {_,K,P} <- L], ok.
collect(L) -> [P ! {K,done} || {_,K,P} <- L].
notify(L) -> [P ! {K,ready} || {K,P} <- L], done.
