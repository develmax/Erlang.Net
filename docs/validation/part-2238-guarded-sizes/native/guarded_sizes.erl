-module(guarded_sizes).
-export([equal/2,check/1,guarded/2,decode/2]).
-record(item,{status,payload}).
equal(A,B) when byte_size(A) =:= byte_size(B) -> guarded_sizes:guarded(A,B);
equal(_,_) -> different.
guarded(A,B) -> {called,A,B}.
check(B) when byte_size(B) =< 3 ->
    R=guarded_sizes:decode(key,B),
    case R#item.status of
        valid -> consume(R#item.payload);
        Reason -> {failure,Reason}
    end;
check(B) when is_binary(B) -> {failure,{oversize,byte_size(B)}}.
decode(key,<<1>>) -> #item{status=valid,payload=42};
decode(key,<<0>>) -> bad;
decode(key,_) -> #item{status=no}.
consume(X) -> {accepted,X}.
