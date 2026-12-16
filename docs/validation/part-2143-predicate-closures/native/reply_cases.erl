-module(reply_cases).
-export([observe/2,invoke/2,probe/1,send_to/2,track/2,find/2,open/2,cycle/4]).
observe(N,A)->
 case probe(N) of
  down->offline;
  up->track(N,true), send_to({box,N},{ask,self(),A}),
      receive
       {lost,N}->gone;
       {ok,X}->track(N,false),X
      end
 end.
probe(X)->X.
send_to(D,M)->put(address,{D,M}).
track(N,B)->put(N,B).
find([],_) -> empty;
find([H|T],K) -> case invoke(H,K) of miss -> find(T,K); R -> R end.
invoke(H,H)->hit;
invoke(_,_) -> miss.
open(N,A)->
 case probe(N) of
  down->offline;
  up->track(N,true), send_to({box,N},{ask,self(),A}),
      receive
       {lost,N}->gone;
       {ok,X} when is_integer(X)->track(N,false),X
      after 0->timeout end
 end.
cycle(N,Path,Meta,S)->
 I=N+1,
 case take(Path++[I],Path,S) of
  {done,{fail,R},S1}->reject(unit,Path,Meta,R,S1);
  {done,V,S1}->accept(unit,Path,Meta,V,S1);
  S1->cycle(I,Path,Meta,S1)
 end.
take(_,_,skip)->go;
take(X,_,S)->{done,S,X}.
reject(K,P,M,R,S)->{reject,K,P,M,R,S}.
accept(K,P,M,V,S)->{accept,K,P,M,V,S}.
