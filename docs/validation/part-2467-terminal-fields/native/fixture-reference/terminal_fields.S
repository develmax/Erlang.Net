{module, terminal_fields}.  %% version = 0

{exports, [{defaults,1},{module_info,0},{module_info,1},{pairs,1},{run,1}]}.

{attributes, []}.

{labels, 24}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     6}]}.
    {func_info,{atom,terminal_fields},{atom,run},1}.
  {label,2}.
    {test,is_binary,{f,1},[{x,0}]}.
    {allocate,1,1}.
    {'try',{y,0},{f,3}}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     7}]}.
    {call,1,{f,6}}. % parse/1
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {try_end,{y,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,4},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,throw}]}.
    {test_heap,8,2}.
    {put_tuple2,{x,0},
                {list,[{atom,problem},{atom,bad},{x,1},{atom,undefined}]}}.
    {put_tuple2,{x,0},{list,[{atom,result},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,4}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, parse, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     9}]}.
    {func_info,{atom,terminal_fields},{atom,parse},1}.
  {label,6}.
    {'%',{var_info,{x,0},
                   [{type,{t_bitstring,8,false}},accepts_match_context]}}.
    {bs_start_match4,{atom,no_fail},1,{x,0},{x,0}}.
    {bs_get_position,{x,0},{x,1},1}.
    {bs_match,{f,9},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,2,{literal,[]},8,1,{x,2}}]}}.
    {select_val,{tr,{x,2},{t_integer,{0,255}}},
                {f,9},
                {list,[{integer,0},{f,8},{integer,1},{f,7}]}}.
  {label,7}.
    {bs_match,{f,9},{x,0},{commands,[{ensure_exactly,0}]}}.
    {move,{atom,bad},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     10}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,8}.
    {bs_match,{f,9},{x,0},{commands,[{ensure_exactly,0}]}}.
    {move,{atom,no},{x,1}}.
    {move,nil,{x,2}}.
    {move,{atom,throw},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     9}]}.
    {call_ext_only,3,{extfunc,erlang,raise,3}}.
  {label,9}.
    {bs_set_position,{x,0},{x,1}}.
    {bs_get_tail,{x,0},{x,0},1}.
    return.


{function, defaults, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     12}]}.
    {func_info,{atom,terminal_fields},{atom,defaults},1}.
  {label,11}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,nil,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     14}]}.
    {call,1,{f,14}}. % lookup/1
    {test,is_tagged_tuple,{f,12},[{x,0},2,{atom,ok}]}.
    {test_heap,14,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,item},{atom,left},{x,0},nil]}}.
    {put_tuple2,{x,0},{list,[{atom,item},{atom,right},{x,0},nil]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     17}]}.
    {call_ext_last,2,{extfunc,erlang,'++',2},1}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     14}]}.
    {badmatch,{x,0}}.


{function, lookup, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     18}]}.
    {func_info,{atom,terminal_fields},{atom,lookup},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {bif,get,{f,0},[{atom,lookup}],{x,0}}.
    return.


{function, pairs, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     19}]}.
    {func_info,{atom,terminal_fields},{atom,pairs},1}.
  {label,16}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,15},[{x,2}]}.
    {allocate,2,3}.
    {get_list,{x,2},{y,1},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,19}}. % convert/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[key]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,16}}. % pairs/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_tuple,2,true,
                         #{1 => {t_tuple,2,true,#{1 => {t_atom,[key]}}}}},
                     nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,17}.
    {test,is_nil,{f,15},[{x,0}]}.
    return.


{function, convert, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2467/next-probe/terminal_fields.erl",
                     21}]}.
    {func_info,{atom,terminal_fields},{atom,convert},1}.
  {label,19}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,key},{y,0}]}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,terminal_fields},{atom,module_info},0}.
  {label,21}.
    {move,{atom,terminal_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,terminal_fields},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,terminal_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
