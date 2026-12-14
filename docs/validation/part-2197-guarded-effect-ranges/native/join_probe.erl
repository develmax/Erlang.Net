-module(join_probe).
-export([compare/0, change/1, repair/0, open/0, variable/1]).
compare() -> compare_entry(fixed).
compare_entry(K) ->
    case {lookup(size),current()} of
        {X,X} -> equal(K);
        {A,B} ->
            observe(A,B),
            change_entry(K,A,B),
            finish()
    end.
lookup(size) -> get({?MODULE,size}).
current() -> {4,2}.
equal(K) -> {same,K}.
observe(throw,_) -> throw(observed);
observe(_,_) -> ignored.

change(Value) -> change_entry(fixed,ignored,Value).
change_entry(K,_,V) ->
    record_event(start,"checking",[V]),
    _ = case probe() of
        {retry,{pending,_}} ->
            _ = repair_entry(K),
            _ = probe();
        _ -> ok
    end,
    case decide(K,V) of
        pass -> record_event(done,"success",[]);
        {problem,{small,_,_}} ->
            record_event(done,"specific",[]),
            disable();
        {problem,Reason} ->
            record_event(done,"other",[Reason]),
            disable()
    end,
    _ = cleanup(fixed),
    complete.
decide(fixed,{4,2}) -> pass;
decide(fixed,V) -> V.
record_event(start,_,[stop]) -> throw(early);
record_event(done,"other",[R]) -> throw({reported,R});
record_event(_,_,_) -> ignored.
disable() -> throw(disabled).
probe() -> get({?MODULE,probe}).

repair() -> repair_entry(fixed).
repair_entry(K) ->
    case probe() of
        {changed,fixed,{good,G},{bad,B}} -> report(fixed,G,B);
        _ -> ignored
    end,
    _ = cleanup(K),
    finish().
report(fixed,G,B) -> throw({fields,G,B}).
cleanup(fixed) -> ok;
cleanup(other) -> throw(other).
finish() -> ended.

open() -> open_entry(fixed).
open_entry(K) ->
    case probe() of
        {failed,R} -> handle(R), ignore(), [];
        _ -> _ = cleanup(K), finish()
    end.
handle(stop) -> throw(stopped);
handle(_) -> ok.
ignore() -> ok.
variable(K) ->
    case probe() of
        {failed,R} -> handle(R), ignore(), [];
        _ -> _ = cleanup(K), finish()
    end.
