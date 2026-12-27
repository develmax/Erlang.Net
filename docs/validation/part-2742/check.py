"""Exercise result validation independently of either runtime."""
from itertools import permutations, product
from verify import verify

def outcomes(phase):
    choices = set()
    for order in permutations("KMD"):
        kill, monitor, remove = map(order.index, "KMD")
        if phase == 0 and kill < monitor:
            continue
        if phase == 1 and kill > monitor:
            continue
        if remove < monitor:
            continue
        choices.add((int(remove<kill),int(kill<monitor)))
    return choices

def report(n, r, l):
    return "".join(f"verified {q} {n} 32 {r} {l}\n" for q in ("on_heap","off_heap"))

def rejected(s,n):
    try:
        verify(s,n,32)
    except ValueError:
        return True
    return False

positive = negative = 0
for n in range(3,10):
    for sample in product(*(outcomes(i%3) for i in range(n))):
        removed, late = map(sum,zip(*sample))
        verify(report(n,removed,late),n,32)
        positive += 1
    valid = report(n,0,(n+1)//3)
    for case in [valid*2, "", valid.replace("off_heap","on_heap"),
                 report(n,n,1), report(n,0,0), report(n,0,n),
                 valid.replace(" 32 "," 45 "), report(n,-1,1)]:
        assert rejected(case,n), case
        negative += 1
print(positive,negative)
