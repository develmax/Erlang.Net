{module, counted_pairs}.  %% version = 0

{exports, [{checked,2},{module_info,0},{module_info,1},{run,2},{untyped,2}]}.

{attributes, []}.

{labels, 26}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     3}]}.
    {func_info,{atom,counted_pairs},{atom,run},2}.
  {label,2}.
    {test,is_integer,{f,1},[{x,0}]}.
    {move,nil,{x,2}}.
    {call_only,3,{f,4}}. % collect/3


{function, collect, 3, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     4}]}.
    {func_info,{atom,counted_pairs},{atom,collect},3}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_integer,any}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,any,nil}}]}}.
    {test,is_eq_exact,{f,5},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.
  {label,5}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     6}]}.
    {call,1,{f,7}}. % take/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     7}]}.
    {gc_bif,'-',{f,0},1,[{tr,{y,1},{t_integer,any}},{integer,1}],{x,1}}.
    {test_heap,2,2}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {put_list,{x,2},{y,0},{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_last,3,{f,4},2}. % collect/3


{function, take, 1, 7}.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     8}]}.
    {func_info,{atom,counted_pairs},{atom,take},1}.
  {label,7}.
    {test,is_nonempty_list,{f,6},[{x,0}]}.
    {test_heap,3,1}.
    {get_list,{x,0},{x,1},{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.


{function, untyped, 2, 9}.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     9}]}.
    {func_info,{atom,counted_pairs},{atom,untyped},2}.
  {label,9}.
    {move,nil,{x,2}}.
    {call_only,3,{f,11}}. % repeat/3


{function, repeat, 3, 11}.
  {label,10}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     10}]}.
    {func_info,{atom,counted_pairs},{atom,repeat},3}.
  {label,11}.
    {'%',{var_info,{x,2},[{type,{t_list,any,nil}}]}}.
    {test,is_eq_exact,{f,12},[{x,0},{integer,0}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.
  {label,12}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     12}]}.
    {call,1,{f,7}}. % take/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     13}]}.
    {gc_bif,'-',{f,0},1,[{y,1},{integer,1}],{x,1}}.
    {test_heap,2,2}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {put_list,{x,2},{y,0},{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_last,3,{f,11},2}. % repeat/3


{function, checked, 2, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     14}]}.
    {func_info,{atom,counted_pairs},{atom,checked},2}.
  {label,14}.
    {test,is_integer,{f,13},[{x,0}]}.
    {move,nil,{x,2}}.
    {call_only,3,{f,16}}. % examine/3


{function, examine, 3, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     15}]}.
    {func_info,{atom,counted_pairs},{atom,examine},3}.
  {label,16}.
    {'%',{var_info,{x,0},[{type,{t_integer,any}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,any,nil}}]}}.
    {test,is_eq_exact,{f,17},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.
  {label,17}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     17}]}.
    {call,1,{f,20}}. % maybe_take/1
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[empty]},
                                   none,none,
                                   {t_tuple,2,true,#{}},
                                   none,none}}]}}.
    {test,is_tuple,
          {f,18},
          [{tr,{x,0},
               {t_union,{t_atom,[empty]},
                        none,none,
                        {t_tuple,2,true,#{}},
                        none,none}}]}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     18}]}.
    {gc_bif,'-',{f,0},1,[{tr,{y,1},{t_integer,any}},{integer,1}],{x,1}}.
    {test_heap,2,2}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {put_list,{x,2},{y,0},{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_last,3,{f,16},2}. % examine/3
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     17}]}.
    {badmatch,{atom,empty}}.


{function, maybe_take, 1, 20}.
  {label,19}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2510/next-probe/counted_pairs.erl",
                     19}]}.
    {func_info,{atom,counted_pairs},{atom,maybe_take},1}.
  {label,20}.
    {test,is_nonempty_list,{f,21},[{x,0}]}.
    {test_heap,3,1}.
    {get_list,{x,0},{x,1},{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.
  {label,21}.
    {test,is_nil,{f,19},[{x,0}]}.
    {move,{atom,empty},{x,0}}.
    return.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,counted_pairs},{atom,module_info},0}.
  {label,23}.
    {move,{atom,counted_pairs},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,counted_pairs},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,counted_pairs},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
