-module(transform_calls).
-export([map/4]).
-compile({inline,[fail/1,fail/2]}).
map(B,P,R,O) ->
    try
        true = is_binary(R) orelse is_function(R,1),
        {Range,All,Slot} = read(O,{none,false,[]}),
        Opt = case Range of none -> []; {A,D} -> [{scope,{A,D}}] end,
        Hits = if All -> binary:matches(B,P,Opt);
                  true -> case binary:match(B,P,Opt) of nomatch -> []; H -> [H] end
               end,
        Fn = case is_function(R,1) orelse Slot of
            true -> R;
            [] -> fun(_) -> R end;
            N when is_integer(N) ->
                <<L:N/binary,T/binary>> = R,
                fun(X) -> [L,X,T] end;
            S when is_list(S) ->
                Chunks = pieces(R,0,lists:sort(S)),
                fun(X) -> lists:join(X,Chunks) end
        end,
        iolist_to_binary(write(B,Hits,Fn,0))
    catch
        throw:invalid -> fail([B,P,R,O],invalid);
        _:_ -> fail([B,P,R,O])
    end.
read([],{A,B,C}) -> {A,B,C};
read([{window,{L,N}}|T],{_,B,C}) -> read(T,{{L,N},B,C});
read([every|T],{A,_,C}) -> read(T,{A,true,C});
read([{insert,N}|T],{A,B,_}) -> read(T,{A,B,N});
read(_,_) -> throw(invalid).
pieces(B,N,[]) -> [binary:part(B,{N,byte_size(B)-N})];
pieces(B,N,[I|T]) -> [binary:part(B,{N,I-N})|pieces(B,I,T)].
write(B,[],_,N) -> [binary:part(B,{N,byte_size(B)-N})];
write(B,[{A,D}|T],F,N) -> [binary:part(B,{N,A-N}),F(binary:part(B,{A,D}))|write(B,T,F,A+D)].
fail(Args,Why) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors,cause => Why}}]).
fail(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
