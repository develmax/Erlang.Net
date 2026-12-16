-module(row_projection).
-export([pair/2, copy/2, saved/2, trans/2, guarded/2, closed/2, repeated/2, early/2, middle/2, both/2, single/2, prefix/2, last/2, values/2]).
-record(pair,{first,last}).
-record(row,{a,b,c,d,tag=blank}).
pair(#pair{first=A,last=B},S) -> #pair{first=op(A,S),last=op(B,S)}.
copy(#row{a=A,b=B,c=C,d=D},S) -> #row{a=op(A,S),b=op(B,S),c=op(C,S),d=op(D,S)}.
saved(#row{a=A,b=B,c=C,d=D},S) ->
    Fourth = op(D,S),
    #row{a=op(A,S),b=op(B,S),c=op(C,S),d=Fourth}.
trans(#row{a=A,b=B,c=C,d=D},S) ->
    #row{a=op(A,S),b=op(B,S),c=op(C,S),d=use(D,S,A)}.
guarded(#pair{first=A,last=B},S) when is_list(B) -> #pair{first=op(A,S),last=op(B,S)}.
closed(Input,S) when is_record(Input,row) ->
    #row{a=A,b=B,c=C,d=D}=Input,
    R1=op(A,S),R2=op(B,S),R3=op(C,S),R4=op(D,S),
    #row{a=R1,b=R2,c=R3,d=R4}.
repeated(#pair{first=A,last=A},S) -> #pair{first=op(A,S),last=op(A,S)}.
op({bad,Why},_) -> exit(Why);
op(V,S) -> {S,V}.
use(D,S,A) -> {D,S,A}.
early(#row{a=A,b=B,c=C,d=D},S) ->
    Kind = case C of closed -> closed; open -> open; locked -> locked end,
    #row{a=op(A,S),b=op(B,S),c=Kind,d=op(D,S)}.
middle(#row{a=A,b=B,c=C,d=D},S) ->
    #row{a=op(A,S),b=use(B,S,A),c=op(C,S),d=op(D,S)}.
both(#row{a=A,b=B,c=C,d=D},S) ->
    Kind = case C of closed -> closed; open -> open; locked -> locked end,
    #row{a=op(A,S),b=op(B,S),c=Kind,d=none}.
single(#pair{last=B},S) -> #pair{last=op(B,S)}.
prefix(#row{a=A,b=B,c=C,d=D},S) ->
    X = op(A,S),
    Y = case B of none -> none; _ -> op(B,S) end,
    Z = case C of here -> here; there -> there; missing -> missing end,
    W = case D of none -> none; _ -> op(D,S) end,
    #row{a=X,b=Y,c=Z,d=W}.
last(#pair{first=A,last=B},S) ->
    #pair{first=op(A,S),last=use(B,[],S)}.
values({K,V},S) ->
    case K of start -> {start,op(V,S)}; done -> {done,constant(V,S)} end.
constant(_,_) -> ok.
