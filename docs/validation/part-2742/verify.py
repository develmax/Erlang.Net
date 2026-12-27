def verify(output, rounds, depth):
    rows = [line.split() for line in output.splitlines() if line.startswith("verified ")]
    if len(rows) != 2:
        raise ValueError("Expected two queue modes")
    for mode, row in zip(("on_heap", "off_heap"), rows):
        if len(row)!=6 or row[1]!=mode or list(map(int,row[2:4]))!=[rounds,depth]:
            raise ValueError(row)
        removed, late = map(int,row[4:])
        # Round 0 starts monitoring before kill. Round 1 waits for death.
        before = (rounds+2)//3
        after = (rounds+1)//3
        if not (0 <= removed <= rounds-after and after <= late <= rounds-before):
            raise ValueError(row)
