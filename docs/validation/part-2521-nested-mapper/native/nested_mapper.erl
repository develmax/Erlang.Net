-module(nested_mapper).
-export([run/1,wrapped/1,produce/1]).
run(Gs) -> [[item(X) || X <- G] || G <- Gs].
wrapped(Gs) ->
    pack([pack([item(X)
                || X <- G])
          || G <- Gs]).
produce(V) ->
    Ls = [[item(X) || X <- G] || G <- rows(V)],
    {V,Ls}.
rows({a,G}) -> [G];
rows(b) -> [].
item(X) -> put(seen,[X|get(seen)]), {item,X}.
pack(L) -> {packed,L}.
