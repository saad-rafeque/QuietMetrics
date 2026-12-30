import {listNames, readNumber, readText} from './files.js';

const VENDORS = {'0x1002': 'AMD', '0x10de': 'NVIDIA', '0x8086': 'Intel'};

async function temperatureInputs(directory, cancellable) {
    const names = await listNames(directory, cancellable);
    const inputs = names.filter(name => /^temp\d+_input$/.test(name));
    return Promise.all(inputs.map(async name => ({
        path: `${directory}/${name}`,
        label: (await readText(`${directory}/${name.replace('_input', '_label')}`, cancellable))?.trim() ?? '',
    })));
}

function choose(inputs, labels) {
    for (const label of labels) {
        const match = inputs.find(input => input.label.startsWith(label));
        if (match)
            return match.path;
    }
    return inputs[0]?.path ?? null;
}

// Kernel temperatures are in thousandths of a degree.
async function readCelsius(path, cancellable) {
    const value = path ? await readNumber(path, cancellable) : null;
    return value === null ? null : value / 1000;
}

export class CpuTemperature {
    #root;
    #path = null;

    constructor(root = '') {
        this.#root = root;
    }

    async scan(cancellable) {
        const base = `${this.#root}/sys/class/hwmon`;
        this.#path = null;
        for (const name of await listNames(base, cancellable)) {
            const driver = (await readText(`${base}/${name}/name`, cancellable))?.trim();
            if (!['coretemp', 'k10temp', 'zenpower'].includes(driver))
                continue;
            // Tctl can carry a fan-control offset on some Ryzen chips, so Tdie comes first.
            this.#path = choose(await temperatureInputs(`${base}/${name}`, cancellable),
                ['Package id', 'Tdie', 'Tctl']);
            if (this.#path)
                return;
        }
    }

    read(cancellable) {
        return readCelsius(this.#path, cancellable);
    }
}

// AMD cards, and any other card whose kernel driver reports sensors in sysfs.
// NVIDIA's own driver reports nothing here; nvidia.js covers it.
export class KernelGpus {
    #root;
    #cards = [];

    constructor(root = '') {
        this.#root = root;
    }

    async scan(cancellable) {
        const base = `${this.#root}/sys/class/drm`;
        const cards = [];
        for (const name of await listNames(base, cancellable)) {
            if (!/^card\d+$/.test(name))
                continue;
            const device = `${base}/${name}/device`;
            const [monitor] = await listNames(`${device}/hwmon`, cancellable);
            const directory = monitor ? `${device}/hwmon/${monitor}` : null;
            const inputs = directory ? await temperatureInputs(directory, cancellable) : [];
            const hasUsage = await readText(`${device}/uevent`, cancellable)
                .then(text => /^DRIVER=amdgpu$/m.test(text ?? ''));
            if (!inputs.length && !hasUsage)
                continue;
            const vendor = VENDORS[(await readText(`${device}/vendor`, cancellable))?.trim()] ?? '';
            const product = (await readText(`${device}/product_name`, cancellable))?.trim();
            cards.push({
                id: name, device, directory,
                name: product || `${vendor} GPU`.trim(),
                temperature: choose(inputs, ['edge', 'pkg']),
            });
        }
        this.#cards = cards;
    }

    read(cancellable) {
        return Promise.all(this.#cards.map(async card => {
            // Reading a sleeping card would wake it and drain a laptop battery.
            const state = await readText(`${card.device}/power/runtime_status`, cancellable);
            if (state?.trim() === 'suspended')
                return {id: card.id, name: card.name, temperature: null, usage: null, asleep: true};
            const number = path => readNumber(path, cancellable);
            const sensor = name => card.directory ? number(`${card.directory}/${name}`) : null;
            const [temperature, usage, memoryUsed, memoryTotal, pwm, average, input] = await Promise.all([
                readCelsius(card.temperature, cancellable),
                number(`${card.device}/gpu_busy_percent`),
                number(`${card.device}/mem_info_vram_used`),
                number(`${card.device}/mem_info_vram_total`),
                sensor('pwm1'),
                sensor('power1_average'),
                sensor('power1_input'),
            ]);
            const microwatts = average ?? input;
            return {
                id: card.id, name: card.name, temperature, usage, memoryUsed, memoryTotal,
                fanPercent: pwm === null ? null : pwm / 255 * 100,
                power: microwatts === null ? null : microwatts / 1e6,
            };
        }));
    }
}
