// Pure parsers for /proc files and nvidia-smi output.

export function parseCpu(text) {
    const match = /^cpu\s+(.+)$/m.exec(text ?? '');
    if (!match)
        return null;
    // guest time is already counted in user time, so only the first eight fields are summed.
    const fields = match[1].trim().split(/\s+/).slice(0, 8).map(Number);
    if (fields.length < 4 || fields.some(Number.isNaN))
        return null;
    return {
        total: fields.reduce((sum, value) => sum + value, 0),
        idle: fields[3] + (fields[4] ?? 0),
    };
}

export function cpuUsage(previous, current) {
    if (!previous || !current)
        return null;
    const total = current.total - previous.total;
    if (total <= 0)
        return null;
    const busy = total - (current.idle - previous.idle);
    return Math.min(100, Math.max(0, 100 * busy / total));
}

export function parseMemory(text) {
    const read = key => {
        const match = new RegExp(`^${key}:\\s+(\\d+) kB`, 'm').exec(text ?? '');
        return match ? Number(match[1]) * 1024 : null;
    };
    const usage = (total, free) => {
        if (total === null || free === null)
            return null;
        const used = Math.max(0, total - free);
        return {total, used, percent: total > 0 ? 100 * used / total : 0};
    };
    return {
        memory: usage(read('MemTotal'), read('MemAvailable')),
        swap: usage(read('SwapTotal'), read('SwapFree')),
    };
}

export function parseNetwork(text) {
    const interfaces = new Map();
    for (const line of (text ?? '').split('\n')) {
        const match = /^\s*(\S+):\s*(.+)$/.exec(line);
        if (!match)
            continue;
        const fields = match[2].trim().split(/\s+/).map(Number);
        if (fields.length >= 9 && !fields.some(Number.isNaN))
            interfaces.set(match[1], {received: fields[0], sent: fields[8]});
    }
    return interfaces;
}

// The interface that carries the default route; the lowest metric wins.
export function defaultInterface(ipv4Routes, ipv6Routes) {
    let best = null;
    const consider = (name, metric) => {
        if (!best || metric < best.metric)
            best = {name, metric};
    };
    for (const line of (ipv4Routes ?? '').split('\n').slice(1)) {
        const field = line.trim().split(/\s+/);
        // Flags: 0x1 is "up", 0x200 is "reject".
        const flags = parseInt(field[3], 16);
        if (field.length >= 8 && field[1] === '00000000' && field[7] === '00000000' &&
            (flags & 0x1) && !(flags & 0x200))
            consider(field[0], Number(field[6]));
    }
    if (best)
        return best.name;
    for (const line of (ipv6Routes ?? '').split('\n')) {
        const field = line.trim().split(/\s+/);
        const flags = parseInt(field[8], 16);
        if (field.length >= 10 && /^0{32}$/.test(field[0]) && field[1] === '00' &&
            field[9] !== 'lo' && (flags & 0x1) && !(flags & 0x200))
            consider(field[9], parseInt(field[5], 16));
    }
    return best?.name ?? null;
}

// Kernel names such as enx46afc0c4e3b2 mean nothing to most people.
export function connectionName(name) {
    const kinds = [[/^(tun|tap|wg|ppp|tailscale|proton|nordlynx)/, 'VPN'], [/^wl/, 'Wi-Fi'], [/^(en|eth)/, 'Ethernet'],
        [/^ww/, 'Mobile data']];
    return kinds.find(([pattern]) => pattern.test(name))?.[1] ?? name;
}

// Whole physical disks only, so partitions and mapped volumes are not counted twice.
export function parseDisks(text) {
    let read = 0;
    let written = 0;
    let found = false;
    for (const line of (text ?? '').split('\n')) {
        const field = line.trim().split(/\s+/);
        if (field.length < 10 || !/^(?:[shv]d[a-z]+|xvd[a-z]+|nvme\d+n\d+|mmcblk\d+)$/.test(field[2]))
            continue;
        read += Number(field[5]) * 512;
        written += Number(field[9]) * 512;
        found = true;
    }
    return found ? {read, written} : null;
}

export function perSecond(previous, current, seconds) {
    if (!Number.isFinite(previous) || !Number.isFinite(current) || seconds <= 0 || current < previous)
        return null;
    return (current - previous) / seconds;
}

export const NVIDIA_FIELDS = [
    'index', 'temperature.gpu', 'utilization.gpu', 'memory.used', 'memory.total',
    'fan.speed', 'power.draw', 'name',
];

// One CSV line per card. The name is last, so a comma in it cannot shift the numbers.
export function parseNvidiaLine(line) {
    const parts = line.split(',').map(part => part.trim());
    if (parts.length < NVIDIA_FIELDS.length || !/^\d+$/.test(parts[0]))
        return null;
    // Unsupported fields read "[N/A]" or "[Not Supported]".
    const number = text => /^-?\d+(\.\d+)?$/.test(text) ? Number(text) : null;
    const mebibytes = text => number(text) === null ? null : number(text) * 2 ** 20;
    return {
        id: `nvidia-${parts[0]}`,
        name: parts.slice(7).join(', '),
        temperature: number(parts[1]),
        usage: number(parts[2]),
        memoryUsed: mebibytes(parts[3]),
        memoryTotal: mebibytes(parts[4]),
        fanPercent: number(parts[5]),
        power: number(parts[6]),
    };
}
