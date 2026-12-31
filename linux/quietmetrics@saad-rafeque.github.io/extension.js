import GLib from 'gi://GLib';

import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import * as MessageTray from 'resource:///org/gnome/shell/ui/messageTray.js';

import {Indicator} from './indicator.js';
import {Sampler} from './lib/sampler.js';
import {Updater} from './lib/updater.js';

// Settings of the updater itself; they do not change what is on screen.
const UPDATER_KEYS = ['last-update-check', 'available-update', 'notified-version'];
const RESTART_DELAY_MS = 400;
const READY = {text: 'Log out to finish updating', clickable: false, highlight: true};
const NOTHING_TO_UPDATE = {text: 'Check for updates', clickable: true};

export default class QuietMetricsExtension extends Extension {
    enable() {
        this._settings = this.getSettings();
        this._createIndicator();
        this._startSampler();
        this._startUpdater();
        this._settings.connectObject('changed', (_, key) => this._onSettingChanged(key), this);
    }

    _createIndicator() {
        this._indicator?.destroy();
        this._indicator = new Indicator(this, this._settings);
        this._indicator.connect('update-clicked', () => this._update ? this._installUpdate() : this._checkForUpdate());
        this._indicator.menu.connect('open-state-changed', (_, open) => {
            // The answer to a check is read by now, and would be out of date the next time.
            if (!open && this._updateState?.brief)
                this._setUpdateState(NOTHING_TO_UPDATE);
        });
        const position = this._settings.get_string('panel-position');
        // First on the right, next to the system icons; last on the left and in the center.
        Main.panel.addToStatusArea(this.uuid, this._indicator, position === 'right' ? 0 : -1, position);
        if (this._sample)
            this._indicator.update(this._sample);
        this._showUpdateState();
    }

    _onSettingChanged(key) {
        if (UPDATER_KEYS.includes(key))
            return;
        if (key === 'panel-position') {
            this._createIndicator();
            return;
        }
        if (key === 'check-updates') {
            this._updater.scheduleChecks();
            return;
        }
        if (key === 'interval' || key === 'gpu-monitoring') {
            // Holding a spin button sends many changes; restart once, after the last one.
            this._cancelRestart();
            this._restartId = GLib.timeout_add(GLib.PRIORITY_DEFAULT, RESTART_DELAY_MS, () => {
                this._restartId = 0;
                this._startSampler();
                return GLib.SOURCE_REMOVE;
            });
        }
        this._indicator.rebuild();
    }

    _cancelRestart() {
        if (this._restartId)
            GLib.source_remove(this._restartId);
        this._restartId = 0;
    }

    disable() {
        this._settings.disconnectObject(this);
        this._cancelRestart();
        this._sampler.stop();
        this._sampler = null;
        this._sample = null;
        this._updater.stop();
        this._updater = null;
        this._update = null;
        this._updateState = null;
        this._source?.destroy();
        this._source = null;
        this._indicator.destroy();
        this._indicator = null;
        this._settings = null;
    }

    _startSampler() {
        this._sampler?.stop();
        this._sampler = new Sampler({
            interval: this._settings.get_int('interval'),
            gpu: this._settings.get_boolean('gpu-monitoring'),
            onSample: sample => {
                this._sample = sample;
                this._indicator?.update(sample);
            },
        });
        this._sampler.start();
    }

    _startUpdater() {
        this._installing = false;
        this._updater = new Updater({
            settings: this._settings,
            uuid: this.uuid,
            installed: this.metadata['version-name'],
            onUpdate: update => this._offerUpdate(update),
            onReady: () => this._setUpdateState(READY),
        });
        this._updater.start();
    }

    // Kept here, so the menu shows the same thing after the indicator is rebuilt.
    _setUpdateState(state) {
        this._updateState = state;
        this._showUpdateState();
    }

    _showUpdateState() {
        this._indicator.setUpdateState(this._updateState ?? NOTHING_TO_UPDATE);
    }

    async _checkForUpdate() {
        const updater = this._updater;
        this._setUpdateState({text: 'Checking…', clickable: false});
        let state = {text: 'Up to date', clickable: true, brief: true};
        try {
            const update = await updater.checkNow();
            if (updater !== this._updater)
                return;
            if (update) {
                this._offerUpdate(update);
                return;
            }
        } catch (error) {
            if (updater !== this._updater)
                return;
            console.warn(`QuietMetrics: update check failed: ${error.message}`);
            state = {text: 'Check failed, retry', clickable: true, brief: true};
        }
        this._setUpdateState(state);
    }

    _offerUpdate(update) {
        // The daily check can finish while an update is being installed.
        if (this._installing)
            return;
        this._update = update;
        this._setUpdateState({text: `Install ${update.name}`, clickable: true, highlight: true});
        // Whoever has the menu open already sees the button.
        if (this._indicator.menu.isOpen) {
            this._settings.set_string('notified-version', update.name);
            return;
        }
        // One notification for each version; after that the menu button is enough.
        if (this._settings.get_string('notified-version') === update.name)
            return;
        this._settings.set_string('notified-version', update.name);
        this._notify(`QuietMetrics ${update.name} is available`, 'Click Install to download it. It starts the next time you log in.', true);
    }

    _notify(title, body, offer = false) {
        if (!this._source) {
            this._source = new MessageTray.Source({title: 'QuietMetrics', iconName: 'software-update-available-symbolic'});
            this._source.connect('destroy', () => (this._source = null));
            Main.messageTray.add(this._source);
        }
        const notification = new MessageTray.Notification({source: this._source, title, body});
        if (offer)
            notification.addAction('Install', () => this._installUpdate());
        this._source.addNotification(notification);
    }

    async _installUpdate() {
        const updater = this._updater;
        const update = this._update;
        if (!updater || !update)
            return;
        // Cleared first, so a second click cannot start a second download.
        this._update = null;
        this._installing = true;
        this._setUpdateState({text: `Installing ${update.name}…`, clickable: false, highlight: true});
        try {
            await updater.install(update);
            if (updater !== this._updater)
                return;
            this._installing = false;
            this._setUpdateState(READY);
            this._notify(`QuietMetrics ${update.name} is ready`, 'Log out and back in to finish.');
        } catch (error) {
            if (updater !== this._updater)
                return;
            console.warn(`QuietMetrics: update failed: ${error.message}`);
            this._installing = false;
            this._update = update;
            this._setUpdateState({text: `Install ${update.name}`, clickable: true, highlight: true});
            this._notify('QuietMetrics was not updated', `${error.message}. Your current version still works.`);
        }
    }
}
