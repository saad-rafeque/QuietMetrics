import Adw from 'gi://Adw';
import Gio from 'gi://Gio';
import Gtk from 'gi://Gtk';

import {ExtensionPreferences} from 'resource:///org/gnome/Shell/Extensions/js/extensions/prefs.js';

export default class QuietMetricsPreferences extends ExtensionPreferences {
    fillPreferencesWindow(window) {
        const settings = this.getSettings();
        window._settings = settings;
        const page = new Adw.PreferencesPage();
        window.add(page);

        const group = title => {
            const result = new Adw.PreferencesGroup({title});
            page.add(result);
            return result;
        };
        const toggle = (parent, key, title, subtitle = '') => {
            const row = new Adw.SwitchRow({title, subtitle});
            settings.bind(key, row, 'active', Gio.SettingsBindFlags.DEFAULT);
            parent.add(row);
        };
        const number = (parent, key, title, lower, upper) => {
            const row = new Adw.SpinRow({
                title, adjustment: new Gtk.Adjustment({lower, upper, step_increment: 1}),
            });
            settings.bind(key, row, 'value', Gio.SettingsBindFlags.DEFAULT);
            parent.add(row);
        };

        const bar = group('Top bar');
        toggle(bar, 'show-cpu', 'CPU usage');
        toggle(bar, 'show-cpu-temp', 'CPU temperature');
        toggle(bar, 'show-memory', 'RAM usage');
        toggle(bar, 'show-swap', 'Swap usage');
        toggle(bar, 'show-gpu-usage', 'GPU usage');
        toggle(bar, 'show-gpu-temp', 'GPU temperature');
        toggle(bar, 'show-network', 'Upload and download speed');

        const gpu = group('GPU');
        toggle(gpu, 'gpu-monitoring', 'Read GPU sensors',
            'Turn off on a laptop if the NVIDIA card should be able to sleep');
        const mode = new Adw.ComboRow({
            title: 'With several GPUs, show', model: Gtk.StringList.new(['Every GPU', 'The highest reading']),
            selected: settings.get_enum('gpu-mode'),
        });
        mode.connect('notify::selected', () => settings.set_enum('gpu-mode', mode.selected));
        gpu.add(mode);
        number(gpu, 'hot-temperature', 'Highlight temperatures from (°C)', 50, 110);

        const behavior = group('Units and speed');
        number(behavior, 'interval', 'Seconds between updates', 1, 10);
        toggle(behavior, 'fahrenheit', 'Temperatures in Fahrenheit');
        toggle(behavior, 'network-bits', 'Network speed in bits per second');

        const updates = group('Updates');
        toggle(updates, 'check-updates', 'Check for updates once a day',
            'Asks GitHub for the latest version. Nothing is installed until you click Update');
    }
}
