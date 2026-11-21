// Offline only. Attach with tools\frida\frida.cmd -n nightreign.exe -l scripts\trace-raven-writer.js
// Watches only the player's Y coordinate, for a short window around each cast.
'use strict';

const plugin = Process.getModuleByName('hero_select.dll');
const arm = plugin.getExportByName('nr_raven_trace_begin');
const armed = new Map();
const slot = 0; // Do not run alongside another debugger using hardware breakpoints.
let current = null;

function clear() {
    for (const [tid, thread] of armed) {
        try {
            thread.unsetHardwareWatchpoint(slot);
            armed.delete(tid);
        } catch (_) {
            // A thread may have exited since enumeration.
            if (!Process.enumerateThreads().some(t => t.id === tid))
                armed.delete(tid);
        }
    }
}

function location(pc) {
    const mod = Process.findModuleByAddress(pc);
    return mod === null ? pc.toString() : `${mod.name}+${pc.sub(mod.base)}`;
}

Process.setExceptionHandler(details => {
    const tid = Process.getCurrentThreadId();
    const thread = armed.get(tid);
    if (thread === undefined || details.type !== 'single-step' || current === null)
        return false;

    // A data watchpoint on x64 traps *after* the store; this PC is the next instruction.
    const trace = current;
    if (trace.writes.length >= 24) return true;
    try {
        trace.writes.push({
            tid,
            ms: Date.now() - trace.start,
            next: location(details.context.pc),
            pos: [-4, 0, 4].map(offset => trace.address.add(offset).readFloat()),
        });
    } catch (_) {}
    return true;
});

Interceptor.attach(arm, {
    onEnter(args) {
        clear();
        if (armed.size !== 0) return;
        const trace = { cast: args[1].toString(), address: args[0], start: Date.now(), writes: [] };
        current = trace;
        for (const thread of Process.enumerateThreads()) {
            if (thread.id === this.threadId) continue; // Ignore the DLL's own warp store.
            try {
                thread.setHardwareWatchpoint(slot, trace.address, 4, 'w');
                armed.set(thread.id, thread);
            } catch (_) {}
        }
        const count = armed.size;
        trace.start = Date.now();
        setTimeout(() => {
            if (current !== trace) return;
            clear();
            console.log(JSON.stringify({ cast: trace.cast, watchedThreads: count, writes: trace.writes }));
        }, 60);
    },
});

console.log('Mist Raven writer trace armed for upcoming casts (offline only).');
