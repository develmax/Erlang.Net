{module, branch_consumer}.  %% version = 0

{exports, [{flip,5},{module_info,0},{module_info,1},{repeated,5},{run,5}]}.

{attributes, []}.

{labels, 28}.


{function, run, 5, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     3}]}.
    {func_info,{atom,branch_consumer},{atom,run},5}.
  {label,2}.
    {allocate,4,5}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     4}]}.
    {call_ext,1,{extfunc,lists,last,1}}.
    {select_val,{x,0},{f,6},{list,[{atom,false},{f,4},{atom,true},{f,3}]}}.
  {label,3}.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,3}}.
    {move,{y,3},{x,2}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2},{y,3}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     5}]}.
    {call,4,{f,21}}. % four/4
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {jump,{f,5}}.
  {label,4}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2},{y,3}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     6}]}.
    {call,2,{f,23}}. % two/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     8}]}.
    {call_ext_last,1,{extfunc,lists,reverse,1},4}.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     4}]}.
    {case_end,{x,0}}.


{function, flip, 5, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     9}]}.
    {func_info,{atom,branch_consumer},{atom,flip},5}.
  {label,8}.
    {allocate,4,5}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     10}]}.
    {call_ext,1,{extfunc,lists,last,1}}.
    {select_val,{x,0},{f,12},{list,[{atom,first},{f,10},{atom,second},{f,9}]}}.
  {label,9}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,3}}.
    {move,{y,3},{x,1}}.
    {move,{y,2},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2},{y,3}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     12}]}.
    {call,4,{f,21}}. % four/4
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {jump,{f,11}}.
  {label,10}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2},{y,3}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     11}]}.
    {call,2,{f,23}}. % two/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     14}]}.
    {call_ext_last,1,{extfunc,lists,reverse,1},4}.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     10}]}.
    {case_end,{x,0}}.


{function, repeated, 5, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     15}]}.
    {func_info,{atom,branch_consumer},{atom,repeated},5}.
  {label,14}.
    {allocate,4,5}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     16}]}.
    {call_ext,1,{extfunc,lists,last,1}}.
    {select_val,{x,0},{f,19},{list,[{atom,false},{f,16},{atom,true},{f,15}]}}.
  {label,15}.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,3}}.
    {move,{y,3},{x,2}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     17}]}.
    {call,4,{f,21}}. % four/4
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {jump,{f,17}}.
  {label,16}.
    {move,{y,2},{x,1}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{y,3},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     18}]}.
    {call,2,{f,23}}. % two/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
  {label,17}.
    {test,is_eq_exact,{f,18},[{tr,{x,0},{t_cons,any,nil}},{y,3}]}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     20}]}.
    {call_ext_last,1,{extfunc,lists,reverse,1},4}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     16}]}.
    {badmatch,{x,0}}.
  {label,19}.
    {case_end,{x,0}}.


{function, four, 4, 21}.
  {label,20}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     21}]}.
    {func_info,{atom,branch_consumer},{atom,four},4}.
  {label,21}.
    {test_heap,8,4}.
    {put_list,{x,3},nil,{x,3}}.
    {put_list,{x,2},{x,3},{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,0},{x,1},{x,0}}.
    return.


{function, two, 2, 23}.
  {label,22}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2506/next-probe/branch_consumer.erl",
                     22}]}.
    {func_info,{atom,branch_consumer},{atom,two},2}.
  {label,23}.
    {test_heap,4,2}.
    {put_list,{x,1},nil,{x,1}}.
    {put_list,{x,0},{x,1},{x,0}}.
    return.


{function, module_info, 0, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,branch_consumer},{atom,module_info},0}.
  {label,25}.
    {move,{atom,branch_consumer},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,branch_consumer},{atom,module_info},1}.
  {label,27}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_consumer},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
