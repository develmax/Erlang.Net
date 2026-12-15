-module(slice_rows).
-export([split/2,transform/3,open/3]).
split(B,Offsets) -> cuts(B,0,Offsets).
cuts(B,N,[]) -> [binary:part(B,{N,byte_size(B)-N})];
cuts(B,N,[I|T]) -> [binary:part(B,{N,I-N})|cuts(B,I,T)].
transform(B,Spans,F) when is_function(F,1) -> ranges(B,Spans,F,0).
ranges(B,[],_,N) -> [binary:part(B,{N,byte_size(B)-N})];
ranges(B,[{A,L}|T],F,N) -> [binary:part(B,{N,A-N}),F(binary:part(B,{A,L}))|ranges(B,T,F,A+L)].
open(B,N,[]) -> [binary:part(B,{N,byte_size(B)-N})];
open(B,N,[I|T]) -> [binary:part(B,{N,I-N})|open(B,I,T)].
