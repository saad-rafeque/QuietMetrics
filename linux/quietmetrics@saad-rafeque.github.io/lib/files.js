import Gio from 'gi://Gio';
import GLib from 'gi://GLib';

const decoder = new TextDecoder();

// Reads run on GLib's worker threads, so a slow driver cannot freeze the desktop.
export function readText(path, cancellable) {
    return new Promise(resolve => {
        Gio.File.new_for_path(path).load_contents_async(cancellable, (file, result) => {
            try {
                resolve(decoder.decode(file.load_contents_finish(result)[1]));
            } catch {
                resolve(null);
            }
        });
    });
}

export async function readNumber(path, cancellable) {
    const text = (await readText(path, cancellable))?.trim();
    return text && /^-?\d+$/.test(text) ? Number(text) : null;
}

export function listNames(path, cancellable) {
    return new Promise(resolve => {
        Gio.File.new_for_path(path).enumerate_children_async('standard::name',
            Gio.FileQueryInfoFlags.NONE, GLib.PRIORITY_DEFAULT, cancellable, (file, result) => {
                try {
                    const names = [];
                    const children = file.enumerate_children_finish(result);
                    // sysfs directories are tiny and held in memory.
                    for (let info = children.next_file(null); info; info = children.next_file(null))
                        names.push(info.get_name());
                    children.close(null);
                    resolve(names.sort());
                } catch {
                    resolve([]);
                }
            });
    });
}

export function filesystemUsage(path, cancellable) {
    return new Promise(resolve => {
        Gio.File.new_for_path(path).query_filesystem_info_async('filesystem::*',
            GLib.PRIORITY_DEFAULT, cancellable, (file, result) => {
                try {
                    const info = file.query_filesystem_info_finish(result);
                    resolve({
                        total: info.get_attribute_uint64('filesystem::size'),
                        free: info.get_attribute_uint64('filesystem::free'),
                    });
                } catch {
                    resolve(null);
                }
            });
    });
}
