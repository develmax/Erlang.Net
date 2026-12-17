{module, loop_lines}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,2},{run,2}]}.

{attributes, []}.

{labels, 29}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     3}]}.
    {func_info,{atom,loop_lines},{atom,run},2}.
  {label,2}.
    {test_heap,4,2}.
    {put_list,{x,1},nil,{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {call_only,2,{f,4}}. % choose/2


{function, choose, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     4}]}.
    {func_info,{atom,loop_lines},{atom,choose},2}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,nil}}]}}.
    {select_val,{x,0},{f,3},{list,[{atom,false},{f,6},{atom,true},{f,5}]}}.
  {label,5}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,24}}. % '-choose/2-lc$^0/1-0-'/1
  {label,6}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,27}}. % '-choose/2-lc$^1/1-1-'/1


{function, open, 2, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     10}]}.
    {func_info,{atom,loop_lines},{atom,open},2}.
  {label,8}.
    {select_val,{x,0},{f,7},{list,[{atom,false},{f,10},{atom,true},{f,9}]}}.
  {label,9}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,16}}. % '-open/2-lc$^0/1-0-'/1
  {label,10}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,20}}. % '-open/2-lc$^1/1-1-'/1


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,loop_lines},{atom,module_info},0}.
  {label,12}.
    {move,{atom,loop_lines},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,loop_lines},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,loop_lines},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-open/2-lc$^0/1-0-', 1, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     12}]}.
    {func_info,{atom,loop_lines},{atom,'-open/2-lc$^0/1-0-'},1}.
  {label,16}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     11}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     12}]}.
    {call,1,{f,16}}. % '-open/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,any,nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {test,is_nil,{f,18},[{x,0}]}.
    return.
  {label,18}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-open/2-lc$^1/1-1-', 1, 20}.
  {label,19}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     15}]}.
    {func_info,{atom,loop_lines},{atom,'-open/2-lc$^1/1-1-'},1}.
  {label,20}.
    {test,is_nonempty_list,{f,21},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     14}]}.
    {call_ext,1,{extfunc,lists,sort,1}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     15}]}.
    {call,1,{f,20}}. % '-open/2-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,any,nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,21}.
    {test,is_nil,{f,22},[{x,0}]}.
    return.
  {label,22}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-choose/2-lc$^0/1-0-', 1, 24}.
  {label,23}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     6}]}.
    {func_info,{atom,loop_lines},{atom,'-choose/2-lc$^0/1-0-'},1}.
  {label,24}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,25},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     5}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     6}]}.
    {call,1,{f,24}}. % '-choose/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,any,nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,25}.
    return.


{function, '-choose/2-lc$^1/1-1-', 1, 27}.
  {label,26}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     9}]}.
    {func_info,{atom,loop_lines},{atom,'-choose/2-lc$^1/1-1-'},1}.
  {label,27}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,28},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     8}]}.
    {call_ext,1,{extfunc,lists,sort,1}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2523/next-probe/loop_lines.erl",
                     9}]}.
    {call,1,{f,27}}. % '-choose/2-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,any,nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,28}.
    return.
