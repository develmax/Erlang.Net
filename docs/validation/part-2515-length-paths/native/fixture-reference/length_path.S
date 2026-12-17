{module, length_path}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{other_path,2},{run,1},{wrapped,1}]}.

{attributes, []}.

{labels, 30}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     3}]}.
    {func_info,{atom,length_path},{atom,run},1}.
  {label,2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     4}]}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {test,is_ge,
          {f,3},
          [{integer,2},{tr,{x,1},{t_integer,{0,288230376151711743}}}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     5}]}.
    {call,1,{f,28}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,4,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{atom,small},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     6}]}.
    {call,1,{f,25}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,4,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{atom,large},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, other_path, 2, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     8}]}.
    {func_info,{atom,length_path},{atom,other_path},2}.
  {label,5}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,true}]}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     9}]}.
    {gc_bif,length,{f,0},2,[{x,1}],{x,0}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    return.
  {label,6}.
    {allocate,0,2}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     10}]}.
    {call,1,{f,21}}. % '-other_path/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,other},{x,0},{x,0}}.
    {deallocate,0}.
    return.


{function, wrapped, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     12}]}.
    {func_info,{atom,length_path},{atom,wrapped},1}.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     13}]}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     14}]}.
    {call,1,{f,18}}. % '-wrapped/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,12},1}. % send/2


{function, pack, 1, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     15}]}.
    {func_info,{atom,length_path},{atom,pack},1}.
  {label,10}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0}]}}.
    return.


{function, send, 2, 12}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     16}]}.
    {func_info,{atom,length_path},{atom,send},2}.
  {label,12}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,288230376151711743}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,length_path},{atom,module_info},0}.
  {label,14}.
    {move,{atom,length_path},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,length_path},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,length_path},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-wrapped/1-lc$^0/1-0-', 1, 18}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     14}]}.
    {func_info,{atom,length_path},{atom,'-wrapped/1-lc$^0/1-0-'},1}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,10}}. % pack/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,18}}. % '-wrapped/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,19}.
    return.


{function, '-other_path/2-lc$^0/1-0-', 1, 21}.
  {label,20}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     10}]}.
    {func_info,{atom,length_path},{atom,'-other_path/2-lc$^0/1-0-'},1}.
  {label,21}.
    {test,is_nonempty_list,{f,22},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,10}}. % pack/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,21}}. % '-other_path/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,22}.
    {test,is_nil,{f,23},[{x,0}]}.
    return.
  {label,23}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^1/1-1-', 1, 25}.
  {label,24}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     6}]}.
    {func_info,{atom,length_path},{atom,'-run/1-lc$^1/1-1-'},1}.
  {label,25}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,26},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,10}}. % pack/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,25}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,26}.
    return.


{function, '-run/1-lc$^0/1-0-', 1, 28}.
  {label,27}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2515/next-length/length_path.erl",
                     5}]}.
    {func_info,{atom,length_path},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,28}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,29},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,10}}. % pack/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,28}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,29}.
    return.
