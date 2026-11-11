"""Fix DSLuaDecompiler output for NR c0000.hks so it is valid Lua, then syntax-check it.

DSLuaDecompiler 1.1.5 cannot fold nested table constructors that end in SETLIST:
it prints register soup plus a pseudo line `t[1...N] := a, b, ...` (invalid Lua,
and the inner tables are lost). In NR 1.03.3 this is only `heroFootOffsetTables`
(10 heroes x {hkVector4, hkQuaternion, hkVector4, hkQuaternion}).

The constructor calls in that soup are still evaluated in source order, so we run
the block in Lua 5.1 with recording stubs and rebuild the literal table from the
call log. Fails loudly if anything does not match that shape.

usage: python hks_fix.py <in.lua> <out.lua>
"""
import re
import sys

import lupa.lua51 as lua51

SETLIST = re.compile(r"^(\w+)\[1\.\.\.(\d+)\] := .*$")


def fix_setlists(lines):
    out = list(lines)
    for i in range(len(out) - 1, -1, -1):
        m = SETLIST.match(out[i])
        if not m:
            continue
        name, count = m.group(1), int(m.group(2))
        start = max(j for j in range(i) if out[j] == f"local {name} = {{}}")
        rt = lua51.LuaRuntime()
        rt.execute("""
            calls = {}
            local function rec(kind) return { new = function(...)
                calls[#calls + 1] = { kind, ... }; return {} end } end
            hkVector4 = rec('hkVector4'); hkQuaternion = rec('hkQuaternion')""")
        rt.execute("\n".join(out[start:i]))
        calls = [list(c.values()) for c in rt.globals().calls.values()]
        if len(calls) % count:
            raise SystemExit(f"line {i + 1}: {len(calls)} calls for {count} entries")
        per = len(calls) // count
        rows = []
        for k in range(count):
            items = ", ".join(f"{c[0]}.new({', '.join(repr(float(a)) for a in c[1:])})"
                              for c in calls[k * per:(k + 1) * per])
            rows.append(f"    {{{items}}},")
        out[start:i + 1] = [f"local {name} = {{"] + rows + ["}"]
        print(f"fixed SETLIST at line {i + 1}: {name} = {count} x {per} constructor calls")
    return out


def main():
    src, dst = sys.argv[1], sys.argv[2]
    lines = open(src, encoding="utf-8-sig").read().split("\n")
    text = "\n".join(fix_setlists(lines))
    check = lua51.LuaRuntime().eval(
        "function(s) local f, e = loadstring(s, 'c0000'); return f ~= nil, e end")
    ok, err = check(text)
    if not ok:
        raise SystemExit(f"Lua syntax error after fix: {err}")
    open(dst, "w", encoding="utf-8", newline="\n").write(text)
    print(f"syntax OK: {dst}")


if __name__ == "__main__":
    main()
