-module(failure_order_probe).
-export([ahead/1, zoom/1]).
-callback inspect(term()) -> term().
ahead(K) -> fun(X) when is_atom(X) -> {K,X} end.
zoom(K) -> fun(X) when is_integer(X) -> {K,X} end.
