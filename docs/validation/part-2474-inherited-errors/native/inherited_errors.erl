-module(inherited_errors).
-compile({inline,[relay/3]}).
-export([run/3,one/1,prefix/3,select/4,test/4]).
test(A,B,C,D) -> {A,B,C,D}.
run(A,B,C) ->
    try lists:sublist(A,B,C) of Value -> Value
    catch error:Reason:Trace -> relay(Reason,[A,B,C],Trace)
    end.
one(A) ->
    try lists:last(A) of Value -> Value
    catch error:Reason:Trace -> relay(Reason,[A],Trace)
    end.
prefix(A,B,C) ->
    before_call(marker,C),
    try lists:sublist(A,B,C) of Value -> Value
    catch error:Reason:Trace -> relay(Reason,[A,B,C],Trace)
    end.
select(A,B,C,D) ->
    before_call(marker,D),
    try
        X = case B of
                _ when is_pid(B) -> B;
                left -> start;
                right -> finish;
                start -> B;
                finish -> B
            end,
        ?MODULE:test(A,X,C,D)
    catch error:Reason:Trace -> relay(Reason,[A,B,C,D],Trace)
    end.
before_call(K,V) -> put(K,V).
relay(R0,Args,[{_,_,_,Extra}|_]) ->
    R = case R0 of {case_clause,_} -> invalid; _ -> R0 end,
    M = case lists:keyfind(error_info,1,Extra) of
            {error_info,Info} -> Info;
            false -> #{}
        end,
    erlang:error(R,Args,[{error_info,M#{module => demo_error}}]).
