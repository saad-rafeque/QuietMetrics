import Clutter from 'gi://Clutter';
import GObject from 'gi://GObject';
import St from 'gi://St';

import * as Format from './lib/format.js';
import {connectionName} from './lib/parse.js';

const HISTORY = 60;
const ACCENT = [0.54, 0.71, 0.97];
const ACCENT_ON_LIGHT = [0.10, 0.45, 0.91];
const HIGH = [1, 0.72, 0.30];
const HIGH_ON_LIGHT = [0.85, 0.40, 0];

function label(text, styleClass, properties = {}) {
    return new St.Label({text, style_class: styleClass, y_align: Clutter.ActorAlign.CENTER, ...properties});
}

function setText(actor, text) {
    if (actor.text !== text)
        actor.text = text;
}

// The canvas colors follow the theme, which MenuContent.setLight() reports.
const Canvas = GObject.registerClass(
class QuietMetricsCanvas extends St.DrawingArea {
    light = false;

    get accent() {
        return this.light ? ACCENT_ON_LIGHT : ACCENT;
    }

    get high() {
        return this.light ? HIGH_ON_LIGHT : HIGH;
    }

    get track() {
        return this.light ? [0, 0, 0, 0.12] : [1, 1, 1, 0.14];
    }

    vfunc_repaint() {
        const cr = this.get_context();
        try {
            const [width, height] = this.get_surface_size();
            const scale = St.ThemeContext.get_for_stage(global.stage).scale_factor;
            if (width > 0 && height > 0)
                this.draw(cr, width, height, scale);
        } finally {
            cr.$dispose();
        }
    }
});

const Ring = GObject.registerClass(
class QuietMetricsRing extends Canvas {
    constructor() {
        super({style_class: 'quietmetrics-ring'});
        this._percent = null;
        this._isHigh = false;
    }

    set(percent, high) {
        if (this._percent === percent && this._isHigh === high)
            return;
        this._percent = percent;
        this._isHigh = high;
        this.queue_repaint();
    }

    draw(cr, width, height, scale) {
        const line = 5 * scale;
        const radius = (Math.min(width, height) - line) / 2;
        const start = -Math.PI / 2;
        cr.setLineWidth(line);
        cr.setLineCap(1);
        cr.setSourceRGBA(...this.track);
        cr.arc(width / 2, height / 2, radius, 0, 2 * Math.PI);
        cr.stroke();
        // Below half a percent a round line end would still draw a dot.
        if (this._percent === null || this._percent < 0.5)
            return;
        cr.setSourceRGBA(...this._isHigh ? this.high : this.accent, 1);
        cr.arc(width / 2, height / 2, radius, start, start + 2 * Math.PI * Math.min(100, this._percent) / 100);
        cr.stroke();
    }
});

const Graph = GObject.registerClass(
class QuietMetricsGraph extends Canvas {
    constructor() {
        super({style_class: 'quietmetrics-graph', x_expand: true});
        this._values = [];
    }

    set(values) {
        this._values = values;
        this.queue_repaint();
    }

    draw(cr, width, height, scale) {
        const line = 1.5 * scale;
        const base = height - line / 2;
        const known = this._values.filter(value => value !== null);
        // An idle line should look idle, so the graph never zooms in below 10 kB/s.
        const top = Math.max(10000, ...known);
        const step = width / (HISTORY - 1);
        const offset = HISTORY - this._values.length;
        const point = index => [(offset + index) * step, base - (base - line) * this._values[index] / top];

        cr.setLineWidth(line);
        cr.setLineJoin(1);
        let start = 0;
        while (start < this._values.length) {
            if (this._values[start] === null) {
                start++;
                continue;
            }
            let end = start;
            while (end + 1 < this._values.length && this._values[end + 1] !== null)
                end++;
            const trace = () => {
                for (let i = start; i <= end; i++)
                    cr.lineTo(...point(i));
            };
            cr.moveTo(point(start)[0], height);
            trace();
            cr.lineTo(point(end)[0], height);
            cr.closePath();
            cr.setSourceRGBA(...this.accent, 0.18);
            cr.fill();
            trace();
            cr.setSourceRGBA(...this.accent, 1);
            cr.stroke();
            start = end + 1;
        }
    }
});

export const MenuContent = GObject.registerClass(
class QuietMetricsMenuContent extends St.BoxLayout {
    constructor({icon, onUpdate, onSettings, onMonitor}) {
        super({vertical: true, style_class: 'quietmetrics-menu'});
        this._icon = icon;
        this._canvases = [];
        this._gpuCards = new Map();
        this._history = {upload: [], download: []};

        this._gauges = {};
        const gauges = this._card({vertical: false, style_class: 'quietmetrics-card quietmetrics-gauges'});
        gauges.layout_manager.homogeneous = true;
        for (const [key, title] of [['cpu', 'CPU'], ['memory', 'Memory'], ['storage', 'Storage']])
            gauges.add_child(this._gauge(key, title));

        this._gpuBox = new St.BoxLayout({vertical: true, style_class: 'quietmetrics-gpus'});
        this.add_child(this._gpuBox);

        const network = this._card();
        const head = new St.BoxLayout();
        this._connection = label('', 'quietmetrics-title', {x_expand: true});
        head.add_child(this._connection);
        this._down = this._speed(head, 'down');
        this._up = this._speed(head, 'up');
        network.add_child(head);
        this._graph = this._canvas(new Graph());
        network.add_child(this._graph);

        const more = this._card({vertical: false});
        more.layout_manager.homogeneous = true;
        this._swap = this._fact(more, 'Swap');
        this._read = this._fact(more, 'Disk read');
        this._write = this._fact(more, 'Disk write');

        this.updateButton = new St.Button({
            style_class: 'quietmetrics-button quietmetrics-update', can_focus: true, x_expand: true, visible: false,
        });
        this.updateButton.connect('clicked', onUpdate);
        this.add_child(this.updateButton);

        const footer = new St.BoxLayout({style_class: 'quietmetrics-footer'});
        this._uptime = label('', 'quietmetrics-caption', {x_expand: true});
        footer.add_child(this._uptime);
        if (onMonitor)
            footer.add_child(this._button('monitor', 'System Monitor', onMonitor));
        footer.add_child(this._button('settings', 'Settings', onSettings));
        this.add_child(footer);
    }

    _card(properties = {}) {
        const card = new St.BoxLayout({vertical: true, style_class: 'quietmetrics-card', ...properties});
        this.add_child(card);
        return card;
    }

    _canvas(canvas) {
        canvas.light = this._light ?? false;
        this._canvases.push(canvas);
        canvas.connect('destroy', () => (this._canvases = this._canvases.filter(item => item !== canvas)));
        return canvas;
    }

    _gauge(key, title) {
        const center = Clutter.ActorAlign.CENTER;
        const column = new St.BoxLayout({vertical: true, x_expand: true, style_class: 'quietmetrics-gauge'});
        const stack = new St.Widget({layout_manager: new Clutter.BinLayout(), x_align: center});
        const ring = this._canvas(new Ring());
        const value = label('', 'quietmetrics-gauge-value', {x_align: center, x_expand: true, y_expand: true});
        const detail = label('', 'quietmetrics-caption', {x_align: center});
        stack.add_child(ring);
        stack.add_child(value);
        column.add_child(stack);
        column.add_child(label(title, 'quietmetrics-title', {x_align: center}));
        column.add_child(detail);
        this._gauges[key] = {ring, value, detail};
        return column;
    }

    _setGauge(key, percent, detail, high) {
        const gauge = this._gauges[key];
        gauge.ring.set(percent, high);
        setText(gauge.value, Format.percent(percent));
        setText(gauge.detail, detail);
    }

    _speed(parent, iconName) {
        const box = new St.BoxLayout({style_class: 'quietmetrics-speed'});
        box.add_child(new St.Icon({
            gicon: this._icon(iconName), style_class: 'quietmetrics-small-icon', y_align: Clutter.ActorAlign.CENTER,
        }));
        const value = label('', 'quietmetrics-value');
        box.add_child(value);
        parent.add_child(box);
        return {box, value};
    }

    // A small caption with its value below.
    _fact(parent, title) {
        const column = new St.BoxLayout({vertical: true, x_expand: true});
        const value = label('', 'quietmetrics-value');
        column.add_child(label(title, 'quietmetrics-caption'));
        column.add_child(value);
        parent.add_child(column);
        return value;
    }

    _button(iconName, text, onClicked) {
        const box = new St.BoxLayout({style_class: 'quietmetrics-button-content'});
        box.add_child(new St.Icon({
            gicon: this._icon(iconName), style_class: 'quietmetrics-small-icon', y_align: Clutter.ActorAlign.CENTER,
        }));
        box.add_child(label(text, ''));
        const button = new St.Button({
            child: box, style_class: 'quietmetrics-button', can_focus: true, accessible_name: text,
        });
        button.connect('clicked', onClicked);
        return button;
    }

    setLight(light) {
        this._light = light;
        if (light)
            this.add_style_class_name('quietmetrics-light');
        else
            this.remove_style_class_name('quietmetrics-light');
        for (const canvas of this._canvases) {
            canvas.light = light;
            canvas.queue_repaint();
        }
    }

    // Called for every sample, also while the menu is closed. Costs two array pushes.
    record(sample) {
        for (const key of ['upload', 'download']) {
            const values = this._history[key];
            values.push(sample.network[key]);
            if (values.length > HISTORY)
                values.shift();
        }
    }

    _gpuCard(id) {
        const card = new St.BoxLayout({vertical: true, style_class: 'quietmetrics-card'});
        const head = new St.BoxLayout();
        const name = label('', 'quietmetrics-title', {x_expand: true});
        const temperature = label('', 'quietmetrics-temperature');
        head.add_child(name);
        head.add_child(temperature);
        card.add_child(head);
        const facts = new St.BoxLayout({style_class: 'quietmetrics-facts'});
        facts.layout_manager.homogeneous = true;
        const row = {card, name, temperature, facts};
        for (const [key, title] of [['usage', 'Load'], ['memory', 'VRAM'], ['fan', 'Fan'], ['power', 'Power']])
            row[key] = this._fact(facts, title);
        card.add_child(facts);
        this._gpuBox.add_child(card);
        this._gpuCards.set(id, row);
        return row;
    }

    _setHigh(actor, high) {
        if (high)
            actor.add_style_class_name('quietmetrics-high');
        else
            actor.remove_style_class_name('quietmetrics-high');
    }

    update(sample, {fahrenheit, bits, highUsage, hot}) {
        const temperature = value => Format.temperature(value, fahrenheit);
        const rate = value => Format.rate(value, bits);

        this._setGauge('cpu', sample.cpu,
            sample.cpuTemperature === null ? 'Total load' : temperature(sample.cpuTemperature),
            sample.cpu >= highUsage || sample.cpuTemperature >= hot);
        const {memory, swap, storage, network, disk} = sample;
        this._setGauge('memory', memory?.percent ?? null,
            memory ? `${Format.capacity(memory.used)} used` : Format.UNKNOWN, memory?.percent >= highUsage);
        const used = storage?.total > 0 ? 100 * (storage.total - storage.free) / storage.total : null;
        this._setGauge('storage', used, storage ? `${Format.capacity(storage.free)} free` : Format.UNKNOWN,
            used >= highUsage);

        const ids = sample.gpus.map(gpu => gpu.id);
        for (const [id, {card}] of this._gpuCards) {
            if (!ids.includes(id)) {
                card.destroy();
                this._gpuCards.delete(id);
            }
        }
        this._gpuBox.visible = ids.length > 0;
        sample.gpus.forEach((gpu, index) => {
            const row = this._gpuCards.get(gpu.id) ?? this._gpuCard(gpu.id);
            this._gpuBox.set_child_at_index(row.card, index);
            setText(row.name, ids.length > 1 ? `GPU ${index + 1}  ·  ${gpu.name}` : gpu.name);
            setText(row.temperature, gpu.asleep ? 'Asleep' : temperature(gpu.temperature));
            this._setHigh(row.temperature, gpu.temperature >= hot);
            row.facts.visible = !gpu.asleep;
            setText(row.usage, Format.percent(gpu.usage));
            this._setHigh(row.usage, gpu.usage >= highUsage);
            setText(row.memory, Format.capacity(gpu.memoryUsed));
            setText(row.fan, Format.percent(gpu.fanPercent));
            setText(row.power, Number.isFinite(gpu.power) ? `${Math.round(gpu.power)} W` : Format.UNKNOWN);
        });

        setText(this._connection, network.name ? connectionName(network.name) : 'Offline');
        this._down.box.visible = this._up.box.visible = Boolean(network.name);
        setText(this._down.value, rate(network.download));
        setText(this._up.value, rate(network.upload));
        this._graph.set(this._history.download.map((value, index) => {
            const upload = this._history.upload[index];
            return value === null && upload === null ? null : value + upload;
        }));

        setText(this._swap, swap?.total === 0 ? 'Off' : Format.percent(swap?.percent));
        this._setHigh(this._swap, swap?.percent >= highUsage);
        setText(this._read, Format.rate(disk.read));
        setText(this._write, Format.rate(disk.write));
        setText(this._uptime, `Up ${Format.duration(sample.uptime)}`);
    }
});
