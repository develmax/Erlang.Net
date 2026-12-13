-module(state_math).
-export([go/1,initial/0,step/1,bound/2,mix/2,unpack/1,record_pair/1,try_one/1,checked/1,
         join/2,clean/1,uncertain/2,split/1,process_item/1]).
initial()->{3,5}.
step({A,B})->
    U=(A*7) rem 11,
    V=(B*3) rem 17,
    R=V/17 - U/11,
    {R-trunc(R),{V,U}}.
bound(N,S) when is_integer(N),N>=2 ->
    {F,T}=step(S),
    {trunc(F*N)+3,T}.
mix(A,B)->record_pair({(abs(A) rem 31)+2,(abs(B) rem 17)+3}).
record_pair(T)->T.
unpack(X) when is_integer(X)->
    Y=X band 31,
    Z=(X bsr 5) bor (Y bsr 2),
    mix(Y,Z);
unpack({Y,Z})->mix(Y,Z).
try_one(X)->try checked(X) catch C:R:T->{caught,{C,R,clean(T)}} end.
checked(error)->error(ouch);
checked(X)->X.
clean(T)->is_list(T).
join(A,B)->{A,B}.
uncertain(N,S) when is_integer(N),N>=1 ->
    {V,P}=split(S),
    {trunc(V*N)+2,P}.
split(a)->{1.25,a};
split(b)->{7,b}.
process_item({run,M,F,A})->{answer,erlang:apply(M,F,A)};
process_item({combine,X,L})->join(X,lists:sort(L)).
go(P)->Server=checked(P),Ref=erlang:monitor(process,Server),loop(Server,Ref).
loop(P,R)->
    receive
        {msg,P,{done,V}}->
            erlang:demonitor(R,[flush]),
            case V of {pack,A,B}->join(A,B); _->V end;
        {msg,P,{request,Command}}->
            Value=try_one(Command),
            P!{response,self(),Value},
            loop(P,R);
        {'DOWN',R,_,_,Why}->{end_of_service,Why}
    end.
