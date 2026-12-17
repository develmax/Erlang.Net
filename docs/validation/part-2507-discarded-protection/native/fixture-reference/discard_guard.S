{module, discard_guard}.  %% version = 0

{exports, [{fresh,2},
           {module_info,0},
           {module_info,1},
           {plain,1},
           {run,2},
           {unknown,2},
           {used,1}]}.

{attributes, []}.

{labels, 25}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     4}]}.
    {func_info,{atom,discard_guard},{atom,run},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},4,{atom,box}]}.
    {allocate,2,2}.
    {get_tuple_element,{x,1},1,{y,0}}.
    {'try',{y,1},{f,3}}.
    {get_tuple_element,{x,1},3,{x,0}}.
    {move,{literal,[a,b]},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     5}]}.
    {call_ext,2,{extfunc,lists,nth,2}}.
    {try_end,{y,1}}.
    {jump,{f,4}}.
  {label,3}.
    {try_case,{y,1}}.
  {label,4}.
    {move,{y,0},{x,0}}.
    {trim,2,0}.
    {line,[{scope,[0,1]},
           {location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     6}]}.
    {call,1,{f,6}}. % save/1
    {call_last,0,{f,8},0}. % finish/0


{function, save, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     8}]}.
    {func_info,{atom,discard_guard},{atom,save},1}.
  {label,6}.
    {move,{x,0},{x,1}}.
    {move,{atom,saved},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, finish, 0, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     9}]}.
    {func_info,{atom,discard_guard},{atom,finish},0}.
  {label,8}.
    {move,nil,{x,0}}.
    return.


{function, used, 1, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     10}]}.
    {func_info,{atom,discard_guard},{atom,used},1}.
  {label,10}.
    {allocate,1,1}.
    {'catch',{y,0},{f,11}}.
    {call_ext,1,{extfunc,lists,last,1}}.
  {label,11}.
    {catch_end,{y,0}}.
    {deallocate,1}.
    return.


{function, plain, 1, 13}.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     11}]}.
    {func_info,{atom,discard_guard},{atom,plain},1}.
  {label,13}.
    {allocate,1,1}.
    {'try',{y,0},{f,14}}.
    {call_ext,1,{extfunc,lists,last,1}}.
    {try_end,{y,0}}.
    {jump,{f,15}}.
  {label,14}.
    {try_case,{y,0}}.
  {label,15}.
    {move,{atom,done},{x,0}}.
    {deallocate,1}.
    return.


{function, fresh, 2, 17}.
  {label,16}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     12}]}.
    {func_info,{atom,discard_guard},{atom,fresh},2}.
  {label,17}.
    {allocate_heap,3,8,2}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {put_tuple2,{y,0},{list,[{atom,box},{y,2},{x,0},{atom,undefined}]}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     14}]}.
    {call,1,{f,6}}. % save/1
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     15}]}.
    {call,1,{f,6}}. % save/1
    {move,{x,0},{y,1}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     16}]}.
    {call,1,{f,6}}. % save/1
    {test_heap,8,0}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,0},
                       {t_tuple,4,true,
                                #{1 => {t_atom,[box]},
                                  3 => {t_tuple,2,true,#{}},
                                  4 => {t_atom,[undefined]}}}},
                   {x,0},
                   {list,[4,{y,1}]}}.
    {put_tuple2,{x,0},{list,[{y,2},{x,0}]}}.
    {deallocate,3}.
    return.


{function, unknown, 2, 19}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     18}]}.
    {func_info,{atom,discard_guard},{atom,unknown},2}.
  {label,19}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     19}]}.
    {call,1,{f,6}}. % save/1
    {test,is_tagged_tuple,{f,20},[{y,0},4,{atom,box}]}.
    {test_heap,8,0}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,0},{t_tuple,4,true,#{1 => {t_atom,[box]}}}},
                   {x,0},
                   {list,[4,{y,1}]}}.
    {put_tuple2,{x,0},{list,[{y,1},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,20}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2507/record-probe/discard_guard.erl",
                     20}]}.
    {badrecord,{y,0}}.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,discard_guard},{atom,module_info},0}.
  {label,22}.
    {move,{atom,discard_guard},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,discard_guard},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,discard_guard},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
