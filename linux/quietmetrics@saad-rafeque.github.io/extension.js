import Clutter from 'gi://Clutter';
import Gio from 'gi://Gio';
import GObject from 'gi://GObject';
import Shell from 'gi://Shell';
import St from 'gi://St';

import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
import * as MessageTray from 'resource:///org/gnome/shell/ui/messageTray.js';
import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';

import * as Format from './lib/format.js';
import {Sampler} from './lib/sampler.js';
import {Updater} from './lib/updater.js';

const HIGH_USAGE = 90;

const Indicator = GObject.registerClass(
class QuietMetricsIndicator extends PanelMenu.Button {
    constructor(extension, settings) {
        super(0.5, 'QuietMetrics');
        this._settings = settings;
        this._path = extension.path;
        this._sample = null;

        this._box = new St.BoxLayout({style_class: 'quietmetrics-box'});
        this.add_child(this._box);
        this._readings = new Map();
        for (const [key, icon, label] of [
            ['cpu', 'cpu', 'CPU usage'],
            ['cpu-temp', 'thermometer', 'CPU temperature'],
            ['memory', 'memory', 'RAM usage'],
            ['swap', 'swap', 'Swap usage'],
            ['gpu-usage', 'gpu', 'GPU usage'],
            ['gpu-temp', 'gpu', 'GPU temperature'],
            ['upload', 'up', 'Upload speed'],
            ['download', 'down', 'Download speed'],
        ])
            this._addReading(key, icon, label);
        // With every reading switched off, this icon keeps the menu reachable.
        this._placeholder = new St.Icon({gicon: this._icon('cpu'), style_class: 'system-status-icon'});
        this._box.add_child(this._placeholder);

        this._rows = new Map();
        this._system = new PopupMenu.PopupMenuSection();
        this._gpus = new PopupMenu.PopupMenuSection();
        this.menu.addMenuItem(this._system);
        this.menu.addMenuItem(this._gpus);
        this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());
        this.updateItem = new PopupMenu.PopupMenuItem('');
        this.updateItem.visible = false;
        this.menu.addMenuItem(this.updateItem);
        const monitor = ['org.gnome.SystemMonitor.desktop', 'gnome-system-monitor.desktop',
            'gnome-system-monitor_gnome-system-monitor.desktop']
            .map(id => Shell.AppSystem.get_default().lookup_app(id)).find(app => app);
        if (monitor)
            this.menu.addAction('System Monitor', () => monitor.activate());
        this.menu.addAction('Settings', () => extension.openPreferences());
        this.menu.connect('open-state-changed', (_, open) => {
            if (open)
                this._updateMenu();
        });
        this.applySettings();
    }

    _icon(name) {
        return Gio.icon_new_for_string(`${this._path}/icons/${name}-symbolic.svg`);
    }

    _addReading(key, icon, accessibleName) {
        const box = new St.BoxLayout({style_class: 'quietmetrics-reading', accessible_name: accessibleName});
        box.add_child(new St.Icon({
            gicon: this._icon(icon), style_class: 'quietmetrics-icon', y_align: Clutter.ActorAlign.CENTER,
        }));
        const label = new St.Label({
            text: '…', style_class: `quietmetrics-label quietmetrics-${key}`, y_align: Clutter.ActorAlign.CENTER,
        });
        box.add_child(label);
        this._box.add_child(box);
        this._readings.set(key, {box, label});
    }

    applySettings() {
        const show = key => this._settings.get_boolean(`show-${key}`);
        const network = show('network');
        const gpu = this._settings.get_boolean('gpu-monitoring');
        const visible = {
            'cpu': show('cpu'), 'cpu-temp': show('cpu-temp'), 'memory': show('memory'), 'swap': show('swap'),
            'gpu-usage': gpu && show('gpu-usage'), 'gpu-temp': gpu && show('gpu-temp'),
            'upload': network, 'download': network,
        };
        for (const [key, {box}] of this._readings)
            box.visible = visible[key];
        this._placeholder.visible = !Object.values(visible).some(Boolean);
        if (this._sample)
            this.update(this._sample);
    }

    _setReading(key, text, high = false) {
        const {label} = this._readings.get(key);
        // Unchanged text costs no redraw.
        if (label.text !== text)
            label.text = text;
        if (high)
            label.add_style_class_name('quietmetrics-high');
        else
            label.remove_style_class_name('quietmetrics-high');
    }

    _temperature(celsius) {
        return Format.temperature(celsius, this._settings.get_boolean('fahrenheit'));
    }

    _rate(value) {
        return Format.rate(value, this._settings.get_boolean('network-bits'));
    }

    update(sample) {
        this._sample = sample;
        const hot = this._settings.get_int('hot-temperature');
        const usage = (key, value) => this._setReading(key, Format.percent(value), value >= HIGH_USAGE);
        usage('cpu', sample.cpu);
        usage('memory', sample.memory?.percent);
        usage('swap', sample.swap?.percent);
        this._setReading('cpu-temp', this._temperature(sample.cpuTemperature), sample.cpuTemperature >= hot);

        // The arrows already say this is a speed, so the top bar leaves out "/s" to save room.
        const network = value => sample.network.name ? this._rate(value).replace('/s', '') : 'Offline';
        this._setReading('upload', network(sample.network.upload));
        this._setReading('download', network(sample.network.download));

        const hottestOnly = this._settings.get_string('gpu-mode') === 'hottest';
        const gpus = (key, format, limit) => {
            let values = sample.gpus.map(gpu => gpu[key]);
            if (hottestOnly && values.length > 1)
                values = [Math.max(...values.map(value => value ?? -Infinity))];
            return [values.map(format).join(' ') || Format.UNKNOWN, values.some(value => value >= limit)];
        };
        this._setReading('gpu-usage', ...gpus('usage', Format.percent, Infinity));
        this._setReading('gpu-temp', ...gpus('temperature', value => this._temperature(value), hot));

        if (this.menu.isOpen)
            this._updateMenu();
    }

    _setRow(section, key, title, text) {
        let row = this._rows.get(key);
        if (!row) {
            const item = new PopupMenu.PopupBaseMenuItem({activate: false, hover: false, can_focus: false});
            const name = new St.Label({text: title, x_expand: true, style_class: 'quietmetrics-row-title'});
            const value = new St.Label({style_class: 'quietmetrics-row-value'});
            item.add_child(name);
            item.add_child(value);
            section.addMenuItem(item);
            row = {name, value};
            this._rows.set(key, row);
        }
        row.name.text = title;
        row.value.text = text;
    }

    _updateMenu() {
        const sample = this._sample;
        if (!sample)
            return;
        const used = usage => usage
            ? `${Format.percent(usage.percent)}  ·  ${Format.capacity(usage.used)} of ${Format.capacity(usage.total)}`
            : Format.UNKNOWN;
        const system = (key, title, text) => this._setRow(this._system, key, title, text);
        system('cpu', 'CPU', sample.cpuTemperature === null
            ? Format.percent(sample.cpu)
            : `${Format.percent(sample.cpu)}  ·  ${this._temperature(sample.cpuTemperature)}`);
        system('memory', 'RAM', used(sample.memory));
        system('swap', 'Swap', sample.swap?.total === 0 ? 'Off' : used(sample.swap));
        system('network', sample.network.name ? `Network (${sample.network.name})` : 'Network',
            sample.network.name
                ? `↑ ${this._rate(sample.network.upload)}  ·  ↓ ${this._rate(sample.network.download)}`
                : 'Offline');
        system('disk', 'Disk', `Read ${Format.rate(sample.disk.read)}  ·  Write ${Format.rate(sample.disk.write)}`);
        system('storage', 'Storage free', sample.storage
            ? `${Format.capacity(sample.storage.free)} of ${Format.capacity(sample.storage.total)}` : Format.UNKNOWN);
        system('uptime', 'Uptime', Format.duration(sample.uptime));

        const ids = sample.gpus.map(gpu => gpu.id).join(' ');
        if (ids !== this._gpuIds) {
            this._gpuIds = ids;
            this._gpus.removeAll();
            for (const key of [...this._rows.keys()].filter(name => name.startsWith('gpu-')))
                this._rows.delete(key);
            if (ids)
                this._gpus.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());
        }
        sample.gpus.forEach((gpu, index) => {
            const title = sample.gpus.length > 1 ? `${index + 1}: ${gpu.name}` : gpu.name;
            const known = value => value !== null && value !== undefined;
            const details = [
                known(gpu.memoryUsed) && known(gpu.memoryTotal)
                    ? `VRAM ${Format.capacity(gpu.memoryUsed)} of ${Format.capacity(gpu.memoryTotal)}` : null,
                known(gpu.fanPercent) ? `Fan ${Format.percent(gpu.fanPercent)}` : null,
                known(gpu.power) ? `${Math.round(gpu.power)} W` : null,
            ].filter(Boolean).join('  ·  ');
            this._setRow(this._gpus, `gpu-${gpu.id}`, title, gpu.asleep
                ? 'Asleep' : `${this._temperature(gpu.temperature)}  ·  ${Format.percent(gpu.usage)}`);
            this._setRow(this._gpus, `gpu-${gpu.id}-details`, '', details);
        });
    }
});

export default class QuietMetricsExtension extends Extension {
    enable() {
        this._settings = this.getSettings();
        this._indicator = new Indicator(this, this._settings);
        Main.panel.addToStatusArea(this.uuid, this._indicator, 0, 'right');
        this._startSampler();
        this._indicator.updateItem.connect('activate', () => this._installUpdate());
        this._startUpdater();
        this._settings.connectObject('changed', (_, key) => {
            if (key === 'interval' || key === 'gpu-monitoring')
                this._startSampler();
            if (key === 'check-updates')
                this._startUpdater();
            this._indicator.applySettings();
        }, this);
    }

    disable() {
        this._settings.disconnectObject(this);
        this._sampler.stop();
        this._sampler = null;
        this._updater?.stop();
        this._updater = null;
        this._update = null;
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
            onSample: sample => this._indicator?.update(sample),
        });
        this._sampler.start();
    }
    _startUpdater() {
        this._updater?.stop();
        this._updater = null;
        if (!this._settings.get_boolean('check-updates'))
            return;
        this._updater = new Updater({
            settings: this._settings,
            uuid: this.uuid,
            installed: this.metadata['version-name'],
            onUpdate: update => this._offerUpdate(update),
        });
        this._updater.start();
    }

    _offerUpdate(update) {
        this._update = update;
        const {updateItem} = this._indicator;
        updateItem.label.text = `Update to ${update.name}`;
        updateItem.setSensitive(true);
        updateItem.visible = true;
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
        this._indicator.updateItem.setSensitive(false);
        try {
            await updater.install(update);
            if (updater !== this._updater)
                return;
            this._indicator.updateItem.label.text = `${update.name} is ready: log out to finish`;
            this._notify(`QuietMetrics ${update.name} is ready`, 'Log out and back in to finish.');
        } catch (error) {
            if (updater !== this._updater)
                return;
            console.warn(`QuietMetrics: update failed: ${error.message}`);
            this._update = update;
            this._indicator.updateItem.setSensitive(true);
            this._notify('QuietMetrics was not updated', `${error.message}. Your current version still works.`);
        }
    }
}
