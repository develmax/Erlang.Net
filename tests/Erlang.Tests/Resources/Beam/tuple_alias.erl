-module(tuple_alias).
-compile(no_inline).
-export([run/3,invoke/5]).

box(B, R, N) -> {B,R,[N,self()],<<N:3>>}.

run(Parent,N,Mode) ->
    B = <<N:32,0:768>>,
    R = make_ref(),
    X = box(B,R,N),
    Y = box(B,R,N),
    true = X =:= Y,
    false = erts_debug:same(X,Y),
    Z = make(N,X),
    T = outer(Mode,N,Z,Y),
    true = erts_debug:same(X,element(1,element(1,T))),
    true = erts_debug:same(Z,element(1,T)),
    true = erts_debug:same(element(1,T),element(N,T)),
    true = erts_debug:same(Y,element(2,T)),
    true = erlang:garbage_collect(),
    true = erts_debug:same(X,element(N,element(N,T))),
    true = erts_debug:same(Z,element(N,T)),
    true = erts_debug:same(Y,element(2,T)),
    false = erts_debug:same(Y,element(1,Z)),
    New = <<B/binary,12:8>>,
    {B,R,_,_} = element(N,Z),
    <<N:32,0:768,12:8>> = New,
    Parent ! {ok,N}.

make(N,X) -> erlang:make_tuple(N,X).
outer(direct,N,Z,Y) -> erlang:make_tuple(N,Z,[{2,Z},{2,Y}]);
outer(dynamic,N,Z,Y) -> invoke(erlang,make_tuple,N,Z,[{2,Z},{2,Y}]);
outer(list,N,Z,Y) -> invoke_list(erlang,make_tuple,[N,Z,[{2,Z},{2,Y}]]).
invoke(M,F,N,Z,L) -> M:F(N,Z,L).
invoke_list(M,F,L) -> apply(M,F,L).
