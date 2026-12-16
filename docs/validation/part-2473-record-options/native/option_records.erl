-module(option_records).
-record(state,{a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q}).
-export([run/2]).
run([{K,V}|T], S) when is_record(S,state) ->
    case K of
        flag ->
            case V of true -> run(T,S#state{a=V});
                      false -> run(T,S#state{a=V});
                      _ -> exit({invalid,{K,V}})
            end;
        size ->
            if V =:= any -> run(T,S#state{b=V});
               is_integer(V),V>0 -> run(T,S#state{b=V});
               true -> exit({invalid,{K,V}})
            end;
        kind ->
            if V =:= 0; V =:= small -> run(T,S#state{c=small});
               V =:= 1; V =:= large -> run(T,S#state{c=large});
               true -> exit({invalid,{K,V}})
            end;
        id ->
            if is_atom(V) -> run(T,S#state{d=V});
               true -> exit({invalid,{K,V}})
            end;
        _ -> exit({invalid,{K,V}})
    end;
run([], S) when is_record(S,state) -> S;
run(Bad,S) when is_record(S,state) -> exit({invalid,Bad}).
