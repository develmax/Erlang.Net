-module(optional_lengths).
-export([encode/2]).
encode(Row,Tags) ->
    {_,I,J,K,L}=Row,
    {X,A}=case I of none -> {<<>>,0}; _ -> enum(I,[{a,1},{b,2}],[1]) end,
    {Y,B}=encode_one(J,[]),
    {Z,C}=case K of none -> {<<>>,0}; _ -> encode_one(K,[2]) end,
    {W,D}=case L of none -> {<<>>,0}; _ -> encode_one(L,[]) end,
    Data=[X,Y,Z,W],
    Len=A+B+C+D,
    finish(Tags,Data,Len).
enum(V,Names,_) -> {V,length(Names)}.
encode_one(V,_) -> {V,byte_size(V)}.
finish(Tags,Data,Len) -> {Tags,Data,Len}.
