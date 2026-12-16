-module(saved_products).
-export([run/3,other/2]).
run(K,E,O) ->
    T = prepare(K,E,O),
    case key(K) of
        none -> {node,[T]};
        A -> {node,[{id,atom_to_list(A)}],[T]}
    end.
prepare(K,E,O) -> put(saved,K), {E,O}.
key(K) -> K.
other(K,X) ->
    T = prepare(K,X,X),
    case key(K) of
        none -> {node,[T]};
        A -> {pair,[{id,atom_to_list(A)}],[T,K]}
    end.
