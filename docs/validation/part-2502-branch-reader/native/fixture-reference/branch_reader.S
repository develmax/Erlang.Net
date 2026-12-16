{module, branch_reader}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 15}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     4}]}.
    {func_info,{atom,branch_reader},{atom,run},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},4,{atom,state}]}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     5}]}.
    {call,1,{f,8}}. % ready/1
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,true}]}.
    {test_heap,8,0}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,1},{t_tuple,4,true,#{1 => {t_atom,[state]}}}},
                   {x,0},
                   {list,[4,{atom,true}]}}.
    {put_tuple2,{x,0},{list,[{atom,stop},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,3}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,14},0,0,{y,0},{list,[]}}.
    {get_tuple_element,{y,1},2,{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     8}]}.
    {call_ext,1,{extfunc,queue,to_list,1}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {call_ext,2,{extfunc,lists,foreach,2}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     9}]}.
    {call_ext,0,{extfunc,queue,new,0}}.
    {test_heap,8,1}.
    {update_record,{atom,copy},
                   4,
                   {tr,{y,0},{t_tuple,4,true,#{1 => {t_atom,[state]}}}},
                   {x,0},
                   {list,[3,{x,0},4,{atom,true}]}}.
    {put_tuple2,{x,0},{list,[{atom,wait},{x,0}]}}.
    {deallocate,1}.
    return.


{function, keep, 1, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     11}]}.
    {func_info,{atom,branch_reader},{atom,keep},1}.
  {label,5}.
    {test,is_tagged_tuple,{f,4},[{x,0},4,{atom,state}]}.
    {allocate,1,1}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     12}]}.
    {call,1,{f,8}}. % ready/1
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,true}]}.
    {move,nil,{x,0}}.
    {deallocate,1}.
    return.
  {label,6}.
    {move,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     14}]}.
    {call_ext_last,1,{extfunc,queue,to_list,1},1}.


{function, ready, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     16}]}.
    {func_info,{atom,branch_reader},{atom,ready},1}.
  {label,8}.
    {bif,'=:=',{f,0},[{x,0},{atom,done}],{x,0}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,branch_reader},{atom,module_info},0}.
  {label,10}.
    {move,{atom,branch_reader},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,branch_reader},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_reader},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-fun-0-', 1, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2502/next-probe/branch_reader.erl",
                     8}]}.
    {func_info,{atom,branch_reader},{atom,'-run/1-fun-0-'},1}.
  {label,14}.
    {test,is_tuple,{f,13},[{x,0}]}.
    {test,test_arity,{f,13},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.
