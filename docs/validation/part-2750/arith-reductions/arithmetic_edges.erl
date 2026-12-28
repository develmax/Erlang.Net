%% Arithmetic paths with observable guards, exceptions and direct shifts.
-module(arithmetic_edges).
-export([run/1,worker/4,shift/3]).

run(Mode) -> cases(Mode,inputs(Mode),0,[]).

large(N) -> (1 bsl (64*N-1)) + 13.

inputs(guards) ->
    B=large(15),
    D=large(31),
    Top=(1 bsl 59)-1,
    Bottom=-(1 bsl 59),
    [{7,3,2,0},{Top,2,-Top,0},{Bottom,-1,-1,0},{-1,Bottom,-1,0},
     {Top,1,1,0},{Top,0,D,0},{0,D,Top,0},{1,D,B,0},{B,0,D,0},
     {B,1,0,0},{B,-1,B,0},{D,B,-B,0},{B,D,B,0},{-D,-B,0,0},
     {1,2,B,0},{-1,D,D,0}];
inputs(shift_mirror) ->
    Huge=large(3),
    [{A,0,0,S} || A <- [1,-1,3,-3,0,large(17),-large(31)],
                 S <- [-2048,-128,-65,-64,-63,-60,-59,-58,-1,0,1,57,58,59,60,63,64,65,128,Huge]];
inputs(exceptions) ->
    Huge=large(3),
    [{A,0,invalid,S} || A <- [0,1,-1,large(15)], S <- [Huge,-Huge,4194880,-4194880,invalid]];
inputs(spec) ->
    [{A,B,0,0} || {A,B} <- [{5,2},{large(15),-3},{large(64),large(16)},{-large(32),large(31)}]].

operations(guards) -> [base,guard_first,guard_last,body_first,body_last];
operations(shift_mirror) -> [base,right,{binary,'bsr'}];
operations(exceptions) ->
    [base,guard_first,guard_last,fail_div,fail_rem,fail_mul,fail_left,fail_right];
operations(spec) -> [base,match_multiply,match_divide,match_not].

shift(A,B,left) -> A bsl B;
shift(A,B,right) -> A bsr B.

cases(_,[],_,Acc) -> Acc;
cases(Mode,[Inputs|Rest],N,Acc) ->
    {Pid,Mon} = spawn_opt(?MODULE,worker,[self(),N,Inputs,operations(Mode)],
                          [monitor,{min_heap_size,17731}]),
    Row = receive
              {Pid,Answer} -> Answer;
              {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
          after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,N}) end,
    cases(Mode,Rest,N+1,[Row|Acc]).

worker(Parent,N,{A,B,C,S},Operations) ->
    {heap_size,17731}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Rows=measure(Operations,A,B,C,S,[]),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    {heap_size,17731}=process_info(self(),heap_size),
    Parent ! {self(),{N,Rows}}.

measure([],_,_,_,_,Acc) -> Acc;
measure([Op|Ops],A,B,C,S,Acc) ->
    {reductions,Start}=process_info(self(),reductions),
    Value = case Op of
        base -> A;
        guard_first -> if A*B+C > 0 -> positive; true -> other end;
        guard_last -> if C+A*B > 0 -> positive; true -> other end;
        body_first -> A*B+C;
        body_last -> C+A*B;
        right -> A bsr S;
        {binary,F} -> erlang:apply(erlang,F,[A,S]);
        fail_div -> try A div B catch error:RD -> {error,RD} end;
        fail_rem -> try A rem B catch error:RR -> {error,RR} end;
        fail_mul -> try A*C catch error:RM -> {error,RM} end;
        fail_left -> try A bsl S catch error:RL -> {error,RL} end;
        fail_right -> try A bsr S catch error:RS -> {error,RS} end;
        match_multiply -> erlang:match_spec_test(A,[{'$1',[],[{'*','$1',B}]}],table);
        match_divide -> erlang:match_spec_test(A,[{'$1',[],[{'div','$1',B}]}],table);
        match_not -> erlang:match_spec_test(A,[{'$1',[],[{'bnot','$1'}]}],table)
    end,
    {reductions,Stop}=process_info(self(),reductions),
    measure(Ops,A,B,C,S,[{Op,Stop-Start,Value}|Acc]).
