-module(pattern_matrix).
-export([choose/1, limit/1, split/1, owner/1, nested/1, both/2, overlap/1, reject/1, free/1, tuple/1, tag/1, same/1, exception/1]).
choose({route,A}) when is_atom(A) -> {kind,A};
choose({route,B}) when is_integer(B), B < 7 -> {n,B * 5};
choose({route,C}) -> {rest,C};
choose(_) -> invalid.
limit({box,_,A}) when is_integer(A), A >= -8, A < 126 -> A + 2;
limit({box,_,B}) -> B;
limit(_) -> invalid.
split({a,X}) when is_integer(X) -> X;
split({b,Y}) -> Y;
split({a,Z}) -> {third,Z};
split(_) -> invalid.
owner({row,A}) when is_integer(A) -> A;
owner(Whole={row,_}) -> Whole;
owner(_) -> invalid.
nested({row,{a,X}}) when is_float(X) -> X;
nested({row,{a,Y}}) -> {rest,Y};
nested(_) -> invalid.
both(Kind,{row,A}) when is_integer(A), A > 0 -> {Kind,A - 1};
both(Kind,{row,B}) -> {B,Kind};
both(_,_) -> invalid.
overlap({row,A}) when is_integer(A) -> {int,A};
overlap(Arg) when is_tuple(Arg) -> {whole,Arg};
overlap({row,B}) -> {rest,B};
overlap(_) -> invalid.
reject({row,A}) when is_atom(A) -> A;
reject({row,B}) when is_integer(B) -> B.
free({row,A}) when A > 13 -> A + 1;
free({row,B}) -> B;
free(_) -> invalid.
tuple({A,B}) when is_integer(B) -> {A,B+1};
tuple({_,C}) -> {rest,C};
tuple(_) -> invalid.
tag({left,A}) when is_integer(A) -> {int,A};
tag({right,B}) -> {rest,B};
tag(_) -> invalid.
same({item,A,A}) when is_integer(A) -> A;
same({item,_,B}) -> {other,B};
same(_) -> invalid.
exception({data,A}) when is_integer(A), 50 div A > 0 -> 80 div A;
exception({data,B}) -> {rest,B};
exception(_) -> invalid.
