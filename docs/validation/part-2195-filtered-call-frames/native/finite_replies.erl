-module(finite_replies).
-export([enter/2, enter/3, leave/3, name/2, option/1, numeric/1, dynamic_key/3, uncertain/3]).
enter(_First = B, _Second = C) when is_list(C) ->
    enter(default(), B, C);
enter(A, B) ->
    enter(A, B, []).
default() -> auto.
enter(A,B,C) ->
    K = make_key(A,B),
    case enabled() of
        false -> {fail,offline,self()};
        true ->
            case classify(K) of
                vacant -> V = read_value(C), store(A,B,V);
                {taken,temporary} -> {fail,busy,K};
                {taken,fixed} -> {fail,locked,K}
            end
    end.
enabled() -> true.
make_key(A,B) -> {A,B}.
classify({_,B}) ->
    case B of
        short -> {taken,temporary};
        full -> {taken,fixed};
        _ -> vacant
    end.
read_value(raise) -> throw(read);
read_value(C) -> {ok,C}.
store(A,B,V) -> {A,B,V}.
leave(A,B,C) ->
    K = make_key(A,B),
    case classify(K) of
        {taken,fixed} -> V = read_value(C), erase_key(K,V);
        {taken,temporary} -> {fail,busy,K};
        vacant -> {fail,missing,K}
    end.
erase_key(K,V) -> {K,V}.

uncertain(A,B,C) ->
    K = make_key(A,B),
    case unknown(K) of
        {taken,fixed} -> V = read_value(C), erase_key(K,V);
        {taken,temporary} -> {fail,busy,K};
        vacant -> {fail,missing,K}
    end.
unknown({unexpected,_}) -> {taken,other};
unknown(X) -> classify(X).

name(H,N) ->
    case lists:member($-,atom_to_list(N)) of
        true -> N;
        false -> list_to_atom(atom_to_list(N) ++ "-" ++ atom_to_list(H))
    end.
option(L) -> lookup(color,L,missing).
lookup(K,L,D) ->
    case lists:keyfind(K,1,L) of
        false -> D;
        {K,V} -> V
    end.
numeric(L) -> lookup_num(1,L,missing).
lookup_num(K,L,D) ->
    case lists:keyfind(K,1,L) of
        false -> D;
        {K,V} -> V
    end.
dynamic_key(K,L,D) ->
    case lists:keyfind(K,1,L) of
        false -> D;
        {K,V} -> V
    end.
