-module(list_products).
-export([run/4,run/5,open/5]).
-record(row,{stamp,value,info}).
run(K,S,A,B) -> build(K,S,A,B,[A]).
run(K,S,A,B,C) -> build(K,S,A,B,[A,C]).
build(K,S,A,B,L) ->
    case B of
        one ->
            D=1,
            [X]=L,
            {ok,#row{stamp=S,value=A,info=[{kind,B},{d,D},{x,X}]}};
        two ->
            D=2,
            [X,Y]=L,
            {ok,#row{stamp=S,value=Y,info=[{kind,B},{d,D},{a,A},{x,X}]}};
        nested ->
            case L of
                [{M,alpha,[V,W]}] when M==K, K/=none -> {ok,#row{stamp=S,value=V,info=W}};
                [{M,beta,[V,W]}] when M==K, K/=none -> {ok,#row{stamp=S,value=V,info=W}};
                [H] -> D=3, {ok,#row{stamp=S,value=A,info=[{kind,B},{d,D},{h,H}]}};
                [H,T] -> D=4, {ok,#row{stamp=S,value=A,info=[{kind,B},{d,D},{h,H},{t,T}]}}
            end;
        _ -> erlang:put(last,[bad,S]), false
    end.
open(K,S,A,B,L) -> build_open(K,S,A,B,L).
build_open(K,S,A,B,L) ->
    case B of
        one -> D=1, [X]=L, {ok,#row{stamp=S,value=A,info=[{kind,B},{d,D},{x,X}]}};
        two -> D=2, [X,Y]=L, {ok,#row{stamp=S,value=Y,info=[{kind,B},{d,D},{a,A},{x,X}]}};
        nested -> D=3, [Z]=L, {ok,#row{stamp=S,value=K,info=[{kind,B},{d,D},{z,Z}]}};
        _ -> erlang:put(last,[bad,S]), false
    end.
