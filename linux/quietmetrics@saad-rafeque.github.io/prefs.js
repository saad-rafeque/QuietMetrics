import Adw from 'gi://Adw';
import Gio from 'gi://Gio';
import Gtk from 'gi://Gtk';

import {ExtensionPreferences} from 'resource:///org/gnome/Shell/Extensions/js/extensions/prefs.js';

const NAMES = {cpu: 'CPU', memory: 'RAM', swap: 'Swap', gpu: 'GPU', network: 'Network'};

export default class QuietMetricsPreferences extends ExtensionPreferences {
    fillPreferencesWindow(window) {
        const settings = this.getSettings();
        window.set_default_size(620, 720);

        const page = (title, iconName) => {
            const result = new Adw.PreferencesPage({title, icon_name: iconName});
            window.add(result);
            return result;
        };
        const group = (parent, title, description = '') => {
            const result = new Adw.PreferencesGroup({title, description});
            parent.add(result);
            return result;
        };
        const toggle = (parent, key, title, subtitle = '') => {
            const row = new Adw.SwitchRow({title, subtitle});
            settings.bind(key, row, 'active', Gio.SettingsBindFlags.DEFAULT);
            parent.add(row);
        };
        const number = (parent, key, title, lower, upper) => {
            const row = new Adw.SpinRow({title, adjustment: new Gtk.Adjustment({lower, upper, step_increment: 1})});
            settings.bind(key, row, 'value', Gio.SettingsBindFlags.DEFAULT);
            parent.add(row);
        };
        // Choices are listed in the same order as the enum in the settings schema.
        const choice = (parent, key, title, choices, subtitle = '') => {
            const row = new Adw.ComboRow({
                title, subtitle, model: Gtk.StringList.new(choices), selected: settings.get_enum(key),
            });
            row.connect('notify::selected', () => {
                if (settings.get_enum(key) !== row.selected)
                    settings.set_enum(key, row.selected);
            });
            settings.connect(`changed::${key}`, () => (row.selected = settings.get_enum(key)));
            parent.add(row);
        };

        const readings = page('Readings', 'view-list-symbolic');
        const bar = group(readings, 'Show in the top bar', 'The menu always shows everything');
        toggle(bar, 'show-cpu', 'CPU usage');
        toggle(bar, 'show-cpu-temp', 'CPU temperature');
        toggle(bar, 'show-memory', 'RAM usage');
        toggle(bar, 'show-swap', 'Swap usage', 'Hidden when swap is off');
        toggle(bar, 'show-gpu-temp', 'GPU temperature');
        toggle(bar, 'show-gpu-usage', 'GPU usage');
        toggle(bar, 'show-network', 'Upload and download speed');
        this._addOrder(group(readings, 'Order'), settings);

        const look = page('Appearance', 'applications-graphics-symbolic');
        const style = group(look, 'Style');
        choice(style, 'background', 'Background', ['One for each reading', 'One for all', 'None']);
        choice(style, 'label-style', 'Name readings with', ['Icon', 'Text', 'Icon and text'],
            'Names are left out when they do not fit');
        choice(style, 'icon-color', 'Icon color', ['White', 'Blue', 'Teal', 'Green', 'Amber', 'Purple']);
        choice(style, 'panel-position', 'Position', ['Left', 'Center', 'Right'], 'Center moves the clock to the side');
        const size = group(look, 'Size');
        number(size, 'text-size', 'Text size (%)', 70, 130);
        number(size, 'icon-size', 'Icon size (pixels)', 12, 24);
        number(size, 'spacing', 'Space between readings (pixels)', 0, 24);
        const reset = new Gtk.Button({label: 'Reset appearance', halign: Gtk.Align.CENTER, margin_top: 12});
        reset.connect('clicked', () => ['background', 'label-style', 'icon-color', 'panel-position',
            'text-size', 'icon-size', 'spacing'].forEach(key => settings.reset(key)));
        size.add(reset);

        const general = page('General', 'emblem-system-symbolic');
        const gpu = group(general, 'GPU');
        toggle(gpu, 'gpu-monitoring', 'Read GPU sensors',
            'Turn off on a laptop if the NVIDIA card should be able to sleep');
        choice(gpu, 'gpu-mode', 'With several GPUs, show', ['Every GPU', 'The highest reading']);
        const highlight = group(general, 'Highlight high readings');
        number(highlight, 'high-usage', 'Usage from (%)', 50, 100);
        number(highlight, 'hot-temperature', 'Temperature from (°C)', 50, 110);
        const units = group(general, 'Units and speed');
        number(units, 'interval', 'Seconds between updates', 1, 10);
        toggle(units, 'fahrenheit', 'Temperatures in Fahrenheit');
        toggle(units, 'network-bits', 'Network speed in bits per second');
        const updates = group(general, 'Updates', `Installed version: ${this.metadata['version-name']}`);
        toggle(updates, 'check-updates', 'Check for updates once a day',
            'To check now, use the button in the menu. Nothing is installed until you click Install');
    }

    _addOrder(group, settings) {
        const read = () => [...new Set([...settings.get_strv('order'), ...Object.keys(NAMES)])].filter(key => NAMES[key]);
        let rows = [];
        const fill = () => {
            rows.forEach(row => group.remove(row));
            const order = read();
            rows = order.map((key, index) => {
                const row = new Adw.ActionRow({title: NAMES[key]});
                for (const [step, iconName, tooltip] of [[-1, 'go-up-symbolic', 'Move up'], [1, 'go-down-symbolic', 'Move down']]) {
                    const target = index + step;
                    const button = new Gtk.Button({
                        icon_name: iconName, tooltip_text: tooltip, valign: Gtk.Align.CENTER, css_classes: ['flat'],
                        sensitive: target >= 0 && target < order.length,
                    });
                    button.connect('clicked', () => {
                        const next = [...order];
                        [next[index], next[target]] = [next[target], next[index]];
                        settings.set_strv('order', next);
                    });
                    row.add_suffix(button);
                }
                group.add(row);
                return row;
            });
        };
        settings.connect('changed::order', fill);
        fill();
    }
}
