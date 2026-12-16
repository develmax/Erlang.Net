-module(record_site).
-export([first/0,second/0,explicit/0,wild/0,wrap/1,strict/1,pair/2,checked/1]).
-record(box,{key=os:type(),value={tag,os:type()}}).
first() ->
 #box{}.
second() ->
 #box{}.
explicit() ->
 #box{key=
  os:type(),value=manual}.
wild() ->
 #box{_=
  os:type()}.
wrap(X) -> try _=strict(X), true catch _:_ -> false end.
strict(ok)->ok.
pair(A,B) -> try map(strict(A),strict(B)) catch _:_ -> error(badarg,[A,B]) end.
map(A,B)->{A,B}.
checked([])->true;
checked([X])->true=(is_integer(X) andalso X>0);
checked([X|Xs])->true=(is_integer(X) andalso X>=0),checked(Xs).
