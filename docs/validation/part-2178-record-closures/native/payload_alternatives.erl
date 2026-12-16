-module(payload_alternatives).
-export([receiver/0, dispatch_item/0, different_keys/0]).
receiver() ->
    fun({item,V,_}) -> pass_value(V,[{keep,all}]);
       ({denied,R}) -> {bad,{reason,R}};
       (Any) -> {bad,{whole,Any}}
    end.
pass_value(V,K) -> {V,K}.

dispatch_item() ->
    fun({item,{data,8,[X]},_}) ->
            case X of
                {row,[3,5],_,left} -> {done,lists:flatten(io_lib:format("left",[]))};
                {row,[3,5],_,right} -> {done,lists:flatten(io_lib:format("right",[]))};
                _ -> {bad,{part,X}}
            end;
       ({denied,R}) -> {bad,{reason,R}};
       (Any) -> {bad,{whole,Any}}
    end.

different_keys() ->
    fun({item,{data,8,[X]},_}) ->
            case X of
                {row,[3],_,left} -> {done,lists:reverse([x])};
                {row,[4],_,right} -> {done,lists:reverse([y])};
                _ -> {bad,{part,X}}
            end;
       ({denied,R}) -> {bad,{reason,R}};
       (Any) -> {bad,{whole,Any}}
    end.
