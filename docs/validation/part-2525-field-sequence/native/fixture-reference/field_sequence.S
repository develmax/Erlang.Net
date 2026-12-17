{module, field_sequence}.  %% version = 0

{exports, [{checked,1},
           {module_info,0},
           {module_info,1},
           {other,1},
           {overlap,1},
           {run,1}]}.

{attributes, []}.

{labels, 18}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     3}]}.
    {func_info,{atom,field_sequence},{atom,run},1}.
  {label,2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     4}]}.
    {bif,element,{f,0},[{integer,2},{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[first]}}}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     5}]}.
    {bif,element,{f,0},[{integer,3},{tr,{y,0},{t_tuple,2,false,#{}}}],{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,13}}. % last/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,4,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{atom,header},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, other, 1, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     6}]}.
    {func_info,{atom,field_sequence},{atom,other},1}.
  {label,4}.
    {bif,element,{f,0},[{integer,4},{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[first]}}}}]}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     7}]}.
    {call,1,{f,13}}. % last/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, overlap, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     8}]}.
    {func_info,{atom,field_sequence},{atom,overlap},1}.
  {label,6}.
    {bif,element,{f,0},[{integer,2},{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[first]}}}}]}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     9}]}.
    {call,1,{f,13}}. % last/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, checked, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     10}]}.
    {func_info,{atom,field_sequence},{atom,checked},1}.
  {label,8}.
    {bif,element,{f,0},[{integer,2},{x,0}],{x,1}}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[first]}}}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     11}]}.
    {bif,element,{f,0},[{integer,3},{tr,{y,1},{t_tuple,2,false,#{}}}],{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,13}}. % last/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{y,1},{x,0}]}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,2}.
    return.


{function, first, 1, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     12}]}.
    {func_info,{atom,field_sequence},{atom,first},1}.
  {label,10}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,abort}]}.
    {move,{atom,stop},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,11}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,first},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     13}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,first},{y,0}]}}.
    {deallocate,1}.
    return.


{function, last, 1, 13}.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2525-b/next-probe/field_sequence.erl",
                     14}]}.
    {func_info,{atom,field_sequence},{atom,last},1}.
  {label,13}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,2,0}.
    {put_list,{y,0},nil,{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,field_sequence},{atom,module_info},0}.
  {label,15}.
    {move,{atom,field_sequence},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,field_sequence},{atom,module_info},1}.
  {label,17}.
    {move,{x,0},{x,1}}.
    {move,{atom,field_sequence},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
