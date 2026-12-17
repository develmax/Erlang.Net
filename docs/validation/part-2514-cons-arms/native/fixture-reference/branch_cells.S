{module, branch_cells}.  %% version = 0

{exports, [{fixed,1},
           {module_info,0},
           {module_info,1},
           {plain,2},
           {run,2},
           {simple,2}]}.

{attributes, []}.

{labels, 25}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     3}]}.
    {func_info,{atom,branch_cells},{atom,run},2}.
  {label,2}.
    {test,is_nonempty_list,{f,4},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_nil,{f,3},[{x,0}]}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     4}]}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     5}]}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,20}}. % second/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    {test,is_tagged_tuple,{f,1},[{x,0},2,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,2}}. % run/2


{function, simple, 2, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     6}]}.
    {func_info,{atom,branch_cells},{atom,simple},2}.
  {label,6}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     7}]}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,20}}. % second/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,7}.
    {test,is_tagged_tuple,{f,5},[{x,0},2,{atom,box}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,6}}. % simple/2


{function, fixed, 1, 9}.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     8}]}.
    {func_info,{atom,branch_cells},{atom,fixed},1}.
  {label,9}.
    {move,nil,{x,1}}.
    {call_only,2,{f,11}}. % run_fixed/2


{function, run_fixed, 2, 11}.
  {label,10}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     9}]}.
    {func_info,{atom,branch_cells},{atom,run_fixed},2}.
  {label,11}.
    {'%',{var_info,{x,1},[{type,nil}]}}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_nil,{f,12},[{x,0}]}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     10}]}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    {deallocate,0}.
    return.
  {label,12}.
    {allocate,1,3}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     11}]}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,0},{x,0}}.
    {move,nil,{x,1}}.
    {call,2,{f,20}}. % second/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,13}.
    {test,is_tagged_tuple,{f,10},[{x,0},2,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,11}}. % run_fixed/2


{function, plain, 2, 15}.
  {label,14}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     12}]}.
    {func_info,{atom,branch_cells},{atom,plain},2}.
  {label,15}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_nil,{f,16},[{x,0}]}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    {deallocate,0}.
    return.
  {label,16}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     13}]}.
    {call,2,{f,18}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,20}}. % second/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, first, 2, 18}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     14}]}.
    {func_info,{atom,branch_cells},{atom,first},2}.
  {label,18}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{atom,first},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, second, 2, 20}.
  {label,19}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2514/next-probe/branch_cells.erl",
                     15}]}.
    {func_info,{atom,branch_cells},{atom,second},2}.
  {label,20}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{atom,second},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,branch_cells},{atom,module_info},0}.
  {label,22}.
    {move,{atom,branch_cells},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,branch_cells},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_cells},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
