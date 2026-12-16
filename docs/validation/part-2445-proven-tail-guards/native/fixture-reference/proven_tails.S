{module, proven_tails}.  %% version = 0

{exports, [{combine,1},
           {escaped,0},
           {mixed,2},
           {module_info,0},
           {module_info,1},
           {public,2},
           {run,1}]}.

{attributes, []}.

{labels, 32}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     3}]}.
    {func_info,{atom,proven_tails},{atom,run},1}.
  {label,2}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,6},1,[{x,0}],{x,1}}.
    {bs_get_position,{x,1},{x,0},2}.
    {bs_match,{f,5},
              {x,1},
              {commands,[{ensure_at_least,8,1},
                         {integer,2,{literal,[]},8,1,{x,2}}]}}.
    {select_val,{tr,{x,2},{t_integer,{0,255}}},
                {f,5},
                {list,[{integer,1},{f,4},{integer,2},{f,3}]}}.
  {label,3}.
    {bs_match,{f,5},
              {x,1},
              {commands,[{ensure_at_least,0,8},{get_tail,2,8,{x,0}}]}}.
    {move,{literal,[b,c]},{x,1}}.
    {call_only,2,{f,8}}. % forward/2
  {label,4}.
    {bs_match,{f,5},
              {x,1},
              {commands,[{ensure_at_least,0,8},{get_tail,2,8,{x,0}}]}}.
    {move,{literal,[a]},{x,1}}.
    {call_only,2,{f,8}}. % forward/2
  {label,5}.
    {bs_set_position,{x,1},{x,0}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     4}]}.
    {case_end,{x,0}}.
  {label,6}.
    {case_end,{x,0}}.


{function, forward, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     8}]}.
    {func_info,{atom,proven_tails},{atom,forward},2}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_atom,[a,b,c]},nil}}]}}.
    {move,nil,{x,2}}.
    {call_only,3,{f,10}}. % pack/3


{function, pack, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     9}]}.
    {func_info,{atom,proven_tails},{atom,pack},3}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,any,any}}]}}.
    {'%',{var_info,{x,2},[{type,nil}]}}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},nil]}}.
    return.


{function, combine, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     10}]}.
    {func_info,{atom,proven_tails},{atom,combine},1}.
  {label,12}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     11}]}.
    {call,1,{f,14}}. % make/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {move,nil,{x,1}}.
    {call_last,2,{f,17},0}. % rev/2


{function, make, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     13}]}.
    {func_info,{atom,proven_tails},{atom,make},1}.
  {label,14}.
    {test,is_nonempty_list,{f,15},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     14}]}.
    {call,1,{f,14}}. % make/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,15}.
    {test,is_nil,{f,13},[{x,0}]}.
    return.


{function, rev, 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     15}]}.
    {func_info,{atom,proven_tails},{atom,rev},2}.
  {label,17}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {'%',{var_info,{x,1},[{type,nil}]}}.
    {call_ext_only,2,{extfunc,lists,reverse,2}}.


{function, mixed, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     16}]}.
    {func_info,{atom,proven_tails},{atom,mixed},2}.
  {label,19}.
    {call_only,2,{f,21}}. % uncertain/2


{function, uncertain, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     17}]}.
    {func_info,{atom,proven_tails},{atom,uncertain},2}.
  {label,21}.
    {test,is_binary,{f,20},[{x,0}]}.
    {test,is_list,{f,20},[{x,1}]}.
    {move,nil,{x,2}}.
    {call_only,3,{f,10}}. % pack/3


{function, public, 2, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     18}]}.
    {func_info,{atom,proven_tails},{atom,public},2}.
  {label,23}.
    {test,is_binary,{f,22},[{x,0}]}.
    {test,is_list,{f,22},[{x,1}]}.
    {move,nil,{x,2}}.
    {call_only,3,{f,10}}. % pack/3


{function, escaped, 0, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     19}]}.
    {func_info,{atom,proven_tails},{atom,escaped},0}.
  {label,25}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,27},0,0,{x,0},{list,[]}}.
    {'%',
        {var_info,
            {x,0},
            [{fun_type,
                 {t_tuple,3,true,
                     #{1 => {t_bitstring,8,false},
                       2 => {t_list,any,any},
                       3 => nil}}}]}}.
    return.


{function, private, 2, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2445/next-probe/proven_tails.erl",
                     20}]}.
    {func_info,{atom,proven_tails},{atom,private},2}.
  {label,27}.
    {test,is_binary,{f,26},[{x,0}]}.
    {test,is_list,{f,26},[{x,1}]}.
    {move,nil,{x,2}}.
    {call_only,3,{f,10}}. % pack/3


{function, module_info, 0, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,proven_tails},{atom,module_info},0}.
  {label,29}.
    {move,{atom,proven_tails},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 31}.
  {label,30}.
    {line,[]}.
    {func_info,{atom,proven_tails},{atom,module_info},1}.
  {label,31}.
    {move,{x,0},{x,1}}.
    {move,{atom,proven_tails},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
