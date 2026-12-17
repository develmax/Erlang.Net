{module, length_arms}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 21}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     3}]}.
    {func_info,{atom,length_arms},{atom,run},1}.
  {label,2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     4}]}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {test,is_ge,
          {f,3},
          [{integer,2},{tr,{x,1},{t_integer,{0,288230376151711743}}}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     6}]}.
    {call,1,{f,16}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,4,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{atom,small},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {test,is_ge,
          {f,4},
          [{integer,15},{tr,{x,1},{t_integer,{3,288230376151711743}}}]}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     8}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,integer},
                          0,1,nil,
                          {integer,5},
                          {integer,4},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{3,15}}},
                          {integer,4}]}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,19}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,4,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{atom,other},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,14},0,0,{x,2},{list,[]}}.
    {'%',{var_info,{x,2},
                   [{fun_type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_only,3,{f,8}}. % send/3


{function, pack, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     15}]}.
    {func_info,{atom,length_arms},{atom,pack},1}.
  {label,6}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0}]}}.
    return.


{function, send, 3, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     16}]}.
    {func_info,{atom,length_arms},{atom,send},3}.
  {label,8}.
    {'%',{var_info,{x,0},
                   [{type,{t_fun,1,
                                 {'-run/1-fun-2-',1},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,any,nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{16,288230376151711743}}}]}}.
    {bif,hd,{f,0},[{tr,{x,1},{t_list,any,nil}}],{x,0}}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {call,1,{f,14}}. % '-run/1-fun-2-'/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,length_arms},{atom,module_info},0}.
  {label,10}.
    {move,{atom,length_arms},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,length_arms},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,length_arms},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-fun-2-', 1, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     11}]}.
    {func_info,{atom,length_arms},{atom,'-run/1-fun-2-'},1}.
  {label,14}.
    {call_only,1,{f,6}}. % pack/1


{function, '-run/1-lc$^0/1-0-', 1, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     6}]}.
    {func_info,{atom,length_arms},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,16}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,6}}. % pack/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,16}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    return.


{function, '-run/1-lc$^1/1-1-', 1, 19}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2516/next-probe/length_arms.erl",
                     8}]}.
    {func_info,{atom,length_arms},{atom,'-run/1-lc$^1/1-1-'},1}.
  {label,19}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,6}}. % pack/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,19}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,20}.
    return.
