{module, indexed_packets}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 27}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",4}]}.
    {func_info,{atom,indexed_packets},{atom,run},2}.
  {label,2}.
    {move,nil,{x,3}}.
    {move,{integer,2},{x,2}}.
    {call_only,4,{f,4}}. % collect/4


{function, collect, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",5}]}.
    {func_info,{atom,indexed_packets},{atom,collect},4}.
  {label,4}.
    {'%',{var_info,{x,2},[{type,{t_integer,{2,'+inf'}}}]}}.
    {'%',{var_info,{x,3},[{type,{t_list,{t_bitstring,8,false},nil}}]}}.
    {test,is_nonempty_list,{f,9},[{x,1}]}.
    {get_list,{x,1},{x,4},{x,1}}.
    {test,is_tuple,{f,10},[{x,4}]}.
    {test,test_arity,{f,10},[{x,4},2]}.
    {get_tuple_element,{x,4},0,{x,5}}.
    {test,is_integer,{f,10},[{x,5}]}.
    {test,is_ge,{f,8},[{tr,{x,5},{t_integer,any}},{integer,-128}]}.
    {test,is_ge,{f,8},[{integer,127},{tr,{x,5},{t_integer,{-128,'+inf'}}}]}.
    {get_tuple_element,{x,4},1,{x,4}}.
    {test,is_binary,{f,5},[{x,4}]}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",8}]}.
    {gc_bif,'+',{f,0},6,[{tr,{x,2},{t_integer,{2,'+inf'}}},{integer,2}],{x,2}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2367/indexed_packets.erl",8}]}.
    {bs_create_bin,{f,0},
                   2,6,8,
                   {x,4},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"\t">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,5},{t_integer,{-128,127}}},
                          {integer,8},
                          {atom,binary},
                          3,8,nil,
                          {tr,{x,4},{t_bitstring,8,false}},
                          {atom,all}]}}.
    {put_list,{x,4},{x,3},{x,3}}.
    {call_only,4,{f,4}}. % collect/4
  {label,5}.
    {allocate,6,6}.
    {move,{x,5},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,3},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,0},{y,4}}.
    {'try',{y,5},{f,6}}.
    {move,{x,4},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     10}]}.
    {call_ext,1,{extfunc,erlang,iolist_to_binary,1}}.
    {try_end,{y,5}}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     11}]}.
    {gc_bif,'+',{f,0},1,[{tr,{y,3},{t_integer,{2,'+inf'}}},{integer,2}],{x,1}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     11}]}.
    {bs_create_bin,{f,0},
                   2,2,8,
                   {x,0},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"\t">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{y,0},{t_integer,{-128,127}}},
                          {integer,8},
                          {atom,binary},
                          3,8,nil,
                          {tr,{x,0},{t_bitstring,8,false}},
                          {atom,all}]}}.
    {put_list,{x,0},{y,2},{x,3}}.
    {move,{x,1},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,4},{x,0}}.
    {call_last,4,{f,4},6}. % collect/4
  {label,6}.
    {try_case,{y,5}}.
    {test,is_eq_exact,
          {f,7},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,1}]}}.
    {deallocate,6}.
    return.
  {label,7}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,8}.
    {test_heap,6,3}.
    {put_tuple2,{x,0},{list,[{x,2},{atom,bounds}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    return.
  {label,9}.
    {test,is_nil,{f,10},[{x,1}]}.
    {allocate,1,4}.
    {move,{x,0},{y,0}}.
    {move,{x,3},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2367/indexed_packets.erl",5}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{x,0},{x,1}}.
    {move,{integer,3},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,12},1}. % send/3
  {label,10}.
    {move,{atom,invalid},{x,0}}.
    return.


{function, send, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     16}]}.
    {func_info,{atom,indexed_packets},{atom,send},3}.
  {label,12}.
    {'%',{var_info,{x,1},[{type,{t_list,{t_bitstring,8,false},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{3,'+inf'}}}]}}.
    {test,is_nonempty_list,{f,15},[{x,1}]}.
    {allocate,3,3}.
    {move,{x,2},{y,1}}.
    {move,{x,0},{y,2}}.
    {get_list,{x,1},{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     18}]}.
    {call,2,{f,18}}. % submit/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[stopped]},
                     none,none,
                     [{{2,{t_atom,[failed]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[failed]},
                             2 => {t_atom,[badarg,rejected]}}}},
                      {{2,{t_atom,[sent]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[sent]},
                             2 => {t_bitstring,8,false}}}}],
                     none,none}}]}}.
    {test,is_tuple,
          {f,16},
          [{tr,{x,0},
               {t_union,{t_atom,[stopped]},
                        none,none,
                        [{{2,{t_atom,[failed]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[failed]},
                                     2 => {t_atom,[badarg,rejected]}}}},
                         {{2,{t_atom,[sent]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[sent]},
                                     2 => {t_bitstring,8,false}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,13},[{x,1},{atom,sent}]}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     19}]}.
    {gc_bif,'+',{f,0},0,[{tr,{y,1},{t_integer,{3,'+inf'}}},{integer,2}],{x,2}}.
    {move,{y,0},{x,1}}.
    {move,{y,2},{x,0}}.
    {call_last,3,{f,12},3}. % send/3
  {label,13}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_eq_exact,
          {f,14},
          [{tr,{x,1},{t_atom,[badarg,rejected]}},{atom,badarg}]}.
    {deallocate,3}.
    return.
  {label,14}.
    {test_heap,6,0}.
    {put_tuple2,{x,0},{list,[{y,1},{atom,rejected}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,15}.
    {move,{atom,done},{x,0}}.
    return.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     18}]}.
    {case_end,{atom,stopped}}.


{function, submit, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2367/indexed_packets.erl",
                     23}]}.
    {func_info,{atom,indexed_packets},{atom,submit},2}.
  {label,18}.
    {'%',{var_info,{x,1},
                   [{type,{t_bitstring,8,false}},accepts_match_context]}}.
    {bs_start_match4,{atom,no_fail},2,{x,1},{x,1}}.
    {bs_get_position,{x,1},{x,2},2}.
    {bs_match,{f,21},
              {x,1},
              {commands,[{ensure_at_least,16,1},
                         {integer,3,{literal,[]},16,1,{x,3}}]}}.
    {select_val,{tr,{x,3},{t_integer,{0,65535}}},
                {f,21},
                {list,[{integer,2305},{f,20},{integer,2306},{f,19}]}}.
  {label,19}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,a}]}.
    {move,{literal,{failed,rejected}},{x,0}}.
    return.
  {label,20}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,a}]}.
    {move,{literal,{failed,badarg}},{x,0}}.
    return.
  {label,21}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,a}]}.
    {bs_set_position,{x,1},{x,2}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,sent},{x,0}]}}.
    return.
  {label,22}.
    {move,{atom,stopped},{x,0}}.
    return.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,indexed_packets},{atom,module_info},0}.
  {label,24}.
    {move,{atom,indexed_packets},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,indexed_packets},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,indexed_packets},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
