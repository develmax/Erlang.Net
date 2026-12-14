
-module(beam_caught_list_tail).
-export([items/1, complete/1]).

items(Items) -> collect(Items, []).
complete(Value) -> {completed, Value}.

collect([], Acc) -> lists:reverse(Acc);
collect([{invoke, {M, F, A}} | Tail], Acc)
    when is_atom(M) andalso is_atom(F) andalso is_list(A) ->
    collect(Tail, [(catch apply(M, F, A)) | Acc]);
collect([Item | Tail], Acc) -> collect(Tail, [Item | Acc]).
