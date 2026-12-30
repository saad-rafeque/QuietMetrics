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
        this._indicator.updateItem.connect('activate', () => this._installUpdate());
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
            this._startUpdater();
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
        this._updater?.stop();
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
        this._updater?.stop();
        this._updater = null;
        this._update = null;
        this._updateState = null;
        this._showUpdateState();
        if (!this._settings.get_boolean('check-updates'))
            return;
        this._updater = new Updater({
            settings: this._settings,
            uuid: this.uuid,
            installed: this.metadata['version-name'],
            onUpdate: update => this._offerUpdate(update),
            onReady: () => this._setUpdateState('Log out to finish updating', false),
        });
        this._updater.start();
    }

    // Kept here, so the menu shows the same thing after the indicator is rebuilt.
    _setUpdateState(text, clickable) {
        this._updateState = {text, clickable};
        this._showUpdateState();
    }

    _showUpdateState() {
        const {updateItem} = this._indicator;
        updateItem.visible = Boolean(this._updateState);
        if (this._updateState) {
            updateItem.label.text = this._updateState.text;
            updateItem.setSensitive(this._updateState.clickable);
        }
    }

    _offerUpdate(update) {
        this._update = update;
        this._setUpdateState(`Update to ${update.name}`, true);
        // One notification for each version; after that the menu item is enough.
        if (this._settings.get_string('notified-version') === update.name)
            return;
        this._settings.set_string('notified-version', update.name);
        this._notify(`QuietMetrics ${update.name} is available`, 'Click Update to download it. It starts the next time you log in.', true);
    }

    _notify(title, body, offer = false) {
        if (!this._source) {
            this._source = new MessageTray.Source({title: 'QuietMetrics', iconName: 'software-update-available-symbolic'});
            this._source.connect('destroy', () => (this._source = null));
            Main.messageTray.add(this._source);
        }
        const notification = new MessageTray.Notification({source: this._source, title, body});
        if (offer)
            notification.addAction('Update', () => this._installUpdate());
        this._source.addNotification(notification);
    }

    async _installUpdate() {
        const updater = this._updater;
        const update = this._update;
        if (!updater || !update)
            return;
        // Cleared first, so a second click cannot start a second download.
        this._update = null;
        this._setUpdateState(`Downloading ${update.name}…`, false);
        try {
            await updater.install(update);
            if (updater !== this._updater)
                return;
            this._setUpdateState('Log out to finish updating', false);
            this._notify(`QuietMetrics ${update.name} is ready`, 'Log out and back in to finish.');
        } catch (error) {
            if (updater !== this._updater)
                return;
            console.warn(`QuietMetrics: update failed: ${error.message}`);
            this._update = update;
            this._setUpdateState(`Update to ${update.name}`, true);
            this._notify('QuietMetrics was not updated', `${error.message}. Your current version still works.`);
        }
    }
}
