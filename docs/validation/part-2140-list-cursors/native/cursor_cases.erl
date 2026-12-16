-module(cursor_cases).
-export([offset/1,adjust/1,rank/1,probe/1,pack/1,project/1,check/1,open/1]).
offset(N)->?MODULE:adjust(N+2)-1.
adjust(N)->N.
rank(N)->case ?MODULE:probe(4) of V when V=<2->{first,offset(N)};V when V=<5->{second,offset(N)};V when V=<7->third;_->unknown end.
probe(N)->N.
pack(L)->[ {probe(3),0} || _ <- L ].
project(L)->[V || {_,V} <- lists:sort(pairs(L))].
pairs([H|T])->[{H,H}|pairs(T)];
pairs([])->[].
check(N)->decode(offset(N)).
decode(I)->case binary_to_term(<<131,97,I:8>>) of stop->stop; A->case hd(atom_to_list(A)) of 36 when I>0->decode(I-1);36->stop;_->A end end.
open(L)->[V || {_,V} <- lists:sort(mixed(L))].
mixed([H|T])->[{H,H},H|mixed(T)];
mixed([])->[].
