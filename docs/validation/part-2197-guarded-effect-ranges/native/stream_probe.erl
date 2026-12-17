-module(stream_probe).
-export([classify/1, route/2, verify/1, collect/0, collect_from/1, lookup/0, check_key/1, malformed/0]).
classify(X) ->
    case lists:member(X,known_values()) of
        false -> route(X,mode());
        true -> ignored
    end.
known_values() -> [seen].
mode() -> active.
route(X,active) ->
    case operation(first,X) of
        done -> done;
        {bad,again} -> _ = reset(), operation(second,X);
        {bad,_Reason} -> stopped
    end;
route(_X,skip) -> skipped;
route(X,Handler) ->
    try Handler:verify(X) of
        done -> done;
        Other -> rejected(Handler,Other), rejected
    catch C:R:ST ->
        failed(Handler,C,R,ST), reset(), caught
    end.
operation(first,retry) -> {bad,again};
operation(first,stop) -> {bad,other};
operation(first,broken) -> {other,1};
operation(first,unexpected) -> unexpected;
operation(first,_) -> done;
operation(second,X) -> {second,X}.
verify(invalid) -> invalid;
verify(raise) -> erlang:error(oops);
verify(_) -> done.
rejected(_,_) -> rejected.
failed(_,error,oops,[_|_]) -> reported.
reset() -> ready.
collect() -> collect(token).
collect_from(N) -> collect(token,N).
collect(K) ->
    case chunk(K,start) of
        {bad,closed} -> reset(), [];
        {bad,R} -> note(K,R), [];
        end_of_data -> [];
        {More,Items} -> lists:reverse(clean(Items) ++ collect(K,More))
    end.
collect(K,N) ->
    case chunk(K,N) of
        {bad,closed} -> reset(), [];
        {bad,R} -> note(K,R), [];
        end_of_data -> [];
        {More,Items} -> clean(Items) ++ collect(K,More)
    end.
chunk(token,start) -> {more,[a,b]};
chunk(token,more) -> {stop,[c]};
chunk(token,stop) -> end_of_data;
chunk(token,invalid) -> {unexpected,a,b};
chunk(token,other) -> unexpected;
chunk(token,broken) -> {bad,broken};
chunk(token,closed) -> {bad,closed}.
note(token,broken) -> noted.
clean([_|_]=L) -> L.
lookup() -> read_item(needle).
read_item(Tag) ->
    {Tag,V} = lists:keyfind(needle,1,rows(valid)),
    V.
check_key(Tag) ->
    {Tag,V} = lists:keyfind(needle,1,rows(valid)),
    V.
malformed() -> read_invalid(needle).
read_invalid(Tag) ->
    {Tag,V} = lists:keyfind(needle,1,rows(invalid)),
    V.
rows(valid) -> [{needle,value}];
rows(invalid) -> [{needle,value,extra}].
