%% Measure one instruction or exported operation between two self observations.
-module(arithmetic_work).
-export([run/1,worker/4]).

run(Mode) -> cases(Mode,inputs(Mode),0,[]).

inputs(small) ->
    Top = (1 bsl 59)-1,
    Bottom = -(1 bsl 59),
    [{7,3,2,1},{Top,3,-1,1},{Bottom,-1,1,1},{-1,Bottom,4,0},
     {0,1,3,1},{0,-1,-4,59},{1,1,0,59},{-1,3,2,59}];
inputs(identity) ->
    B = large(15),
    [{B,1,2,1},{B,-1,2,1},{1,B,2,2},{-1,B,2,2},{0,B,2,0},
     {B,B,-B,64},{B,-B,1,64},{-B,-B,0,1},{B-1,B,1,1},{-B-1,B,2,1}];
inputs(zero) ->
    B = large(16),
    [{B,0,2,0},{-B,0,2,0},{0,0,2,0}];
inputs(shifts) ->
    B = large(16),
    [{B,3,1,S} || S <- [-1100,-1024,-960,-129,-128,-127,-64,-63,-1,0,1,63,64,65,127,128,129,1024]]
    ++ [{A,1,1,S} || A <- [1,7,-1,-7,0], S <- [-64,-1,0,1,57,58,59,60,64,1024]];
inputs(cap) ->
    [{large(A),large(B),7,1} || {A,B} <- [{249,256},{250,256},{251,256},{256,256},{401,200},{510,255}]];
inputs(Mode) ->
    [{A,B,3,65} || N <- [1,2,3,4,7,8,13,14,15,16,17,29,30,31,32,33,47,48,63,64,96],
                 {A,B} <- [operands(Mode,large(N),large((N+1) div 2))]].

large(N) -> (1 bsl (64*N-1)) + 13.
operands(positive,A,B) -> {A,B-2};
operands(negative,A,B) -> {-A,B-2};
operands(reverse,A,B) -> {B-2,-A};
operands(big_small,A,_) -> {A,3};
operands(small_big,A,_) -> {3,A};
operands(even_size,A,_) -> {A,A-1}.

operations(zero) ->
    [base,add,sub,mul,bitand_op,bitor_op,bitxor_op,left,right,mul_add,add_mul,
     {binary,'+'},{binary,'-'},{binary,'*'},{binary,'band'},{binary,'bor'},{binary,'bxor'}];
operations(shifts) -> [base,left,right,{binary,'bsl'},{binary,'bsr'}];
operations(cap) -> [base,mul,mul_add,divide,remainder,div_rem,{binary,'*'},{binary,'div'}];
operations(_) ->
    [base,add,sub,mul,divide,remainder,bitand_op,bitor_op,bitxor_op,bitnot_op,negate,positive_sign,
     left,right,mul_add,add_mul,div_rem,rem_div,
     {binary,'+'},{binary,'-'},{binary,'*'},{binary,'div'},{binary,'rem'},
     {binary,'band'},{binary,'bor'},{binary,'bxor'},{binary,'bsl'},{binary,'bsr'},
     {unary,'bnot'},{unary,'-'},{unary,'+'}].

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
        add -> A+B;
        sub -> A-B;
        mul -> A*B;
        divide -> A div B;
        remainder -> A rem B;
        bitand_op -> A band B;
        bitor_op -> A bor B;
        bitxor_op -> A bxor B;
        bitnot_op -> bnot A;
        negate -> -A;
        positive_sign -> +A;
        left -> A bsl S;
        right -> A bsr S;
        mul_add -> A*B+C;
        add_mul -> C+A*B;
        div_rem -> {A div B,A rem B};
        rem_div -> {A rem B,A div B};
        {binary,Shift} when Shift=:='bsl';Shift=:='bsr' -> erlang:apply(erlang,Shift,[A,S]);
        {binary,F} -> erlang:apply(erlang,F,[A,B]);
        {unary,F} -> erlang:apply(erlang,F,[A])
    end,
    {reductions,Stop}=process_info(self(),reductions),
    measure(Ops,A,B,C,S,[{Op,Stop-Start,Value}|Acc]).
