// erlang: mixed
using Erlang;

List<int> numbers = [1, 2, 3, 4, 5];
var squares = erl { [X * X || X <- @numbers, X rem 2 =:= 0] };
Console.WriteLine(string.Join(", ", squares));

var total = erl {
    Even = [X || X <- @numbers, X rem 2 =:= 0],
    lists:sum([X * X || X <- Even])
};
Console.WriteLine(total);

var orders = new[] { new Order(7, 1200m, true), new Order(8, 900m, true) };
var paid = erl { [O.Id || O <- @orders, O.IsPaid, O.Amount > 1000] };
Console.WriteLine(paid.Single());

int status = 404;
var label = erl { case @status of 200 -> "OK"; N when N >= 400 -> "Error"; _ -> "Other" end };
Console.WriteLine(label);

Func<int, int> twice = x => x * 2;
Console.WriteLine(erl { @twice(@status) });
Console.WriteLine(Calculator.Sum(numbers));
