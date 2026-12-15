-module(nested_transfers).
-export([run/5, invalid/6]).
run(#{state := #{pending := _} = S} = Root, A, B, C, H) ->
    update(Root,S,A,B,C,H).
update(Root,#{pending := Pending} = S,A,B,C,H) ->
    Left = minus(A,B,C),
    New = Pending#{limit => Left},
    Updated = Root#{state => S#{pending := New, handle => H}},
    if Left < 0 -> {error, {threshold,{limit,Left}}};
       true -> {ok, Updated}
    end.
minus(A,B,C) -> A-B-C.
invalid(Root,#{pending := Pending} = S,A,B,C,H) ->
    Left = minus(A,B,C),
    New = Pending#{limit => Left},
    Updated = Root#{state => S#{pending := New, handle => H}},
    if Left < 0 -> {error, {threshold,{limit,Left}}};
       true -> {ok, Updated}
    end.
