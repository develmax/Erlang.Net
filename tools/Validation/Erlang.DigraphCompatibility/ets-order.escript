#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

%% Unchunked and chunked hash scans must agree on the graph's traversal input.
main([Output]) ->
    {ok, Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    Initial = [{V,[]} || V <- [a,b,b,c,c,d,d,e,0,1,1,2,2,0]],
    Collisions = Initial ++ [{V,[]} || V <- [x,0,y,1,z,2]],
    Labels = [{x,a},{y,a},{x,b},{x,b},{y,b},{z,x},{x,c},{a,y},{b,a}],
    Rows = [test(Type,Method,Input) || Input <- [Initial,Collisions,Labels],
                 Type <- [set,bag,duplicate_bag,ordered_set], Method <- [one_at_a_time,batch]],
    io:format("~p ETS row sets, ~p observations~n",
              [length(Rows),lists:sum([length(Ops) || {_,_,_,Ops} <- Rows])]),
    ok = file:write_file(Output,term_to_binary(Rows),[exclusive]).

test(Type,Method,Input) ->
    T = ets:new(traversal,[Type]),
    case Method of
        one_at_a_time -> [true = ets:insert(T,Row) || Row <- Input];
        batch -> true = ets:insert(T,Input)
    end,
    Spec = [{{'$1','_'},[],['$1']}],
    Bound = [{{K,'_'},[],['$_']} || K <- [z,a,y,x]],
    Ops = [{first,[]},{next,[a]}, {select,[Spec]}, {select_reverse,[Spec]},
           {match,[{'$1','$2'}]}, {match_object,[{'_','_'}]}, {lookup,[a]}]
          ++ [{F,[Spec,100]} || F <- [select,select_reverse]]
          ++ [{F,[Bound]} || F <- [select,select_reverse]]
          ++ [{F,[Bound,100]} || F <- [select,select_reverse]]
          ++ [{lookup,[x]} || ets:member(T,x)],
    Values = [{F,A,apply(ets,F,[T|A])} || {F,A} <- Ops],
    true = ets:delete(T),
    {Type,Method,Input,Values}.
