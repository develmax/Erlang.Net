-module(protected_effects).
-export([act/4,invoke/4,send/4,compare/2]).
-define(NOTE(R,S), fun() ->
    Level=case get(setting) of undefined -> first; L -> L end,
    case ?MODULE:compare(Level,check) of
        skip -> ok;
        _ -> ?MODULE:send(check,Level,#{label=>issue,fields=>[{reason,R},{trace,S}]},here)
    end
end()).
act(Mode,Data,A,B) ->
    try
        N=iolist_size(Data),
        Extra=prepare(N),
        Arg=join(A,B),
        case ?MODULE:invoke(Mode,Arg,Data,Extra) of
            Bin when is_binary(Bin) -> Bin;
            Reason ->
                ?NOTE(Reason,process_info(self(),current_stacktrace)),
                failed
        end
    catch
        _:Error:Trace ->
            ?NOTE(Error,Trace),
            caught
    end.
prepare(N) -> {size,N}.
join(A,B) -> {A,B}.
invoke(normal,_,_,_) -> <<42>>;
invoke(fail,_,_,_) -> error(failure);
invoke(_,_,_,_) -> unexpected.
compare(skip,_) -> skip;
compare(_,_) -> log.
send(_,Level,#{fields:=[{reason,R},{trace,_}]},_) -> put(result,{Level,R}).
