{module, mapped_spine}.  %% version = 0

{exports, [{compact,1},{module_info,0},{module_info,1},{run,2},{simple,2}]}.

{attributes, []}.

{labels, 27}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     3}]}.
    {func_info,{atom,mapped_spine},{atom,run},2}.
  {label,2}.
    {call_only,2,{f,24}}. % '-run/2-lc$^0/1-0-'/2


{function, simple, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     4}]}.
    {func_info,{atom,mapped_spine},{atom,simple},2}.
  {label,4}.
    {call_only,2,{f,20}}. % '-simple/2-lc$^0/1-0-'/2


{function, compact, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     5}]}.
    {func_info,{atom,mapped_spine},{atom,compact},1}.
  {label,6}.
    {move,nil,{x,1}}.
    {call_only,2,{f,8}}. % compact/2


{function, compact, 2, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     6}]}.
    {func_info,{atom,mapped_spine},{atom,compact},2}.
  {label,8}.
    {'%',{var_info,{x,1},[{type,nil}]}}.
    {call_only,2,{f,16}}. % '-compact/2-lc$^0/1-0-'/2


{function, pair, 2, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     7}]}.
    {func_info,{atom,mapped_spine},{atom,pair},2}.
  {label,10}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{y,1},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,mapped_spine},{atom,module_info},0}.
  {label,12}.
    {move,{atom,mapped_spine},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,mapped_spine},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,mapped_spine},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-compact/2-lc$^0/1-0-', 2, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     6}]}.
    {func_info,{atom,mapped_spine},{atom,'-compact/2-lc$^0/1-0-'},2}.
  {label,16}.
    {'%',{var_info,{x,1},[{type,nil}]}}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {allocate,1,2}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,2,{f,10}}. % pair/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,0},{x,0}}.
    {move,nil,{x,1}}.
    {call,2,{f,16}}. % '-compact/2-lc$^0/1-0-'/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_cons,
                         {t_union,none,
                             {t_cons,{t_atom,[sep]},nil},
                             none,
                             {t_tuple,2,true,#{}},
                             none,none},
                         nil},
                     nil}}]}}.
    {test_heap,6,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{literal,[sep]},{x,1},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {test,is_nil,{f,18},[{x,0}]}.
    return.
  {label,18}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-simple/2-lc$^0/1-0-', 2, 20}.
  {label,19}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     4}]}.
    {func_info,{atom,mapped_spine},{atom,'-simple/2-lc$^0/1-0-'},2}.
  {label,20}.
    {test,is_nonempty_list,{f,21},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,2,{f,10}}. % pair/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,20}}. % '-simple/2-lc$^0/1-0-'/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_cons,
                         {t_union,
                             {t_atom,[sep]},
                             none,none,
                             {t_tuple,2,true,#{}},
                             none,none},
                         nil},
                     nil}}]}}.
    {test_heap,6,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{atom,sep},{x,1},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,21}.
    {test,is_nil,{f,22},[{x,0}]}.
    return.
  {label,22}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/2-lc$^0/1-0-', 2, 24}.
  {label,23}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2518/next-probe/mapped_spine.erl",
                     3}]}.
    {func_info,{atom,mapped_spine},{atom,'-run/2-lc$^0/1-0-'},2}.
  {label,24}.
    {test,is_nonempty_list,{f,25},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,2,{f,10}}. % pair/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,0},{x,0}}.
    {move,{y,1},{x,1}}.
    {call,2,{f,24}}. % '-run/2-lc$^0/1-0-'/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_cons,
                         {t_union,none,
                             {t_cons,
                                 {t_union,
                                     {t_atom,[tag]},
                                     {t_cons,any,any},
                                     none,none,none,none},
                                 nil},
                             none,
                             {t_tuple,2,true,#{}},
                             none,none},
                         nil},
                     nil}}]}}.
    {test_heap,12,1}.
    {put_list,{atom,prefix},{y,1},{x,1}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_list,{y,0},nil,{x,2}}.
    {put_list,{atom,tag},{x,1},{x,1}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,25}.
    {test,is_nil,{f,26},[{x,0}]}.
    return.
  {label,26}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
