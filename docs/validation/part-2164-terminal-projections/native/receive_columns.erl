-module(receive_columns).
-export([rows/1, pairs/0, source/0, element_info/2, pending/2, direct/2, request/2]).
rows(Input) ->
    [{a, ?MODULE:element_info(Input,a)},
     {b, ?MODULE:element_info(Input,b)},
     {c, ?MODULE:element_info(Input,c)}].
element_info(X, K) -> {X,K}.
source() -> {ok,[one,missing,skip,two]}.
pairs() ->
    {ok,List} = ?MODULE:source(),
    [{X,Y} || X <- List, Y <- [catch read(X)], is_list(Y), not lists:member(omit,Y)].
read(missing) -> error(missing);
read(skip) -> [omit];
read(X) -> [X].
request(R, [_|_]) -> R;
request(R, []) -> R.
pending(Result,Flags) ->
    case ?MODULE:request(Result,[trace] ++ Flags) of
        {no,old} -> {no,changed};
        {no,X} -> {no,X};
        {yes,open} -> ok;
        {yes,ready} -> ok;
        {yes,pending,Ref} ->
            receive
                {done,Ref,event,_,ready} -> ok;
                {done,Ref,event,_,duplicate} -> {no,duplicate};
                {aborted,Ref,event,_,stopped} -> {no,stopped};
                {aborted,Ref,event,_,{failed,E}} -> {no,E}
            end
    end.
direct(Result,Flags) ->
    case ?MODULE:request(Result,Flags) of
        {no,X} -> {no,X};
        {yes,open} -> ok;
        {yes,ready} -> ok;
        {yes,pending,Ref} ->
            receive
                {done,Ref,event,_,ready} -> ok;
                {done,Ref,event,_,duplicate} -> {no,duplicate};
                {aborted,Ref,event,_,stopped} -> ok
            end
    end.
