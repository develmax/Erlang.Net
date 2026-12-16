{module, mode_scans}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,3},{run,1}]}.

{attributes, []}.

{labels, 33}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     3}]}.
    {func_info,{atom,mode_scans},{atom,run},1}.
  {label,2}.
    {test,is_binary,{f,1},[{x,0}]}.
    {move,{literal,[raw,shift]},{x,1}}.
    {call_only,2,{f,4}}. % start/2


{function, start, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     4}]}.
    {func_info,{atom,mode_scans},{atom,start},2}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_atom,[raw,shift]},nil}}]}}.
    {move,nil,{x,2}}.
    {call_only,3,{f,6}}. % scan/3


{function, scan, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     5}]}.
    {func_info,{atom,mode_scans},{atom,scan},3}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_atom,[raw,shift]},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,{t_list,{t_integer,any},nil},nil}}]}}.
    {test,is_eq_exact,{f,7},[{tr,{x,0},{t_bitstring,8,false}},{literal,<<>>}]}.
    {move,{x,2},{x,0}}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.
  {label,7}.
    {allocate,3,3}.
    {move,{x,2},{y,2}}.
    {get_list,{x,1},{y,1},{y,0}}.
    {move,nil,{x,2}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     7}]}.
    {call,3,{f,10}}. % read/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_list,{t_integer,any},nil},
                                     2 => {t_bitstring,8,false}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_nil,{f,8},[{tr,{y,0},{t_list,{t_atom,[raw,shift]},nil}}]}.
    {test_heap,4,2}.
    {put_list,{y,1},nil,{x,2}}.
    {put_list,{x,1},{y,2},{x,1}}.
    {swap,{x,1},{x,2}}.
    {call_last,3,{f,6},3}. % scan/3
  {label,8}.
    {test_heap,2,2}.
    {put_list,{x,1},{y,2},{x,2}}.
    {move,{y,0},{x,1}}.
    {call_last,3,{f,6},3}. % scan/3


{function, read, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     11}]}.
    {func_info,{atom,mode_scans},{atom,read},3}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_bs_matchable,8}},accepts_match_context]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[raw,shift]}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,{t_integer,any},nil}}]}}.
    {bs_start_match4,{atom,no_fail},3,{x,0},{x,0}}.
    {bs_match,{f,15},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,3,{literal,[]},8,1,{x,3}}]}}.
    {test,is_eq_exact,{f,11},[{tr,{x,3},{t_integer,{0,255}}},{integer,0}]}.
    {allocate,1,3}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     12}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {bs_get_tail,{y,0},{x,1},1}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.
  {label,11}.
    {test,is_eq_exact,{f,12},[{tr,{x,1},{t_atom,[raw,shift]}},{atom,raw}]}.
    {test_heap,2,4}.
    {put_list,{x,3},{x,2},{x,2}}.
    {move,{atom,raw},{x,1}}.
    {call_only,3,{f,10}}. % read/3
  {label,12}.
    {test,is_ge,{f,13},[{tr,{x,3},{t_integer,{1,255}}},{integer,48}]}.
    {test,is_ge,{f,13},[{integer,57},{tr,{x,3},{t_integer,{48,255}}}]}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     15}]}.
    {gc_bif,'-',{f,0},4,[{tr,{x,3},{t_integer,{48,57}}},{integer,48}],{x,1}}.
    {jump,{f,14}}.
  {label,13}.
    {move,{x,3},{x,1}}.
  {label,14}.
    {test_heap,2,3}.
    {put_list,{x,1},{x,2},{x,2}}.
    {move,{atom,shift},{x,1}}.
    {call_only,3,{f,10}}. % read/3
  {label,15}.
    {move,{atom,incomplete},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     18}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, open, 3, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     19}]}.
    {func_info,{atom,mode_scans},{atom,open},3}.
  {label,17}.
    {test,is_eq_exact,{f,18},[{x,0},{literal,<<>>}]}.
    {move,{x,2},{x,0}}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.
  {label,18}.
    {test,is_nonempty_list,{f,16},[{x,1}]}.
    {allocate,3,3}.
    {move,{x,2},{y,2}}.
    {get_list,{x,1},{y,1},{y,0}}.
    {move,nil,{x,2}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     21}]}.
    {call,3,{f,21}}. % take/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_list,{t_integer,any},nil},
                                     2 => {t_bitstring,8,false}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_nil,{f,19},[{y,0}]}.
    {test_heap,4,2}.
    {put_list,{y,1},nil,{x,2}}.
    {put_list,{x,1},{y,2},{x,1}}.
    {swap,{x,1},{x,2}}.
    {call_last,3,{f,17},3}. % open/3
  {label,19}.
    {test_heap,2,2}.
    {put_list,{x,1},{y,2},{x,2}}.
    {move,{y,0},{x,1}}.
    {call_last,3,{f,17},3}. % open/3


{function, take, 3, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     25}]}.
    {func_info,{atom,mode_scans},{atom,take},3}.
  {label,21}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {'%',{var_info,{x,2},[{type,{t_list,{t_integer,any},nil}}]}}.
    {test,bs_start_match3,{f,20},3,[{x,0}],{x,3}}.
    {bs_get_position,{x,3},{x,0},4}.
    {bs_match,{f,26},
              {x,3},
              {commands,[{ensure_at_least,8,8},
                         {integer,4,{literal,[]},8,1,{x,0}}]}}.
    {test,is_eq_exact,{f,22},[{tr,{x,0},{t_integer,{0,255}}},{integer,0}]}.
    {allocate,1,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     26}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {bs_get_tail,{y,0},{x,1},1}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.
  {label,22}.
    {select_val,{x,1},{f,28},{list,[{atom,raw},{f,25},{atom,shift},{f,23}]}}.
  {label,23}.
    {test,is_ge,{f,24},[{tr,{x,0},{t_integer,{1,255}}},{integer,48}]}.
    {test,is_ge,{f,24},[{integer,57},{tr,{x,0},{t_integer,{48,255}}}]}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     29}]}.
    {gc_bif,'-',{f,0},4,[{tr,{x,0},{t_integer,{48,57}}},{integer,48}],{x,0}}.
  {label,24}.
    {test_heap,2,4}.
    {put_list,{x,0},{x,2},{x,2}}.
    {move,{atom,shift},{x,1}}.
    {move,{x,3},{x,0}}.
    {call_only,3,{f,21}}. % take/3
  {label,25}.
    {test_heap,2,4}.
    {put_list,{x,0},{x,2},{x,2}}.
    {move,{atom,raw},{x,1}}.
    {move,{x,3},{x,0}}.
    {call_only,3,{f,21}}. % take/3
  {label,26}.
    {bs_set_position,{x,3},{x,0}}.
    {bs_match,{f,27},{x,3},{commands,[{ensure_exactly,0}]}}.
    {move,{atom,incomplete},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     32}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.
  {label,27}.
    {bs_get_tail,{x,3},{x,0},4}.
    {jump,{f,20}}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2470/next-probe/mode_scans.erl",
                     26}]}.
    if_end.


{function, module_info, 0, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,mode_scans},{atom,module_info},0}.
  {label,30}.
    {move,{atom,mode_scans},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 32}.
  {label,31}.
    {line,[]}.
    {func_info,{atom,mode_scans},{atom,module_info},1}.
  {label,32}.
    {move,{x,0},{x,1}}.
    {move,{atom,mode_scans},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
