// Read-only offline trace of the local player's native relocation path.
'use strict';
const game = Process.getModuleByName('nightreign.exe');
const at = rva => game.base.add(rva);
const vec = p => [0, 4, 8].map(offset => p.add(offset).readFloat());
const rva = p => p.sub(game.base).toString();
const distance = (a, b) => Math.hypot(...a.map((v, i) => v - b[i]));
const active = new Map();
let last = null;
let setterCount = 0;

function physics() {
    try {
        const player = at(0x3c0f0a8).readPointer().add(0x174e8).readPointer();
        if (!player.readPointer().equals(at(0x2c307f8))) return null;
        return player.add(0x1b8).readPointer().add(0x68).readPointer();
    } catch (_) { return null; }
}

Interceptor.attach(at(0x4707b0), {
    onEnter(args) {
        const p = physics();
        if (p === null || !args[0].equals(p)) return;
        try {
            this.frame = {
                before: vec(p.add(0x70)), p,
                caller: rva(this.returnAddress), tid: this.threadId,
                sources: [p.add(0xa0).readPointer(), p.add(0x98).readPointer()],
                blend: p.add(0x1d4).readFloat(),
            };
            active.set(this.threadId, this.frame);
        } catch (_) {}
    },
    onLeave() {
        const frame = this.frame;
        if (!frame) return;
        active.delete(this.threadId);
        try {
            const after = vec(frame.p.add(0x70));
            const changed = last !== null && !last.p.equals(frame.p);
            if (last === null || changed || distance(last.after, frame.before) > 1 ||
                distance(frame.before, after) > 1)
                console.log(JSON.stringify({ kind: 'position', ...frame, after, previous: last }));
            last = { p: frame.p, after };
        } catch (_) {}
    },
});

Interceptor.attach(at(0xd965f0), {
    onEnter() { this.frame = active.get(this.threadId); },
    onLeave(result) {
        if (!this.frame) return;
        try { this.frame.getter = vec(result); } catch (_) {}
    },
});

Interceptor.attach(at(0xd977f0), {
    onEnter(args) {
        const p = physics();
        if (p === null) return;
        try {
            const sources = [p.add(0xa0).readPointer(), p.add(0x98).readPointer()];
            if (!sources.some(source => source.equals(args[0]))) return;
            const input = vec(args[1]);
            setterCount++;
            if (setterCount <= 10 || setterCount % 60 === 0 || Math.hypot(...input) > 2)
                console.log(JSON.stringify({ kind: 'candidate', n: setterCount,
                    caller: rva(this.returnAddress), tid: this.threadId, input,
                    before: vec(p.add(0x70)), source: args[0],
                    readBuffer: args[0].add(0x88).readPointer(),
                    writeBuffer: args[0].add(0xa0).readPointer() }));
        } catch (_) {}
    },
});

console.log('Native position trace armed (offline only).');
