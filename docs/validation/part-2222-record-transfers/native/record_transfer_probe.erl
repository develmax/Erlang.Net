-module(record_transfer_probe).
-export([run/3,open/2,mixed/3,escape/0,alias/2,fresh/3]).
-record(row,{data,count}).
run(K,C,S) ->
    R = reduce(K,S#row{count=abs(C)}),
    {S,R}.
reduce(K,#row{data=D}=S) ->
    S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
fresh(K,C,#row{}=S) ->
    consume(K,S#row{count=abs(C)}).
consume(K,#row{data=D}=S) ->
    S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
open(K,#row{data=D}=S) ->
    S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
mixed(true,K,S) -> shared(K,S#row{count=abs(K)});
mixed(false,K,S) -> {S,shared(K,S)}.
shared(K,#row{data=D}=S) ->
    S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
escape() -> fun indirect/2.
indirect(K,#row{data=D}=S) ->
    S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
alias(K,#row{data=D}=S) ->
    S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V,S},A) end,D,D)}.
