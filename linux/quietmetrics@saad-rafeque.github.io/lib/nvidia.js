import Gio from 'gi://Gio';
import GLib from 'gi://GLib';

import {NVIDIA_FIELDS, parseNvidiaLine} from './parse.js';

const FIRST_RETRY_SECONDS = 30;
const LAST_RETRY_SECONDS = 15 * 60;
const STARTUP_SECONDS = 15;

// Keeps one nvidia-smi running and reads its lines as they arrive. Starting it
// again for every sample would cost far more than the sample itself.
export class NvidiaReader {
    #interval;
    #process = null;
    #cancellable = null;
    #retryId = 0;
    #retrySeconds = FIRST_RETRY_SECONDS;
    #startTime = 0;
    #cards = new Map();

    constructor(interval) {
        this.#interval = interval;
    }

    start() {
        const program = GLib.find_program_in_path('nvidia-smi');
        if (!program)
            return;
        this.#cancellable = new Gio.Cancellable();
        this.#startTime = GLib.get_monotonic_time();
        try {
            this.#process = Gio.Subprocess.new([
                program,
                `--query-gpu=${NVIDIA_FIELDS.join(',')}`,
                '--format=csv,noheader,nounits',
                `--loop=${this.#interval}`,
            ], Gio.SubprocessFlags.STDOUT_PIPE | Gio.SubprocessFlags.STDERR_SILENCE);
        } catch (error) {
            console.warn(`QuietMetrics: cannot start nvidia-smi: ${error.message}`);
            this.#scheduleRetry();
            return;
        }
        this.#readLines(this.#process, this.#cancellable);
    }

    stop() {
        if (this.#retryId)
            GLib.source_remove(this.#retryId);
        this.#retryId = 0;
        this.#cancellable?.cancel();
        this.#cancellable = null;
        this.#process?.force_exit();
        this.#process = null;
        this.#cards.clear();
    }

    // True while nvidia-smi is still loading, which takes a second or two.
    get pending() {
        return this.#process !== null && this.#cards.size === 0 &&
            GLib.get_monotonic_time() - this.#startTime < STARTUP_SECONDS * 1e6;
    }

    // A card that stopped reporting keeps its place but loses its old numbers.
    get cards() {
        const oldest = GLib.get_monotonic_time() - (this.#interval * 2 + 3) * 1e6;
        return [...this.#cards.values()].map(({card, time}) =>
            time >= oldest ? card : {id: card.id, name: card.name, temperature: null, usage: null});
    }

    #readLines(process, cancellable) {
        const stream = new Gio.DataInputStream({base_stream: process.get_stdout_pipe()});
        const next = () => stream.read_line_async(GLib.PRIORITY_DEFAULT, cancellable, (_, result) => {
            let line = null;
            try {
                [line] = stream.read_line_finish_utf8(result);
            } catch {
                // Cancelled by stop(), or the pipe broke: both end the loop below.
            }
            if (cancellable.is_cancelled())
                return;
            if (line === null) {
                this.#process = null;
                process.force_exit();
                this.#scheduleRetry();
                return;
            }
            const card = parseNvidiaLine(line);
            if (card) {
                this.#cards.set(card.id, {card, time: GLib.get_monotonic_time()});
                this.#retrySeconds = FIRST_RETRY_SECONDS;
            }
            next();
        });
        next();
    }

    #scheduleRetry() {
        this.#retryId = GLib.timeout_add_seconds(GLib.PRIORITY_LOW, this.#retrySeconds, () => {
            this.#retryId = 0;
            this.start();
            return GLib.SOURCE_REMOVE;
        });
        // A driver that is missing or broken should not cost a new process every 30 seconds.
        this.#retrySeconds = Math.min(this.#retrySeconds * 2, LAST_RETRY_SECONDS);
    }
}
