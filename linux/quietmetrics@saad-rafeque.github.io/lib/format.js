// Pure text formatting. Unknown readings are null and show as N/A, never as zero.
export const UNKNOWN = 'N/A';

const known = value => typeof value === 'number' && Number.isFinite(value);

export function percent(value) {
    return known(value) ? `${Math.round(value)}%` : UNKNOWN;
}

export function temperature(celsius, fahrenheit = false) {
    if (!known(celsius))
        return UNKNOWN;
    return fahrenheit ? `${Math.round(celsius * 9 / 5 + 32)}°F` : `${Math.round(celsius)}°C`;
}

// The top bar has little room, and a degree sign there is clear without its unit.
export function shortTemperature(celsius, fahrenheit = false) {
    return temperature(celsius, fahrenheit).replace(/[CF]$/, '');
}

// Decimal units, like the Windows version: 1 kB = 1,000 bytes.
export function rate(bytesPerSecond, bits = false) {
    if (!known(bytesPerSecond))
        return UNKNOWN;
    const units = bits ? ['b/s', 'kb/s', 'Mb/s', 'Gb/s', 'Tb/s'] : ['B/s', 'kB/s', 'MB/s', 'GB/s', 'TB/s'];
    let value = bits ? bytesPerSecond * 8 : bytesPerSecond;
    let unit = 0;
    // 999.5 would round up to "1000", so move to the next unit first.
    while (value >= 999.5 && unit < units.length - 1) {
        value /= 1000;
        unit++;
    }
    const digits = unit > 0 && value < 99.95 ? 1 : 0;
    return `${value.toFixed(digits)} ${units[unit]}`;
}

export function capacity(bytes) {
    if (!known(bytes))
        return UNKNOWN;
    const gib = bytes / 2 ** 30;
    if (gib >= 1024)
        return `${(gib / 1024).toFixed(1)} TiB`;
    return gib >= 1 ? `${gib.toFixed(1)} GiB` : `${Math.round(bytes / 2 ** 20)} MiB`;
}

export function duration(seconds) {
    if (!known(seconds))
        return UNKNOWN;
    const minutes = Math.floor(seconds / 60);
    const days = Math.floor(minutes / 1440);
    const hours = Math.floor(minutes / 60) % 24;
    if (days > 0)
        return `${days} d ${hours} h`;
    return hours > 0 ? `${hours} h ${minutes % 60} min` : `${minutes} min`;
}
