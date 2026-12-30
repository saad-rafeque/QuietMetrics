import Gio from 'gi://Gio';
import GLib from 'gi://GLib';

import {filesystemUsage, readText} from './files.js';
import {NvidiaReader} from './nvidia.js';
import * as Parse from './parse.js';
import {CpuTemperature, KernelGpus} from './sensors.js';

const RESCAN_SECONDS = 60;
const WARM_UP_MS = 500;

export class Sampler {
    #interval;
    #root;
    #onSample;
    #cancellable = new Gio.Cancellable();
    #timeoutId = 0;
    #warmUpId = 0;
    #busy = false;
    #previous = null;
    #lastScan = -Infinity;
    #cpuTemperature;
    #kernelGpus = null;
    #nvidia = null;

    constructor({interval, gpu, onSample, root = ''}) {
        this.#interval = interval;
        this.#root = root;
        this.#onSample = onSample;
        this.#cpuTemperature = new CpuTemperature(root);
        if (gpu) {
            this.#kernelGpus = new KernelGpus(root);
            this.#nvidia = new NvidiaReader(interval);
        }
    }

    start() {
        this.#nvidia?.start();
        this.#tick();
        // Rates need two samples, so the second comes early instead of a full turn later.
        this.#warmUpId = GLib.timeout_add(GLib.PRIORITY_DEFAULT, WARM_UP_MS, () => {
            this.#warmUpId = 0;
            this.#tick();
            return GLib.SOURCE_REMOVE;
        });
        this.#timeoutId = GLib.timeout_add_seconds(GLib.PRIORITY_DEFAULT, this.#interval, () => {
            this.#tick();
            return GLib.SOURCE_CONTINUE;
        });
    }

    stop() {
        if (this.#timeoutId)
            GLib.source_remove(this.#timeoutId);
        this.#timeoutId = 0;
        if (this.#warmUpId)
            GLib.source_remove(this.#warmUpId);
        this.#warmUpId = 0;
        this.#cancellable.cancel();
        this.#nvidia?.stop();
    }

    async #tick() {
        // A slow read skips a turn instead of piling up more reads.
        if (this.#busy)
            return;
        this.#busy = true;
        try {
            const sample = await this.sample();
            if (sample.complete && !this.#cancellable.is_cancelled())
                this.#onSample(sample);
        } catch (error) {
            console.error(`QuietMetrics: ${error.message}`);
        } finally {
            this.#busy = false;
        }
    }

    async sample() {
        const cancel = this.#cancellable;
        const proc = name => readText(`${this.#root}/proc/${name}`, cancel);
        const now = GLib.get_monotonic_time() / 1e6;
        if (now - this.#lastScan >= RESCAN_SECONDS) {
            this.#lastScan = now;
            await Promise.all([this.#cpuTemperature.scan(cancel), this.#kernelGpus?.scan(cancel)]);
        }

        const [stat, meminfo, netdev, route, route6, diskstats, uptime, cpuTemperature, gpus, storage] =
            await Promise.all([
                proc('stat'), proc('meminfo'), proc('net/dev'), proc('net/route'), proc('net/ipv6_route'),
                proc('diskstats'), proc('uptime'),
                this.#cpuTemperature.read(cancel),
                this.#kernelGpus?.read(cancel) ?? [],
                filesystemUsage('/', cancel),
            ]);

        const current = {
            time: GLib.get_monotonic_time() / 1e6,
            cpu: Parse.parseCpu(stat),
            disk: Parse.parseDisks(diskstats),
            networkName: Parse.defaultInterface(route, route6),
        };
        current.network = Parse.parseNetwork(netdev).get(current.networkName) ?? null;
        const before = this.#previous;
        this.#previous = current;
        const seconds = before ? current.time - before.time : 0;
        // Counters of two different interfaces cannot be compared.
        const sameNetwork = before?.networkName === current.networkName;
        const networkRate = key => sameNetwork
            ? Parse.perSecond(before?.network?.[key], current.network?.[key], seconds) : null;

        return {
            // The first sample is only the starting point for rates.
            complete: before !== null,
            cpu: Parse.cpuUsage(before?.cpu, current.cpu),
            cpuTemperature,
            ...Parse.parseMemory(meminfo),
            network: {
                name: current.networkName,
                upload: networkRate('sent'),
                download: networkRate('received'),
            },
            disk: {
                read: Parse.perSecond(before?.disk?.read, current.disk?.read, seconds),
                write: Parse.perSecond(before?.disk?.written, current.disk?.written, seconds),
            },
            storage,
            uptime: uptime ? parseFloat(uptime) : null,
            gpuPending: this.#nvidia?.pending ?? false,
            gpus: [...this.#nvidia?.cards ?? [], ...gpus],
        };
    }
}
