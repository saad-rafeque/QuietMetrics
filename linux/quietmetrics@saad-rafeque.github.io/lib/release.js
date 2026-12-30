// Pure rules for choosing a release and deciding whether its file is genuine.
const DOWNLOADS = 'https://github.com/saad-rafeque/QuietMetrics/releases/download/';
export const PACKAGE = 'QuietMetrics-linux.zip';
export const SUMS = 'SHA256SUMS.txt';

// Tags are vX.Y.Z or vX.Y.Z-beta.N. Anything else is not ours to install.
export function parseVersion(text) {
    const match = /^v?(\d+)\.(\d+)\.(\d+)(?:-beta\.(\d+))?$/.exec(text ?? '');
    if (!match)
        return null;
    const beta = match[4] === undefined ? null : Number(match[4]);
    return {numbers: [Number(match[1]), Number(match[2]), Number(match[3]), beta ?? Infinity], beta: beta !== null};
}

export function compareVersions(left, right) {
    for (let i = 0; i < 4; i++) {
        if (left.numbers[i] !== right.numbers[i])
            return left.numbers[i] < right.numbers[i] ? -1 : 1;
    }
    return 0;
}

const address = (name, file) => `${DOWNLOADS}v${name}/${file}`;

function describe(name, digest) {
    return {name, version: parseVersion(name), url: address(name, PACKAGE), sumsUrl: address(name, SUMS), digest};
}

// Screen lock switches extensions off, so a found update is saved as text and
// restored here. Only the version and hash are kept; addresses are rebuilt.
export function saveUpdate({name, digest}) {
    return JSON.stringify({name, digest});
}

export function restoreUpdate(text, installed) {
    try {
        const {name, digest} = JSON.parse(text);
        const version = parseVersion(name);
        const current = parseVersion(installed);
        return version && current && compareVersions(version, current) > 0 ? describe(name, digest ?? null) : null;
    } catch {
        return null;
    }
}

// The newest release above the installed version that has a Linux file, or null.
export function chooseUpdate(releases, installed) {
    const current = parseVersion(installed);
    if (!current || !Array.isArray(releases))
        return null;
    let best = null;
    for (const release of releases) {
        const version = parseVersion(release?.tag_name);
        if (!version || !release.tag_name.startsWith('v') || release.draft)
            continue;
        if ((version.beta || release.prerelease) && !current.beta)
            continue;
        if (compareVersions(version, best?.version ?? current) <= 0)
            continue;
        // The address must be this repository's own file for this exact tag.
        const name = release.tag_name.slice(1);
        const asset = file => release.assets?.find(item =>
            item.name === file && item.browser_download_url === address(name, file));
        const file = asset(PACKAGE);
        if (file && asset(SUMS))
            best = describe(name, file.digest ?? null);
    }
    return best;
}

// Without GitHub's API there is only the release feed. It names the tags but not
// their files, so the caller must still look for the Linux file in SHA256SUMS.txt.
export function updatesFromFeed(feed, installed) {
    const current = parseVersion(installed);
    if (!current)
        return [];
    const tags = new Set([...(feed ?? '').matchAll(/\/saad-rafeque\/QuietMetrics\/releases\/tag\/(v[0-9a-z.-]+)"/g)]
        .map(match => match[1]));
    return [...tags].filter(tag => {
        const version = parseVersion(tag);
        return version && (!version.beta || current.beta) && compareVersions(version, current) > 0;
    }).map(tag => describe(tag.slice(1), null)).sort((left, right) => compareVersions(right.version, left.version));
}

// The hash published for the Linux file, or null when there is not exactly one.
export function publishedHash(sums) {
    const lines = (sums ?? '').split('\n').map(line => /^([0-9a-f]{64}) {2}(\S+)\s*$/.exec(line))
        .filter(match => match?.[2] === PACKAGE);
    return lines.length === 1 ? lines[0][1] : null;
}

export function isGenuine(sha256, sums, digest) {
    if (publishedHash(sums) !== sha256)
        return false;
    return digest === null || digest === `sha256:${sha256}`;
}
