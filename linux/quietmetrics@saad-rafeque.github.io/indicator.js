import Clutter from 'gi://Clutter';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import GObject from 'gi://GObject';
import Shell from 'gi://Shell';
import St from 'gi://St';

import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';

import * as Format from './lib/format.js';

const WAITING = '–';
const HIGH_COLOR = '#ffb74d';
const ICON_COLORS = {
    white: null, blue: '#8ab4f8', teal: '#80cbc4', green: '#a5d6a7', amber: '#ffcc80', purple: '#cfbcff',
};
const GROUPS = {
    cpu: {name: 'CPU', icons: ['cpu']},
    memory: {name: 'RAM', icons: ['memory']},
    swap: {name: 'Swap', icons: ['swap']},
    gpu: {name: 'GPU', icons: ['gpu']},
    network: {name: 'Net', icons: ['up', 'down']},
};

export const Indicator = GObject.registerClass(
class QuietMetricsIndicator extends PanelMenu.Button {
    constructor(extension, settings) {
        super(0.5, 'QuietMetrics');
        this._settings = settings;
        this._path = extension.path;
        this._sample = null;
        this._icons = new Map();

        this._box = new St.BoxLayout();
        this.add_child(this._box);

        this.menu.box.add_style_class_name('quietmetrics-menu');
        this._rows = new Map();
        this._system = new PopupMenu.PopupMenuSection();
        this.menu.addMenuItem(this._system);
        this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());
        this.updateItem = new PopupMenu.PopupImageMenuItem('', this._icon('update'));
        this.updateItem.visible = false;
        this.menu.addMenuItem(this.updateItem);
        const monitor = ['org.gnome.SystemMonitor.desktop', 'gnome-system-monitor.desktop',
            'gnome-system-monitor_gnome-system-monitor.desktop']
            .map(id => Shell.AppSystem.get_default().lookup_app(id)).find(app => app);
        if (monitor)
            this.menu.addAction('System Monitor', () => monitor.activate(), this._icon('monitor'));
        this.menu.addAction('Settings', () => extension.openPreferences(), this._icon('settings'));
        this.menu.connect('open-state-changed', (_, open) => {
            if (open)
                this._updateMenu();
        });
        // GNOME gives each side of the top bar less than half the screen. When the readings
        // need more, step 1 drops the names and step 2 also uses the default sizes, because
        // the alternative is cut-off text or system icons pushed off the screen.
        this._compact = 0;
        this._compactId = 0;
        this._box.connect('notify::allocation', () => this._checkRoom());
        this.connect('destroy', () => {
            if (this._compactId)
                GLib.source_remove(this._compactId);
            this._compactId = 0;
        });
        this.rebuild();
    }

    _checkRoom() {
        const side = this.container.get_parent();
        if (this._compact === 2 || this._compactId || !side || this._box.width <= 0)
            return;
        const cutOff = this._box.width < this._box.get_preferred_width(-1)[1] - 1;
        const tooWide = side.width > 0 && side.width < side.get_preferred_width(-1)[0] - 1;
        if (!cutOff && !tooWide)
            return;
        // Children cannot be replaced while they are being laid out.
        this._compactId = GLib.idle_add(GLib.PRIORITY_DEFAULT, () => {
            this._compactId = 0;
            this._compact++;
            this._build();
            return GLib.SOURCE_REMOVE;
        });
    }

    _icon(name) {
        if (!this._icons.has(name))
            this._icons.set(name, Gio.icon_new_for_string(`${this._path}/icons/${name}-symbolic.svg`));
        return this._icons.get(name);
    }

    _label(text, styleClass) {
        return new St.Label({text, style_class: styleClass, y_align: Clutter.ActorAlign.CENTER});
    }

    // Builds the top bar again from the settings. Runs only when a setting changes.
    rebuild() {
        this._compact = 0;
        this._build();
    }

    _build() {
        const settings = this._settings;
        const style = settings.get_string('label-style');
        const background = settings.get_string('background');
        const size = key => this._compact === 2
            ? Math.min(settings.get_int(key), settings.get_default_value(key).deepUnpack()) : settings.get_int(key);
        const color = ICON_COLORS[settings.get_string('icon-color')];
        const icon = name => new St.Icon({
            gicon: this._icon(name), icon_size: size('icon-size'), style_class: 'quietmetrics-icon',
            style: color ? `color: ${color};` : null, y_align: Clutter.ActorAlign.CENTER,
        });

        this._box.destroy_all_children();
        this._box.style_class = background === 'none' ? '' : `quietmetrics-${background}`;
        this._box.style = `spacing: ${size('spacing')}px; font-size: ${size('text-size') / 100}em;`;
        this._chips = new Map();
        // Names missing from the saved order are added, unknown ones dropped.
        const order = [...new Set([...settings.get_strv('order'), ...Object.keys(GROUPS)])].filter(key => GROUPS[key]);
        for (const key of order) {
            const {name, icons} = GROUPS[key];
            const chip = new St.BoxLayout({style_class: 'quietmetrics-chip', accessible_name: name, visible: false});
            if (style !== 'icon' && !this._compact)
                chip.add_child(this._label(name, 'quietmetrics-name'));
            const values = icons.map(iconName => {
                // Upload and download need their arrows even in text style.
                if (style !== 'text' || this._compact || icons.length > 1)
                    chip.add_child(icon(iconName));
                const value = this._label(WAITING, 'quietmetrics-value');
                chip.add_child(value);
                return {label: value, widest: 0, template: key === 'network' ? '88.8 MB' : '88%'};
            });
            this._box.add_child(chip);
            this._chips.set(key, {chip, values});
        }
        // With nothing else to show, this icon keeps the menu reachable.
        this._placeholder = icon('monitor');
        this._box.add_child(this._placeholder);
        this._updateBar();
        if (this.menu.isOpen)
            this._updateMenu();
    }

    update(sample) {
        this._sample = sample;
        this._updateBar();
        if (this.menu.isOpen)
            this._updateMenu();
    }

    _temperature(celsius) {
        return Format.temperature(celsius, this._settings.get_boolean('fahrenheit'));
    }

    _rate(value) {
        return Format.rate(value, this._settings.get_boolean('network-bits'));
    }

    // For every icon in a group, a list of {text, high} parts. Null hides the group.
    _barContent() {
        const sample = this._sample;
        const show = key => this._settings.get_boolean(`show-${key}`);
        const highUsage = this._settings.get_int('high-usage');
        const hot = this._settings.get_int('hot-temperature');
        const short = value => Format.shortTemperature(value, this._settings.get_boolean('fahrenheit'));
        const plain = text => [{text, high: false}];
        const content = {cpu: null, memory: null, swap: null, gpu: null, network: null};

        if (show('cpu') || show('cpu-temp')) {
            const parts = [];
            if (show('cpu'))
                parts.push({text: sample ? Format.percent(sample.cpu) : WAITING, high: sample?.cpu >= highUsage});
            // A computer without this sensor shows nothing instead of a permanent N/A.
            if (show('cpu-temp') && sample && sample.cpuTemperature !== null)
                parts.push({text: short(sample.cpuTemperature), high: sample.cpuTemperature >= hot});
            if (parts.length)
                content.cpu = [parts];
        }
        const usage = value => sample ? [{text: Format.percent(value), high: value >= highUsage}] : plain(WAITING);
        if (show('memory'))
            content.memory = [usage(sample?.memory?.percent)];
        // Swap that is switched off has nothing to report.
        if (show('swap') && sample?.swap?.total !== 0)
            content.swap = [usage(sample?.swap?.percent)];

        if (this._settings.get_boolean('gpu-monitoring') && (show('gpu-temp') || show('gpu-usage'))) {
            let gpus = sample?.gpus ?? [];
            if (this._settings.get_string('gpu-mode') === 'hottest' && gpus.length > 1) {
                const highest = key => gpus.reduce((most, gpu) => gpu[key] > (most ?? -Infinity) ? gpu[key] : most, null);
                gpus = [{usage: highest('usage'), temperature: highest('temperature')}];
            }
            const both = show('gpu-temp') && show('gpu-usage');
            const parts = [];
            for (const gpu of gpus) {
                if (both && parts.length)
                    parts.push({text: '·', high: false});
                if (gpu.asleep) {
                    parts.push({text: 'Asleep', high: false});
                    continue;
                }
                if (show('gpu-usage'))
                    parts.push({text: Format.percent(gpu.usage), high: gpu.usage >= highUsage});
                if (show('gpu-temp'))
                    parts.push({text: short(gpu.temperature), high: gpu.temperature >= hot});
            }
            if (parts.length)
                content.gpu = [parts];
            else if (!sample || sample.gpuPending)
                content.gpu = [plain(WAITING)];
        }

        if (show('network')) {
            // The arrows already say this is a speed, so "/s" is left out to save room.
            content.network = ['upload', 'download'].map(key => {
                if (!sample)
                    return plain(WAITING);
                return plain(sample.network.name ? this._rate(sample.network[key]).replace('/s', '') : 'Offline');
            });
        }
        return content;
    }

    _updateBar() {
        const content = this._barContent();
        for (const [key, {chip, values}] of this._chips) {
            chip.visible = content[key] !== null;
            content[key]?.forEach((parts, index) => this._setValue(values[index], parts));
        }
        this._placeholder.visible = !Object.values(content).some(Boolean);
    }

    _setValue(value, parts) {
        const {label} = value;
        const markup = parts.map(({text, high}) => high ? `<span foreground="${HIGH_COLOR}">${text}</span>` : text).join('  ');
        // Unchanged text costs no redraw.
        if (value.markup !== markup) {
            value.markup = markup;
            label.clutter_text.set_markup(markup);
            // Keep the widest size seen, so the bar does not shift as numbers grow and shrink.
            // Room for a common long value is kept from the start.
            // set_width() moves minimum and natural width together: a minimum above the natural
            // width makes Clutter abort, which would take the whole desktop down.
            if (label.get_stage()) {
                label.set_width(-1);
                if (!value.widest) {
                    label.text = value.template;
                    value.widest = label.get_preferred_width(-1)[1];
                    label.clutter_text.set_markup(markup);
                }
                value.widest = Math.max(value.widest, label.get_preferred_width(-1)[1]);
                label.set_width(value.widest);
            }
        }
    }

    _setHigh(actor, high) {
        if (high)
            actor.add_style_class_name('quietmetrics-high');
        else
            actor.remove_style_class_name('quietmetrics-high');
    }

    _setRow(key, {icon, title, value, detail = '', percent = null, high = false}) {
        let row = this._rows.get(key);
        if (!row) {
            const item = new PopupMenu.PopupBaseMenuItem({activate: false, hover: false, can_focus: false});
            item.add_style_class_name('quietmetrics-row');
            item.add_child(new St.Icon({
                gicon: this._icon(icon), style_class: 'quietmetrics-row-icon', y_align: Clutter.ActorAlign.CENTER,
            }));
            const column = new St.BoxLayout({vertical: true, x_expand: true});
            const top = new St.BoxLayout({x_expand: true});
            row = {
                item,
                title: this._label('', 'quietmetrics-row-title'),
                value: this._label('', 'quietmetrics-row-value'),
                detail: this._label('', 'quietmetrics-row-detail'),
                track: new St.Widget({
                    style_class: 'quietmetrics-track', x_expand: true, layout_manager: new Clutter.BinLayout(),
                }),
                fill: new St.Widget({style_class: 'quietmetrics-fill', x_expand: true}),
            };
            row.title.x_expand = true;
            row.detail.opacity = 178;
            row.track.add_child(row.fill);
            top.add_child(row.title);
            top.add_child(row.value);
            column.add_child(top);
            column.add_child(row.detail);
            column.add_child(row.track);
            item.add_child(column);
            this._system.addMenuItem(item);
            this._rows.set(key, row);
        }
        row.title.text = title;
        row.value.text = value;
        row.detail.text = detail;
        row.detail.visible = detail !== '';
        row.track.visible = percent !== null;
        row.fill.scale_x = Math.min(100, Math.max(0, percent ?? 0)) / 100;
        this._setHigh(row.fill, high);
    }

    _updateMenu() {
        const sample = this._sample;
        if (!sample)
            return;
        const highUsage = this._settings.get_int('high-usage');
        const hot = this._settings.get_int('hot-temperature');
        const usage = (key, title, reading) => this._setRow(key, {
            icon: key, title, value: Format.percent(reading?.percent), percent: reading?.percent ?? null,
            detail: reading ? `${Format.capacity(reading.used)} of ${Format.capacity(reading.total)}` : '',
            high: reading?.percent >= highUsage,
        });

        this._setRow('cpu', {
            icon: 'cpu', title: 'CPU', value: Format.percent(sample.cpu), percent: sample.cpu,
            detail: sample.cpuTemperature === null ? '' : this._temperature(sample.cpuTemperature),
            high: sample.cpu >= highUsage || sample.cpuTemperature >= hot,
        });
        usage('memory', 'Memory', sample.memory);
        if (sample.swap?.total === 0)
            this._setRow('swap', {icon: 'swap', title: 'Swap', value: 'Off'});
        else
            usage('swap', 'Swap', sample.swap);

        const ids = new Set(sample.gpus.map(gpu => `gpu-${gpu.id}`));
        for (const [key, {item}] of this._rows) {
            if (key.startsWith('gpu-') && !ids.has(key)) {
                item.destroy();
                this._rows.delete(key);
            }
        }
        const known = value => value !== null && value !== undefined;
        sample.gpus.forEach((gpu, index) => this._setRow(`gpu-${gpu.id}`, {
            icon: 'gpu',
            title: sample.gpus.length > 1 ? `${gpu.name} #${index + 1}` : gpu.name,
            value: gpu.asleep ? 'Asleep' : `${Format.percent(gpu.usage)}  ·  ${this._temperature(gpu.temperature)}`,
            percent: gpu.usage,
            detail: [
                known(gpu.memoryUsed) && known(gpu.memoryTotal)
                    ? `${Format.capacity(gpu.memoryUsed)} of ${Format.capacity(gpu.memoryTotal)}` : null,
                known(gpu.fanPercent) ? `Fan ${Format.percent(gpu.fanPercent)}` : null,
                known(gpu.power) ? `${Math.round(gpu.power)} W` : null,
            ].filter(Boolean).join('  ·  '),
            high: gpu.temperature >= hot || gpu.usage >= highUsage,
        }));

        const {network, disk, storage} = sample;
        this._setRow('network', {
            icon: 'network', title: 'Network', value: network.name ? `↓ ${this._rate(network.download)}` : 'Offline',
            detail: network.name ? `${network.name}  ·  ↑ ${this._rate(network.upload)}` : '',
        });
        const used = storage && storage.total > 0 ? 100 * (storage.total - storage.free) / storage.total : null;
        this._setRow('disk', {
            icon: 'disk', title: 'Disk', value: storage ? `${Format.capacity(storage.free)} free` : Format.UNKNOWN,
            detail: `Read ${Format.rate(disk.read)}  ·  Write ${Format.rate(disk.write)}`,
            percent: used, high: used >= highUsage,
        });
        // GPUs can appear after the other rows, so the order is set here.
        ['cpu', 'memory', 'swap', ...ids, 'network', 'disk'].forEach((key, index) =>
            this._system.box.set_child_at_index(this._rows.get(key).item, index));
    }
});
