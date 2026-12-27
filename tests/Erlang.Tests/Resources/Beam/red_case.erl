-module(red_case).
-export([run/1,measure/2,inc/1]).

run({Op,N}) ->
    {reductions,A}=process_info(self(),reductions),
    R=measure(Op,N),
    {reductions,B}=process_info(self(),reductions),
    {B-A,R};
run(straight) ->
    {reductions,A}=process_info(self(),reductions),
    {reductions,B}=process_info(self(),reductions),
    {B-A};
run(arithmetic) ->
    {reductions,A}=process_info(self(),reductions),
    X=A+1,Y=(X+2)*3,
    {reductions,B}=process_info(self(),reductions),
    {B-A,Y-3*A};
run(straight_put) ->
    {reductions,A}=process_info(self(),reductions),
    X=put(one,1),
    {reductions,B}=process_info(self(),reductions),
    {B-A,X};
run(straight_send) ->
    {reductions,A}=process_info(self(),reductions),
    X=self() ! hello,
    {reductions,B}=process_info(self(),reductions),
    {B-A,X};
run(straight_receive) ->
    self() ! hello,
    {reductions,A}=process_info(self(),reductions),
    X=receive hello -> yes after 0 -> no end,
    {reductions,B}=process_info(self(),reductions),
    {B-A,X};
run(straight_pid) ->
    {reductions,A}=process_info(self(),reductions),
    X=is_pid(self()),
    {reductions,B}=process_info(self(),reductions),
    {B-A,X}.

inc(I) -> I+1.
measure(_,0) -> 0;
measure(simple,N) -> measure(simple,N-1);
measure(rec,N) -> 1+measure(rec,N-1);
measure(inc,N) -> inc(measure(inc,N-1));
measure(external,N) -> ?MODULE:inc(measure(external,N-1));
measure(guard,N) when is_integer(N), N rem 2 =:= 1 -> measure(guard,N-1);
measure(guard,N) when is_integer(N) -> measure(guard,N-1);
measure(native,N) -> put(value,N), measure(native,N-1);
measure(info,N) -> process_info(self(),status), measure(info,N-1);
measure(ignored,N) -> is_process_alive(self()), measure(ignored,N-1);
measure(send,N) -> self() ! hello, measure(send,N-1);
measure(matched,N) -> self() ! hello, receive hello -> measure(matched,N-1) end;
measure(timeout,N) -> receive hello -> exit(unexpected) after 0 -> measure(timeout,N-1) end;
measure(closure,N) -> F=fun inc/1, F(measure(closure,N-1)).
