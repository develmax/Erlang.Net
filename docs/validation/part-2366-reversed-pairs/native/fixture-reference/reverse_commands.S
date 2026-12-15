{module, reverse_commands}.  %% version = 0

{exports, [{exposed,3},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 28}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     4}]}.
    {func_info,{atom,reverse_commands},{atom,run},2}.
  {label,2}.
    {move,nil,{x,2}}.
    {call_only,3,{f,4}}. % make/3


{function, make, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     5}]}.
    {func_info,{atom,reverse_commands},{atom,make},3}.
  {label,4}.
    {'%',
        {var_info,
            {x,2},
            [{type,
                 {t_list,
                     {t_tuple,2,true,
                         #{1 => {t_integer,{0,127}},
                           2 => {t_bitstring,8,false}}},
                     nil}}]}}.
    {test,is_nonempty_list,{f,6},[{x,1}]}.
    {get_list,{x,1},{x,3},{x,1}}.
    {test,is_tuple,{f,7},[{x,3}]}.
    {test,test_arity,{f,7},[{x,3},2]}.
    {get_tuple_element,{x,3},0,{x,4}}.
    {test,is_integer,{f,7},[{x,4}]}.
    {get_tuple_element,{x,3},1,{x,3}}.
    {test,is_integer,{f,7},[{x,3}]}.
    {test,is_ge,{f,7},[{tr,{x,3},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,5},[{tr,{x,4},{t_integer,any}},{integer,-128}]}.
    {test,is_ge,{f,5},[{integer,127},{tr,{x,4},{t_integer,{-128,'+inf'}}}]}.
    {test,is_ge,{f,5},[{integer,127},{tr,{x,3},{t_integer,{0,'+inf'}}}]}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     7}]}.
    {bs_create_bin,{f,0},
                   5,5,8,
                   {x,4},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<3>>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,4},{t_integer,{-128,127}}},
                          {integer,8},
                          {atom,integer},
                          3,1,nil,
                          {tr,{x,3},{t_integer,{0,127}}},
                          {integer,8}]}}.
    {put_tuple2,{x,3},{list,[{x,3},{x,4}]}}.
    {put_list,{x,3},{x,2},{x,2}}.
    {call_only,3,{f,4}}. % make/3
  {label,5}.
    {move,{atom,limit},{x,0}}.
    return.
  {label,6}.
    {test,is_nil,{f,7},[{x,1}]}.
    {allocate,1,3}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     5}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{x,0},{x,1}}.
    {move,nil,{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,9},1}. % use/3
  {label,7}.
    {move,{atom,invalid},{x,0}}.
    return.


{function, use, 3, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     11}]}.
    {func_info,{atom,reverse_commands},{atom,use},3}.
  {label,9}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_list,
                     {t_tuple,2,true,
                         #{1 => {t_integer,{0,127}},
                           2 => {t_bitstring,8,false}}},
                     nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,12},[{x,1}]}.
    {allocate,4,3}.
    {move,{x,2},{y,2}}.
    {move,{x,0},{y,3}}.
    {get_list,{x,1},{x,0},{y,1}}.
    {get_tuple_element,{x,0},0,{y,0}}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {move,{y,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     13}]}.
    {call,2,{f,19}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[gone]},
         none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[denied]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,none,none,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,#{1 => {t_integer,{0,0}}}}},
                 {{2,{t_integer,{2,2}}},
                  {t_tuple,2,true,#{1 => {t_integer,{2,2}}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,11},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[gone]},
                 none,none,
                 [{{2,{t_atom,[error]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[error]},2 => {t_atom,[denied]}}}},
                  {{2,{t_atom,[ok]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[ok]},
                         2 =>
                             {t_union,none,none,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,#{1 => {t_integer,{0,0}}}}},
                                  {{2,{t_integer,{2,2}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{2,2}}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,10},[{tr,{x,1},{t_integer,{0,2}}},{integer,0}]}.
    {test,is_ne_exact,{f,10},[{tr,{y,0},{t_integer,{0,127}}},{integer,0}]}.
    {test_heap,2,0}.
    {put_list,{atom,short},{y,2},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,3,{f,9},4}. % use/3
  {label,10}.
    {test_heap,2,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},{y,2},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,3,{f,9},4}. % use/3
  {label,11}.
    {deallocate,4}.
    return.
  {label,12}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     11}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,items},{x,0}]}}.
    {deallocate,0}.
    return.


{function, exposed, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     18}]}.
    {func_info,{atom,reverse_commands},{atom,exposed},3}.
  {label,14}.
    {test,is_nonempty_list,{f,17},[{x,1}]}.
    {get_list,{x,1},{x,3},{x,4}}.
    {test,is_tuple,{f,13},[{x,3}]}.
    {test,test_arity,{f,13},[{x,3},2]}.
    {allocate,4,5}.
    {move,{x,4},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,0},{y,3}}.
    {get_tuple_element,{x,3},0,{y,0}}.
    {get_tuple_element,{x,3},1,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     20}]}.
    {call,2,{f,19}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[gone]},
         none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[denied]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,none,none,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,#{1 => {t_integer,{0,0}}}}},
                 {{2,{t_integer,{2,2}}},
                  {t_tuple,2,true,#{1 => {t_integer,{2,2}}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,16},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[gone]},
                 none,none,
                 [{{2,{t_atom,[error]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[error]},2 => {t_atom,[denied]}}}},
                  {{2,{t_atom,[ok]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[ok]},
                         2 =>
                             {t_union,none,none,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,#{1 => {t_integer,{0,0}}}}},
                                  {{2,{t_integer,{2,2}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{2,2}}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,15},[{tr,{x,1},{t_integer,{0,2}}},{integer,0}]}.
    {test,is_ne_exact,{f,15},[{y,0},{integer,0}]}.
    {test_heap,2,0}.
    {put_list,{atom,short},{y,2},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,3,{f,14},4}. % exposed/3
  {label,15}.
    {test_heap,2,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},{y,2},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,3,{f,14},4}. % exposed/3
  {label,16}.
    {deallocate,4}.
    return.
  {label,17}.
    {test,is_nil,{f,13},[{x,1}]}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     18}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,items},{x,0}]}}.
    {deallocate,0}.
    return.


{function, ask, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2366/reverse_commands.erl",
                     25}]}.
    {func_info,{atom,reverse_commands},{atom,ask},2}.
  {label,19}.
    {select_val,{x,0},
                {f,23},
                {list,[{atom,a},{f,22},{atom,b},{f,21},{atom,c},{f,20}]}}.
  {label,20}.
    {move,{literal,{error,denied}},{x,0}}.
    return.
  {label,21}.
    {test_heap,6,2}.
    {put_tuple2,{x,0},{list,[{integer,2},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,22}.
    {test_heap,6,2}.
    {put_tuple2,{x,0},{list,[{integer,0},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,23}.
    {move,{atom,gone},{x,0}}.
    return.


{function, module_info, 0, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,reverse_commands},{atom,module_info},0}.
  {label,25}.
    {move,{atom,reverse_commands},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,reverse_commands},{atom,module_info},1}.
  {label,27}.
    {move,{x,0},{x,1}}.
    {move,{atom,reverse_commands},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
