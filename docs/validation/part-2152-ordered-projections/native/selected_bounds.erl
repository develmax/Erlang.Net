-module(selected_bounds).
-export([fixed/2,open/3,feed/2,free/2]).
fixed(Start,End) -> bound(Start,End,6*7).
bound(Start,End,S) when Start+S =< End -> S;
bound(Start,End,_) -> End-Start+1.
open(Start,End,S) when Start+S =< End -> S;
open(Start,End,_) -> End-Start+1.
feed(K,V) -> size_of(K,[V]).
size_of(K,Values) -> finish(K,Values,length(Values)).
free(K,Values) -> finish(K,Values,length(Values)).
finish(K,V,N) -> {K,V,N}.
