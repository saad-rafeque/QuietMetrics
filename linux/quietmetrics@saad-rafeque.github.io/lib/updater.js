import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import Soup from 'gi://Soup?version=3.0';

import {readText} from './files.js';
import {
    chooseUpdate, compareVersions, isGenuine, parseVersion, publishedHash, restoreUpdate, saveUpdate, updatesFromFeed,
    PACKAGE,
} from './release.js';

const RELEASES = 'https://api.github.com/repos/saad-rafeque/QuietMetrics/releases?per_page=30';
const FEED = 'https://github.com/saad-rafeque/QuietMetrics/releases.atom';
const FEED_TRIES = 5;
const DAY = 24 * 60 * 60;
const FIRST_CHECK_SECONDS = 60;
const RECHECK_SECONDS = 60 * 60;
const MAX_BYTES = 20 * 2 ** 20;

function run(argv, cancellable) {
    return new Promise((resolve, reject) => {
        const process = Gio.Subprocess.new(argv,
            Gio.SubprocessFlags.STDOUT_SILENCE | Gio.SubprocessFlags.STDERR_SILENCE);
        process.wait_check_async(cancellable, (_, result) => {
            try {
                resolve(process.wait_check_finish(result));
            } catch (error) {
                reject(error);
            }
        });
    });
}

function remove(path) {
    return run(['rm', '-rf', '--', path], null).catch(() => {});
}

// Asks GitHub once a day, and whenever the user asks, whether there is a newer release. It
// downloads nothing else until install() is called, which happens only when the user clicks Install.
export class Updater {
    #settings;
    #uuid;
    #installed;
    #onUpdate;
    #onReady;
    #session = new Soup.Session({user_agent: 'QuietMetrics', timeout: 30});
    #cancellable = new Gio.Cancellable();
    #timeoutId = 0;
    #checking = null;

    #fetch;

    // fetch is replaced in tests, which have no release to download.
    constructor({settings, uuid, installed, onUpdate, onReady, fetch = null}) {
        this.#fetch = fetch ?? (url => this.#download(url));
        this.#settings = settings;
        this.#uuid = uuid;
        this.#installed = installed;
        this.#onUpdate = onUpdate;
        this.#onReady = onReady;
    }

    start() {
        this.scheduleChecks();
        this.#restore().catch(error => console.warn(`QuietMetrics: ${error.message}`));
    }

    // Brings back what was known before the screen was locked.
    async #restore() {
        const onDisk = parseVersion(await this.#versionIn(this.#target));
        if (this.#cancellable.is_cancelled())
            return;
        const running = parseVersion(this.#installed);
        if (onDisk && running && compareVersions(onDisk, running) > 0) {
            this.#onReady();
            return;
        }
        const update = restoreUpdate(this.#settings.get_string('available-update'), this.#installed);
        if (update)
            this.#onUpdate(update);
    }

    // Starts or stops the daily check, as the user chose in the settings.
    scheduleChecks() {
        this.#unschedule();
        if (this.#settings.get_boolean('check-updates'))
            this.#schedule(FIRST_CHECK_SECONDS);
    }

    #unschedule() {
        if (this.#timeoutId)
            GLib.source_remove(this.#timeoutId);
        this.#timeoutId = 0;
    }

    stop() {
        this.#unschedule();
        this.#cancellable.cancel();
        this.#session.abort();
    }

    #schedule(seconds) {
        this.#timeoutId = GLib.timeout_add_seconds(GLib.PRIORITY_LOW, seconds, () => {
            this.#timeoutId = 0;
            this.#checkIfDue().catch(error => {
                // Being offline is normal; the next hourly turn tries again.
                if (!this.#cancellable.is_cancelled())
                    console.debug(`QuietMetrics: update check failed: ${error.message}`);
            }).finally(() => {
                // The user may have switched the daily check off and on during this one.
                if (!this.#cancellable.is_cancelled() && !this.#timeoutId && this.#settings.get_boolean('check-updates'))
                    this.#schedule(RECHECK_SECONDS);
            });
            return GLib.SOURCE_REMOVE;
        });
    }

    async #checkIfDue() {
        const now = Math.floor(GLib.get_real_time() / 1e6);
        const last = Number(this.#settings.get_int64('last-update-check'));
        // A clock that was set back must not stop checks, so a future time counts as due.
        if (last <= now && now - last < DAY)
            return;
        const update = await this.checkNow();
        if (update && !this.#cancellable.is_cancelled())
            this.#onUpdate(update);
    }

    // Resolves to the newer release, or to null when this one is up to date.
    // The daily check and the button share one request when they meet.
    checkNow() {
        this.#checking ??= this.#checkAndRemember().finally(() => (this.#checking = null));
        return this.#checking;
    }

    async #checkAndRemember() {
        const update = await this.check();
        if (!this.#cancellable.is_cancelled()) {
            this.#settings.set_int64('last-update-check', Math.floor(GLib.get_real_time() / 1e6));
            this.#settings.set_string('available-update', update ? saveUpdate(update) : '');
        }
        return update;
    }

    async check() {
        let update;
        try {
            update = chooseUpdate(JSON.parse(await this.#fetchText(RELEASES)), this.#installed);
        } catch (error) {
            if (this.#cancellable.is_cancelled())
                throw error;
            // GitHub's API allows 60 requests an hour for each address, and some
            // providers put many customers behind one. The feed has no such limit.
            update = await this.#checkFeed();
        }
        if (!update)
            return null;
        // Already in place and waiting for the next login.
        const onDisk = parseVersion(await this.#versionIn(this.#target));
        return onDisk && compareVersions(onDisk, update.version) >= 0 ? null : update;
    }

    async #fetchText(url) {
        return new TextDecoder().decode((await this.#fetch(url)).toArray());
    }

    async #checkFeed() {
        const updates = updatesFromFeed(await this.#fetchText(FEED), this.#installed);
        for (const update of updates.slice(0, FEED_TRIES)) {
            try {
                if (publishedHash(await this.#fetchText(update.sumsUrl)))
                    return update;
            } catch (error) {
                if (this.#cancellable.is_cancelled() || !/^HTTP 404$/.test(error.message))
                    throw error;
                // A release without checksums cannot be installed, so try the one before it.
            }
        }
        return null;
    }

    // The running copy is already in memory, so replacing its folder changes
    // nothing until the next login. GNOME Shell's own "extension-updates" folder
    // is not used: Shell ignores it unless the Extensions app is installed.
    get #target() {
        return GLib.build_filenamev([GLib.get_user_data_dir(), 'gnome-shell', 'extensions', this.#uuid]);
    }

    async #versionIn(directory) {
        try {
            const metadata = JSON.parse(await readText(`${directory}/metadata.json`, this.#cancellable));
            return metadata.uuid === this.#uuid ? metadata['version-name'] : null;
        } catch {
            return null;
        }
    }

    async install(update) {
        const [file, sums] = await Promise.all([this.#fetch(update.url), this.#fetch(update.sumsUrl)]);
        const sha256 = GLib.compute_checksum_for_bytes(GLib.ChecksumType.SHA256, file);
        if (!isGenuine(sha256, new TextDecoder().decode(sums.toArray()), update.digest))
            throw new Error('The downloaded file does not match its published checksum');

        // Unpack beside the target, so a half-finished update can never be installed.
        const parent = GLib.path_get_dirname(GLib.path_get_dirname(this.#target));
        const work = GLib.build_filenamev([parent, `quietmetrics-update-${GLib.uuid_string_random()}`]);
        if (GLib.mkdir_with_parents(work, 0o700) !== 0)
            throw new Error('Cannot create a folder for the update');
        try {
            const archive = `${work}/${PACKAGE}`;
            await new Promise((resolve, reject) => {
                Gio.File.new_for_path(archive).replace_contents_bytes_async(file, null, false,
                    Gio.FileCreateFlags.NONE, this.#cancellable, (target, result) => {
                        try {
                            resolve(target.replace_contents_finish(result));
                        } catch (error) {
                            reject(error);
                        }
                    });
            });
            await run(['unzip', '-q', archive, '-d', `${work}/new`], this.#cancellable);
            if (await this.#versionIn(`${work}/new`) !== update.name)
                throw new Error('The downloaded file is not the expected version');
            if (GLib.file_test(`${work}/new/schemas`, GLib.FileTest.IS_DIR))
                await run(['glib-compile-schemas', '--strict', `${work}/new/schemas`], this.#cancellable);
            GLib.mkdir_with_parents(GLib.path_get_dirname(this.#target), 0o755);
            // Not cancellable from here on: a half-done swap would leave no extension.
            const hadOld = GLib.file_test(this.#target, GLib.FileTest.EXISTS);
            if (hadOld)
                await run(['mv', '-T', '--', this.#target, `${work}/old`], null);
            try {
                await run(['mv', '-T', '--', `${work}/new`, this.#target], null);
            } catch (error) {
                if (hadOld)
                    await run(['mv', '-T', '--', `${work}/old`, this.#target], null);
                throw error;
            }
        } finally {
            await remove(work);
        }
    }

    #download(url) {
        return new Promise((resolve, reject) => {
            const message = Soup.Message.new('GET', url);
            this.#session.send_and_read_async(message, GLib.PRIORITY_LOW, this.#cancellable, (session, result) => {
                try {
                    const bytes = session.send_and_read_finish(result);
                    // GitHub redirects downloads to its storage host, which must be HTTPS too.
                    if (message.get_uri().get_scheme() !== 'https')
                        throw new Error('The download left HTTPS');
                    if (message.get_status() !== Soup.Status.OK)
                        throw new Error(`HTTP ${message.get_status()}`);
                    if (bytes.get_size() > MAX_BYTES)
                        throw new Error('The download is too large');
                    resolve(bytes);
                } catch (error) {
                    reject(error);
                }
            });
        });
    }
}
