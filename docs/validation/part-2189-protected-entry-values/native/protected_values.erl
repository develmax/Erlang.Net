-module(protected_values).
-export([send/1,lookup/2,unwrap/2,safe/2,relay/1,keep/2,collision/2,convert/2,consume/1,clock/1,seed/0]).
send(X) -> try ?MODULE:convert(task,X) catch exit:Why -> {down,Why} end.
lookup(A,B) -> try ?MODULE:convert(A,B) of V -> {value,V} catch _:_ -> none end.
unwrap(A,B) -> try ?MODULE:convert(A,B) catch throw:T -> T end.
safe(A,B) -> try ?MODULE:convert(A,B) catch error:badarg -> [] end.
relay(X) -> try consume(X) of V -> V catch _:_ -> {error,refused} end.
keep(A,B) -> try ?MODULE:convert(A,B) catch exit:_ -> B end.
collision(A,B) -> try ?MODULE:convert(A,B) catch exit:B -> yes end.
convert(task,X) -> consume(X);
convert(throw,X) -> throw(X);
convert(leave,X) -> exit(X);
convert(fixed,_) -> exit(fixed);
convert(bad,X) -> error(X);
convert(_,X) -> X.
consume(stop) -> exit(stopped);
consume(no) -> error(no);
consume(X) -> X.
clock(Unit) ->
    try erlang:convert_time_unit(1,native,Unit) of _ -> [] catch error:_ -> invalid end.
seed() ->
    A = task,
    B = {fixed,1},
    try ?MODULE:convert(A,B) catch error:_ -> [] end.
