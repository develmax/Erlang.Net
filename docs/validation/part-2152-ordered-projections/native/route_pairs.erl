-module(route_pairs).
-export([go/3]).
go([],_,Bin) when is_binary(Bin) ->
    case get_value(Bin) of
        {found,V,4,_} -> use(left,V,Bin);
        {found,V,6,_} -> use(other,V,Bin);
        {found,_,N,_} -> {error,{number,N}};
        {missing,K,R} -> use(K,R,Bin)
    end;
go([{mode,a}],_,Bin) when is_binary(Bin) ->
    case get_value(Bin) of
        {found,V,4,_} -> use(right,V,Bin);
        {found,V,6,_} -> use(other,V,Bin);
        {found,_,N,_} -> {error,{number,N}};
        {missing,K,R} -> use(K,R,Bin)
    end;
go([{run,X}],_,Bin) when is_binary(Bin) ->
    case get_value(Bin,X) of
        {found,V,4,_} -> use(right,V,Bin);
        {found,V,6,_} -> use(other,V,Bin);
        {found,_,N,_} -> {error,{number,N}};
        {missing,K,R} -> use(K,R,Bin)
    end;
go([{mode,a},{run,X}],_,Bin) when is_binary(Bin) ->
    case get_value(Bin,X) of
        {found,V,4,_} -> use(right,V,Bin);
        {found,V,6,_} -> use(other,V,Bin);
        {found,_,N,_} -> {error,{number,N}};
        {missing,K,R} -> use(K,R,Bin);
        {lost,K,B,C} -> fail(K,C,B,Bin)
    end;
go(Options,_,B) when is_binary(B) -> {error,{configuration,Options}};
go(_,_,_) -> invalid.
get_value(Bin) -> get(Bin).
get_value(Bin,X) -> get({Bin,X}).
use(X,Y,B) -> {X,Y,B}.
fail(X,Y,Z,B) -> {Z,Y,X,B}.
