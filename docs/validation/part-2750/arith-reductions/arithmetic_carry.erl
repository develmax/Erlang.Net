%% Negative powers at digit edges, carries, signs and repeated operands.
-module(arithmetic_carry).
-export([run/1,worker/4]).

run(Mode) -> cases(Mode,inputs(Mode),0,[]).

inputs(power) ->
    [{-(1 bsl Bit),B,3,65} || Bit <- [59,60,63,64,128,832,896,960,1024,1984,2048],
                             B <- [(1 bsl 448)-3,-((1 bsl 448)-3)]];
inputs(carry) ->
    [{A,B,C,S} || Bit <- [59,64,960,1024,2048], P <- [1 bsl Bit],
                  {A,B,C,S} <- [{P-1,1,-P,1},{-P,-1,1,-1},{-P-1,1,P,63},
                               {-P+1,-1,-P,64},{-P-3,P+3,P,65},{P-3,-P+3,-P,127}]];
inputs(alias) ->
    [{A,A,-A,1} || Bit <- [59,60,64,960,1024,2048], P <- [1 bsl Bit], A <- [-P,P-1,-P-3]].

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
