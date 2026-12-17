{module, bounded_events}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 18}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     3}]}.
    {func_info,{atom,bounded_events},{atom,run},1}.
  {label,2}.
    {move,{literal,#{missing => 0,space => 2,values => []}},{x,1}}.
    {call_only,2,{f,4}}. % scan/2


{function, scan, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     4}]}.
    {func_info,{atom,bounded_events},{atom,scan},2}.
  {label,4}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_map,
                     {t_atom,[missing,space,values]},
                     {t_union,none,
                         {t_list,any,
                             {t_union,none,nil,
                                 {t_integer,any},
                                 none,none,none}},
                         {t_integer,any},
                         none,none,none}}}]}}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {allocate,1,2}.
    {get_list,{x,0},{x,0},{y,0}}.
    {swap,{x,0},{x,1}}.
    {call,2,{f,7}}. % insert/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_map,
                     {t_atom,[missing,space,values]},
                     {t_union,none,
                         {t_list,any,
                             {t_union,none,nil,
                                 {t_integer,any},
                                 none,none,none}},
                         {t_integer,any},
                         none,none,none}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,4},1}. % scan/2
  {label,5}.
    {test,is_nil,{f,3},[{x,0}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,10}}. % finish/1


{function, insert, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     6}]}.
    {func_info,{atom,bounded_events},{atom,insert},2}.
  {label,7}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_map,
                     {t_atom,[missing,space,values]},
                     {t_union,none,
                         {t_list,any,
                             {t_union,none,nil,
                                 {t_integer,any},
                                 none,none,none}},
                         {t_integer,any},
                         none,none,none}}}]}}.
    {get_map_elements,
        {f,6},
        {tr,{x,0},
            {t_map,
                {t_atom,[missing,space,values]},
                {t_union,none,
                    {t_list,any,
                        {t_union,none,nil,{t_integer,any},none,none,none}},
                    {t_integer,any},
                    none,none,none}}},
        {list,[{atom,space},{x,2}]}}.
    {test,is_eq_exact,
        {f,8},
        [{tr,{x,2},
             {t_union,none,
                 {t_list,any,
                     {t_union,none,nil,{t_integer,any},none,none,none}},
                 {t_integer,any},
                 none,none,none}},
         {integer,0}]}.
    {get_map_elements,
        {f,8},
        {tr,{x,0},
            {t_map,
                {t_atom,[missing,space,values]},
                {t_union,none,
                    {t_list,any,
                        {t_union,none,nil,{t_integer,any},none,none,none}},
                    {t_integer,any},
                    none,none,none}}},
        {list,[{atom,missing},{x,3}]}}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     7}]}.
    {gc_bif,'+',
        {f,0},
        4,
        [{tr,{x,3},
             {t_union,none,
                 {t_list,any,
                     {t_union,none,nil,{t_integer,any},none,none,none}},
                 {t_integer,any},
                 none,none,none}},
         {integer,1}],
        {x,1}}.
    {put_map_assoc,{f,0},{x,0},{x,0},2,{list,[{atom,missing},{x,1}]}}.
    return.
  {label,8}.
    {get_map_elements,
        {f,6},
        {tr,{x,0},
            {t_map,
                {t_atom,[missing,space,values]},
                {t_union,none,
                    {t_list,any,
                        {t_union,none,nil,{t_integer,any},none,none,none}},
                    {t_integer,any},
                    none,none,none}}},
        {list,[{atom,values},{x,3}]}}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     9}]}.
    {gc_bif,'-',
        {f,0},
        4,
        [{tr,{x,2},
             {t_union,none,
                 {t_list,any,
                     {t_union,none,nil,{t_integer,any},none,none,none}},
                 {t_integer,any},
                 none,none,none}},
         {integer,1}],
        {x,2}}.
    {test_heap,2,4}.
    {put_list,{x,1},{x,3},{x,1}}.
    {put_map_assoc,{f,0},
                   {x,0},
                   {x,0},
                   3,
                   {list,[{atom,space},{x,2},{atom,values},{x,1}]}}.
    return.


{function, finish, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     10}]}.
    {func_info,{atom,bounded_events},{atom,finish},1}.
  {label,10}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_map,
                     {t_atom,[missing,space,values]},
                     {t_union,none,
                         {t_list,any,
                             {t_union,none,nil,
                                 {t_integer,any},
                                 none,none,none}},
                         {t_integer,any},
                         none,none,none}}}]}}.
    {get_map_elements,
        {f,9},
        {tr,{x,0},
            {t_map,
                {t_atom,[missing,space,values]},
                {t_union,none,
                    {t_list,any,
                        {t_union,none,nil,{t_integer,any},none,none,none}},
                    {t_integer,any},
                    none,none,none}}},
        {list,[{atom,values},{x,2},{atom,missing},{x,1}]}}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,12}}. % lost/1
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_list,
         {t_map,
          {t_atom,[extra,kind,payload]},
          {t_union,
           {t_atom,[overflow]},
           none,none,
           [{{2,{t_atom,[dropped]}},
             {t_tuple,2,true,
              #{1 => {t_atom,[dropped]},
                2 =>
                 {t_cons,
                  {t_union,none,
                   {t_list,any,any},
                   {t_integer,any},
                   none,none,none},
                  nil}}}}],
           none,
           {t_map,{t_atom,[ref]},any}}},
         nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,2,{extfunc,lists,reverse,2},1}.


{function, lost, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     11}]}.
    {func_info,{atom,bounded_events},{atom,lost},1}.
  {label,12}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,
                     {t_list,any,
                         {t_union,none,nil,{t_integer,any},none,none,none}},
                     {t_integer,any},
                     none,none,none}}]}}.
    {test,is_eq_exact,
        {f,13},
        [{tr,{x,0},
             {t_union,none,
                 {t_list,any,
                     {t_union,none,nil,{t_integer,any},none,none,none}},
                 {t_integer,any},
                 none,none,none}},
         {integer,0}]}.
    {move,nil,{x,0}}.
    return.
  {label,13}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2393/next-probe/bounded_events.erl",
                     12}]}.
    {call_ext,0,{extfunc,os,type,0}}.
    {put_map_assoc,{f,0},{literal,#{}},{x,0},1,{list,[{atom,ref},{x,0}]}}.
    {test_heap,5,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,dropped},{x,1}]}}.
    {put_map_assoc,{f,0},
                   {literal,#{}},
                   {x,0},
                   2,
                   {list,[{atom,extra},
                          {x,0},
                          {atom,kind},
                          {atom,overflow},
                          {atom,payload},
                          {x,1}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,bounded_events},{atom,module_info},0}.
  {label,15}.
    {move,{atom,bounded_events},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,bounded_events},{atom,module_info},1}.
  {label,17}.
    {move,{x,0},{x,1}}.
    {move,{atom,bounded_events},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
