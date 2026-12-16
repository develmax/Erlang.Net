-module(lookup_cases).
-export([list/1,other/1,identity/1,decode/1,closed/1,open/1,escape/0]).
list(L)->lists:sort([{K,decode(if N =< 4->N;true->N-4 end)}
              || {{key,K},N} <- identity(L), is_atom(K) andalso K =/= hidden, not (N =< 4)]).
other(L)->lists:sort([{K,decode(if N =< 6->N;true->N-4 end)}
              || {{key,K},N} <- identity(L), is_atom(K) andalso K =/= hidden, not (N =< 4)]).
identity(L)->L.
decode(N)->N.
closed(X)->rank(X-1).
rank(1)->a;
rank(2)->b;
rank(3)->c.
open(X)->escaped(X-1).
escaped(1)->a;
escaped(2)->b;
escaped(3)->c.
escape()->fun escaped/1.
