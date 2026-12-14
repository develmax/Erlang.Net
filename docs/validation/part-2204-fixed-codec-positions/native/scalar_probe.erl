-module(scalar_probe).
-export([integer/3,real/3,unbounded/3,skip/1,partial/1,pack/1,reduce/1,assemble/2]).
assemble(A,B) -> {A,{A,action,[]},ok,[A] ++ B}.
integer(get, <<I:16/signed>>, _) -> I;
integer(get, B, _) -> erlang:error({short, 99, B});
integer(set, none, _) -> <<0:16>>;
integer(set, I, _) when -1*(1 bsl 15) < I andalso I < (1 bsl 15) -> <<I:16/signed>>.
real(get, <<S:1,255:8,_:23>>, _) -> choose(S,positive,negative);
real(get, <<F:32/float>>, _) -> F;
real(get, B, _) -> erlang:error({short, 101, B});
real(set, zero, _) -> <<0.0:32/float>>;
real(set, high, _) -> <<0:1,255:8,0:23>>;
real(set, F, _) when is_float(F) -> <<F:32/float>>.
choose(0,X,_) -> X;
choose(_,_,Y) -> Y.
unbounded(get, <<V:16>>, _) -> V;
unbounded(get, B, _) -> erlang:error({short, 100, B});
unbounded(set, zero, _) -> <<0:16>>;
unbounded(set, B, _) when is_binary(B) -> B.
skip(<<_:3/binary, R/binary>>) -> R;
skip(_) -> short.
partial(<<_:4,R/binary>>) -> R;
partial(_) -> short.
pack(V) -> send_it({request,self(),V}).
send_it(X) -> X.
reduce(V) -> lists:foldl(fun sum/2,V,[1,2,3]).
sum(A,B) -> A+B.
