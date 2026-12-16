-module(binary_fields).
-export([run/1,word/1,plain/1,sized/1,again/1]).
run(B) ->
 begin
  P=bit_size(B) band 7,
  <<_:P,H:3/binary,T/bitstring>>=B,
  V=binary_to_list(H),
  {V,T}
 end.
word(B) ->
 P=bit_size(B) band 7,
 <<_:P,H:2/unsigned-unit:8,T/bitstring>>=B,
 {H,T}.
plain(B) ->
 <<H:2/binary,T/bitstring>>=B,
 V=binary_to_list(H),
 {V,T}.
sized(B) ->
 <<N:3,T/bitstring>>=B,
 Size=N+2,
 P=bit_size(T) band 7,
 <<_:P,H:Size/binary,R/bitstring>>=T,
 V=binary_to_list(H),
 {V,R}.
again(B) ->
 P=bit_size(B) band 7,
 <<_:P,H:2/binary,T/bitstring>>=B,
 V=binary_to_list(H),
 {V,T,B}.
