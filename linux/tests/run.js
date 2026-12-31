// Run with: gjs -m linux/tests/run.js
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import System from 'system';

const lib = '../quietmetrics@saad-rafeque.github.io/lib';
const F = await import(`${lib}/format.js`);
const P = await import(`${lib}/parse.js`);
const {CpuTemperature, KernelGpus} = await import(`${lib}/sensors.js`);
const {NvidiaReader} = await import(`${lib}/nvidia.js`);
const R = await import(`${lib}/release.js`);
const {Updater} = await import(`${lib}/updater.js`);
const {Sampler} = await import(`${lib}/sampler.js`);

let failed = 0, passed = 0;
function equal(actual, expected, name) {
    const [a, e] = [JSON.stringify(actual), JSON.stringify(expected)];
    if (a === e) { passed++; return; }
    failed++;
    printerr(`FAIL ${name}: got ${a}, expected ${e}`);
}
const root = GLib.dir_make_tmp('quietmetrics-XXXXXX');
function put(path, text) {
    const file = Gio.File.new_for_path(`${root}/${path}`);
    GLib.mkdir_with_parents(file.get_parent().get_path(), 0o755);
    file.replace_contents(new TextEncoder().encode(text), null, false, 0, null);
}
const wait = ms => new Promise(done => GLib.timeout_add(0, ms, () => { done(); return false; }));

// Formatting
equal([F.percent(0), F.percent(99.6), F.percent(null), F.percent(undefined), F.percent(NaN)],
    ['0%', '100%', 'N/A', 'N/A', 'N/A'], 'percent');
equal([F.temperature(39), F.temperature(39, true), F.temperature(null)], ['39°C', '102°F', 'N/A'], 'temperature');
equal([0, 999, 999.6, 7500, 99960, 999600, 5.3e6].map(v => F.rate(v)),
    ['0 B/s', '999 B/s', '1.0 kB/s', '7.5 kB/s', '100 kB/s', '1.0 MB/s', '5.3 MB/s'], 'rate');
equal([F.rate(1000, true), F.rate(null)], ['8.0 kb/s', 'N/A'], 'rate bits');
equal([F.capacity(8 * 2 ** 30), F.capacity(512 * 2 ** 20), F.capacity(2 ** 41)], ['8.0 GiB', '512 MiB', '2.0 TiB'], 'capacity');
equal(['NVIDIA GeForce RTX 4070 Ti SUPER', 'NVIDIA RTX 6000 Ada Generation Laptop GPU', 'Quadro M4000', 'AMD GPU'].map(F.shortGpuName),
    ['RTX 4070 Ti SUPER', 'RTX 6000 Ada Laptop', 'Quadro M4000', 'AMD GPU'], 'short GPU names');

equal([F.shortTemperature(39), F.shortTemperature(39, true), F.shortTemperature(null)], ['39°', '102°', 'N/A'], 'short temperature');

// CPU: 100 ticks pass, 60 idle and 15 waiting, so 25 busy. Guest time must not be added.
const c1 = P.parseCpu('cpu  100 0 100 800 0 0 0 0 50 0\ncpu0 1 1 1 1\n');
const c2 = P.parseCpu('cpu  120 0 105 860 15 0 0 0 70 0\n');
equal(P.cpuUsage(c1, c2), 25, 'cpu usage');
equal([P.cpuUsage(null, c2), P.cpuUsage(c2, c1), P.parseCpu('junk'), P.parseCpu(null)], [null, null, null, null], 'cpu unknown');

const mem = P.parseMemory('MemTotal: 1000 kB\nMemFree: 1 kB\nMemAvailable: 790 kB\nSwapTotal: 0 kB\nSwapFree: 0 kB\n');
equal([mem.memory.percent, mem.swap.percent, mem.swap.total], [21, 0, 0], 'memory');
equal(P.parseMemory(null), {memory: null, swap: null}, 'memory unknown');

const net = P.parseNetwork('Inter-| x\n face |bytes\n  eth0:1000 1 0 0 0 0 0 0 2000 1 0 0 0 0 0 0\n');
equal(net.get('eth0'), {received: 1000, sent: 2000}, 'network');
const head = 'Iface Destination Gateway Flags RefCnt Use Metric Mask MTU Window IRTT\n';
equal(P.defaultInterface(`${head}wlan0 00000000 0101A8C0 0003 0 0 600 00000000 0 0 0\neth0 00000000 0101A8C0 0003 0 0 100 00000000 0 0 0\ndocker0 000011AC 00000000 0001 0 0 0 0000FFFF 0 0 0\n`, ''), 'eth0', 'lowest metric route');
const zero = '0'.repeat(32);
equal(P.defaultInterface(head, `${zero} 00 ${zero} 00 ${zero} ffffffff 00000001 00000000 00200200 lo\n${zero} 00 ${zero} 00 fe80${'0'.repeat(28)} 00000400 00000001 00000000 00000003 wlan0\n`), 'wlan0', 'ipv6 route');
equal(P.defaultInterface(head, ''), null, 'offline');
equal([P.perSecond(100, 300, 2), P.perSecond(300, 100, 2), P.perSecond(undefined, 5, 1), P.perSecond(1, 2, 0)], [100, null, null, null], 'rates');

equal(['enx46afc0c4e3b2', 'wlp3s0', 'wg0', 'br0'].map(P.connectionName), ['Ethernet', 'Wi-Fi', 'VPN', 'br0'], 'connection names');

const disks = ['259 0 nvme0n1 1 0 10 0 1 0 20 0', '259 1 nvme0n1p1 1 0 10 0 1 0 20 0', '8 0 sda 1 0 1 0 1 0 2 0',
    '8 1 sda1 1 0 1 0 1 0 2 0', '253 0 dm-0 1 0 9 0 1 0 9 0', '7 0 loop0 1 0 9 0 1 0 9 0'].join('\n');
equal(P.parseDisks(disks), {read: 11 * 512, written: 22 * 512}, 'whole disks only');

// NVIDIA text
equal(P.parseNvidiaLine('0, 39, 3, 512, 8192, 46, 13.27, Quadro M4000'), {id: 'nvidia-0', name: 'Quadro M4000',
    temperature: 39, usage: 3, memoryUsed: 512 * 2 ** 20, memoryTotal: 2 ** 33, fanPercent: 46, power: 13.27}, 'nvidia line');
const partial = P.parseNvidiaLine('1, [N/A], [Not Supported], 5, 10, [N/A], [N/A], X');
equal([partial.temperature, partial.usage, partial.fanPercent, partial.power], [null, null, null, null], 'nvidia unsupported');
equal([P.parseNvidiaLine('NVIDIA-SMI has failed'), P.parseNvidiaLine('')], [null, null], 'nvidia error text');

// Releases
const order = ['1.1.1', '1.2.0-beta.2', '1.2.0-beta.10', '1.2.0', '1.10.0'];
equal(order.slice(1).map((v, i) => R.compareVersions(R.parseVersion(order[i]), R.parseVersion(v))), [-1, -1, -1, -1], 'version order');
equal(['1.2', 'v1.2.0-rc.1', 'v1.2.0;x', null].map(R.parseVersion), [null, null, null, null], 'foreign versions');
const base = 'https://github.com/saad-rafeque/QuietMetrics/releases/download/';
const release = (tag, extra = {}, url = base) => ({tag_name: tag, draft: false, prerelease: tag.includes('beta'),
    assets: [R.PACKAGE, R.SUMS].map(name => ({name, browser_download_url: `${url}${tag}/${name}`})), ...extra});
const pick = (list, installed) => R.chooseUpdate(list, installed)?.name ?? null;
const list = [release('v1.2.0-beta.3'), release('v1.1.5'), release('v1.1.9', {assets: []}), release('v1.0.0')];
equal([pick(list, '1.1.1'), pick(list, '1.2.0-beta.1'), pick(list, '1.2.0'), pick(list, 'dev')], ['1.1.5', '1.2.0-beta.3', null, null], 'stable skips betas');
equal([pick([release('v9.0.0', {draft: true})], '1.0.0'), pick([release('v9.0.0', {}, 'https://github.com/other/x/releases/download/')], '1.0.0'),
    pick([release('v9.0.0', {prerelease: true})], '1.0.0'), pick({message: 'rate limited'}, '1.0.0')], [null, null, null, null], 'refused releases');
equal([pick([release('v1.2.0'), release('v1.2.0-beta.2')], '1.2.0-beta.2'), pick([release('v1.2.0')], '1.2.0'), pick([release('v1.2.1-beta.1')], '1.2.0')],
    ['1.2.0', null, null], 'beta is offered the stable version, stable is not offered a beta');
const feed = ['v1.1.1', 'v1.2.0-beta.2', 'v1.3.0', 'v1.2.0', 'nightly'].map(tag => `<link rel="alternate" href="https://github.com/saad-rafeque/QuietMetrics/releases/tag/${tag}"/>`).join('\n');
equal([R.updatesFromFeed(feed, '1.1.1').map(u => u.name), R.updatesFromFeed(feed, '1.2.0-beta.1').map(u => u.name), R.updatesFromFeed('<html>', '1.0.0'), R.updatesFromFeed(feed, 'dev')],
    [['1.3.0', '1.2.0'], ['1.3.0', '1.2.0', '1.2.0-beta.2'], [], []], 'versions from the feed');
equal(pick([release('9.0.0')], '1.0.0'), null, 'tag without v refused');
const found = R.chooseUpdate(list, '1.1.1');
equal(R.restoreUpdate(R.saveUpdate(found), '1.1.1'), found, 'update survives a screen lock');
equal([R.restoreUpdate(R.saveUpdate(found), '1.1.5'), R.restoreUpdate('', '1.0.0'), R.restoreUpdate('{"name":"../x"}', '1.0.0')], [null, null, null], 'old or broken saved update ignored');
const good = 'a'.repeat(64), bad = 'b'.repeat(64), sums = `${bad}  QuietMetrics-portable.zip\n${good}  ${R.PACKAGE}\n`;
equal([R.isGenuine(good, sums, null), R.isGenuine(good, sums, `sha256:${good}`), R.isGenuine(bad, sums, null), R.isGenuine(good, sums, `sha256:${bad}`),
    R.isGenuine(good, '', null), R.isGenuine(good, `${sums}${good}  ${R.PACKAGE}\n`, null)], [true, true, false, false, false, false], 'checksum');

// Kernel sensors, from a made-up sysfs tree
const hw = 'sys/class/hwmon';
put(`${hw}/hwmon0/name`, 'nvme\n'); put(`${hw}/hwmon0/temp1_input`, '30000\n');
put(`${hw}/hwmon1/name`, 'k10temp\n');
put(`${hw}/hwmon1/temp1_input`, '70000\n'); put(`${hw}/hwmon1/temp1_label`, 'Tctl\n');
put(`${hw}/hwmon1/temp2_input`, '60125\n'); put(`${hw}/hwmon1/temp2_label`, 'Tdie\n');
const cpu = new CpuTemperature(root);
equal(await cpu.read(null), null, 'cpu temperature before scan');
await cpu.scan(null);
equal(await cpu.read(null), 60.125, 'cpu temperature prefers Tdie');

const amd = 'sys/class/drm/card1/device';
put('sys/class/drm/card1-DP-1/status', 'connected\n');
put('sys/class/drm/card0/device/vendor', '0x10de\n'); put('sys/class/drm/card0/device/uevent', 'DRIVER=nvidia\n');
put(`${amd}/vendor`, '0x1002\n'); put(`${amd}/uevent`, 'DRIVER=amdgpu\n');
put(`${amd}/gpu_busy_percent`, '12\n'); put(`${amd}/mem_info_vram_used`, '1073741824\n'); put(`${amd}/mem_info_vram_total`, '8589934592\n');
put(`${amd}/power/runtime_status`, 'active\n');
put(`${amd}/hwmon/hwmon4/temp1_input`, '65000\n'); put(`${amd}/hwmon/hwmon4/temp1_label`, 'junction\n');
put(`${amd}/hwmon/hwmon4/temp2_input`, '52000\n'); put(`${amd}/hwmon/hwmon4/temp2_label`, 'edge\n');
put(`${amd}/hwmon/hwmon4/pwm1`, '51\n'); put(`${amd}/hwmon/hwmon4/power1_average`, '35000000\n');
const gpus = new KernelGpus(root);
await gpus.scan(null);
equal(await gpus.read(null), [{id: 'card1', name: 'AMD GPU', temperature: 52, usage: 12, memoryUsed: 2 ** 30,
    memoryTotal: 2 ** 33, fanPercent: 20, power: 35}], 'amd card, nvidia left to nvidia-smi');
put(`${amd}/power/runtime_status`, 'suspended\n');
equal((await gpus.read(null))[0].asleep, true, 'sleeping amd card');

// nvidia-smi process: two identical cards, then a card that goes quiet, then stop
put('bin/nvidia-smi', '#!/bin/sh\necho $$ > "$QM_PID"\nfor i in 0 1; do echo "$i, 3$i, 1, 2, 8192, 46, 13.5, Quadro M4000"; done\nexec sleep 60\n');
GLib.chmod?.(`${root}/bin/nvidia-smi`, 0o755);
Gio.Subprocess.new(['chmod', '+x', `${root}/bin/nvidia-smi`], 0).wait(null);
GLib.setenv('QM_PID', `${root}/pid`, true);
const path = GLib.getenv('PATH');
GLib.setenv('PATH', `${root}/bin:${path}`, true);
const nvidia = new NvidiaReader(1);
nvidia.start();
equal(nvidia.pending, true, 'pending until the first line');
await wait(500);
equal(nvidia.pending, false, 'not pending after it');
equal(nvidia.cards.map(card => card.temperature), [30, 31], 'two identical nvidia cards');
await wait(5200);
equal(nvidia.cards.map(card => card.temperature), [null, null], 'silent nvidia cards are not shown as current');
const pid = new TextDecoder().decode(GLib.file_get_contents(`${root}/pid`)[1]).trim();
nvidia.stop();
await wait(300);
equal(GLib.file_test(`/proc/${pid}`, GLib.FileTest.EXISTS), false, 'stop ends nvidia-smi');
equal(nvidia.cards, [], 'stop clears cards');
GLib.setenv('PATH', path, true);

// Installing an update, with a made-up release served from memory
const uuid = 'quietmetrics@saad-rafeque.github.io';
const home = `${root}/data`;
GLib.setenv('XDG_DATA_HOME', home, true);
const installed = `data/gnome-shell/extensions/${uuid}`;
const read = name => new TextDecoder().decode(GLib.file_get_contents(`${root}/${installed}/${name}`)[1]);
const pack = (version, id = uuid) => {
    put('pkg/metadata.json', JSON.stringify({uuid: id, 'version-name': version}));
    Gio.Subprocess.new(['sh', '-c', `cd "${root}/pkg" && rm -f ../p.zip && zip -qr ../p.zip .`], 0).wait(null);
    return new GLib.Bytes(GLib.file_get_contents(`${root}/p.zip`)[1]);
};
const attempt = async (file, tamper = false) => {
    put(`${installed}/metadata.json`, JSON.stringify({uuid, 'version-name': '1.0.0'}));
    put(`${installed}/old.txt`, 'old');
    const hash = GLib.compute_checksum_for_bytes(GLib.ChecksumType.SHA256, file);
    const text = value => new GLib.Bytes(new TextEncoder().encode(value));
    const updater = new Updater({uuid, installed: '1.0.0', fetch: async url => {
        if (url.includes('api.github.com'))
            return text(JSON.stringify([release('v1.1.0')]));
        return url.endsWith(R.SUMS) ? text(`${tamper ? bad : hash}  ${R.PACKAGE}\n`) : file;
    }});
    const update = await updater.check();
    let error = null;
    await updater.install(update).catch(e => (error = e.message));
    return {error, version: JSON.parse(read('metadata.json'))['version-name'], again: await updater.check()};
};
const old = GLib.FileTest.EXISTS;
equal(await attempt(pack('1.1.0')), {error: null, version: '1.1.0', again: null}, 'update installs once');
equal(GLib.file_test(`${root}/${installed}/old.txt`, old), false, 'old files are gone');
let result = await attempt(pack('1.1.0'), true);
equal([result.error, result.version, read('old.txt')], ['The downloaded file does not match its published checksum', '1.0.0', 'old'], 'tampered file refused, old version kept');
// The API refuses with 403; the newest release has no Linux file and the one after it no checksums.
const blocked = new Updater({uuid, installed: '1.1.1', fetch: async url => {
    if (url.includes('api.github.com'))
        throw new Error('HTTP 403');
    if (url.endsWith('releases.atom'))
        return new GLib.Bytes(new TextEncoder().encode(`${feed}\n${feed.replaceAll('v1.3.0', 'v1.4.0')}`));
    if (url.includes('v1.3.0'))
        throw new Error('HTTP 404');
    return new GLib.Bytes(new TextEncoder().encode(url.includes('v1.4.0') ? `${bad}  QuietMetrics-portable.zip\r\n` : `${good}  ${R.PACKAGE}\r\n`));
}});
equal((await blocked.check())?.name, '1.2.0', 'updates are found when the API refuses');
// Checking on request: the button in the menu, with the daily check turned off
const saved = {'last-update-check': 0, 'available-update': '', 'check-updates': false};
const settings = {
    get_boolean: key => saved[key], get_string: key => saved[key], get_int64: key => saved[key],
    set_string: (key, value) => (saved[key] = value), set_int64: (key, value) => (saved[key] = value),
};
let requests = 0, answer = [release('v1.1.0')], offered = [];
const asked = new Updater({settings, uuid, installed: '1.0.5', onUpdate: update => offered.push(update.name), onReady: () => {}, fetch: async () => {
    requests++;
    await wait(20);
    if (!answer)
        throw new Error('offline');
    return new GLib.Bytes(new TextEncoder().encode(JSON.stringify(answer)));
}});
asked.start();
await wait(50);
const both = await Promise.all([asked.checkNow(), asked.checkNow()]);
equal([both.map(update => update.name), requests], [['1.1.0', '1.1.0'], 1], 'two checks at once ask GitHub once');
equal([R.restoreUpdate(saved['available-update'], '1.0.5')?.name, saved['last-update-check'] > 0, offered], ['1.1.0', true, []], 'a check on request is remembered');
answer = [release('v1.0.5')];
equal([await asked.checkNow(), saved['available-update']], [null, ''], 'up to date on request');
answer = null;
saved['last-update-check'] = 5;
equal([await asked.checkNow().catch(e => e.message), saved['last-update-check']], ['offline', 5], 'a failed check is reported and does not count');
answer = [release('v1.1.0')];
equal((await asked.checkNow())?.name, '1.1.0', 'checking works again after a failure');
asked.stop();
result = await attempt(pack('1.0.5'));
equal([result.error, result.version], ['The downloaded file is not the expected version', '1.0.0'], 'wrong version refused');
result = await attempt(pack('1.1.0', 'other@example'));
equal([result.error, result.version], ['The downloaded file is not the expected version', '1.0.0'], 'other extension refused');
result = await attempt(new GLib.Bytes(new TextEncoder().encode('not a zip')));
equal([/exit|code/i.test(result.error), result.version], [true, '1.0.0'], 'broken archive refused');
equal(Gio.File.new_for_path(`${home}/gnome-shell`).enumerate_children('standard::name', 0, null).next_file(null).get_name(), 'extensions', 'no leftovers');

// The sampler on this real machine
const samples = [];
const sampler = new Sampler({interval: 1, gpu: true, onSample: sample => samples.push(sample)});
sampler.start();
await wait(2500);
sampler.stop();
const count = samples.length;
equal(samples.every(sample => sample.complete && sample.cpu !== null && sample.disk.read !== null), true, 'no sample arrives without rates');
equal(count >= 2 && samples[1].cpu >= 0 && samples[1].cpu <= 100, true, 'second sample has CPU usage');
equal(samples[1].memory.percent > 0 && samples[1].storage.total > 0, true, 'live readings');
await wait(1300);
equal(samples.length, count, 'no samples after stop');

Gio.Subprocess.new(['rm', '-r', root], 0).wait(null);
print(`${passed} passed, ${failed} failed`);
System.exit(failed ? 1 : 0);
