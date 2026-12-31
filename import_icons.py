"""Convert vendored Material Symbols SVGs to shared WPF/GDI geometry. No network access."""
from pathlib import Path
import json
import re

root = Path(__file__).parent
mapping = dict(cpu='memory', ram='memory_alt', page='swap_horiz', disk='hard_drive',
               read='download', write='upload', used='pie_chart', free='check_circle',
               up='arrow_upward', down='arrow_downward', gpu='developer_board',
               temperature='device_thermostat', settings='settings', close='close',
               left='arrow_back', right='arrow_forward', add='add', open='open_in_new',
               refresh='refresh')
# Material leaves a wide margin around each symbol. Trimming it lets the symbol
# use more of the few pixels a taskbar row has. Units: 960 per icon.
MARGIN = 50


def figures(name):
    """Closed figures as absolute segments: ('L', x, y) or ('Q', cx, cy, x, y)."""
    text = re.search(r' d="([^"]+)"', (root / 'assets' / 'icons' / (name + '.svg')).read_text()).group(1)
    tokens = re.findall(r'[A-Za-z]|[-+]?(?:\d*\.\d+|\d+)', text)
    result, i, command, x, y, control = [], 0, '', 0.0, 0.0, None
    def take(count):
        nonlocal i
        values = [float(v) for v in tokens[i:i + count]]
        i += count
        return values
    while i < len(tokens):
        if tokens[i].isalpha():
            command = tokens[i]
            i += 1
        kind, dx, dy = command.upper(), x if command.islower() else 0, y if command.islower() else 0
        previous, control = control, None
        if kind == 'Z':
            x, y = result[-1][0][1:]
        elif kind == 'M':
            a, b = take(2)
            x, y = a + dx, b + dy
            result.append([('M', x, y)])
            command = 'l' if command == 'm' else 'L'
        elif kind in 'LHV':
            if kind == 'L':
                a, b = take(2)
                x, y = a + dx, b + dy
            elif kind == 'H':
                x = take(1)[0] + dx
            else:
                y = take(1)[0] + dy
            result[-1].append(('L', x, y))
        elif kind in 'QT':
            if kind == 'Q':
                a, b = take(2)
                control = (a + dx, b + dy)
            else:
                control = (2 * x - previous[0], 2 * y - previous[1]) if previous else (x, y)
            a, b = take(2)
            x, y = a + dx, b + dy
            result[-1].append(('Q', *control, x, y))
        else:
            raise ValueError(command)
    return result


def area(figure):
    xs, ys = zip(*(segment[-2:] for segment in figure))
    return (max(xs) - min(xs)) * (max(ys) - min(ys))


def write(shapes):
    scale = 24 / (960 - 2 * MARGIN)
    def number(value, offset):
        return f'{(value + offset - MARGIN) * scale:.2f}'.rstrip('0').rstrip('.')
    parts = []
    for figure in shapes:
        for segment in figure:
            pairs = [number(segment[k], 0) + ',' + number(segment[k + 1], 960) for k in range(1, len(segment), 2)]
            parts.append(segment[0] + ' '.join(pairs))
        parts.append('Z')
    # F1 is the nonzero fill rule that SVG uses.
    return 'F1 ' + ' '.join(parts)


def with_thermometer(name):
    """The outline of a chip or board around a solid thermometer."""
    outline = sorted(figures(name), key=area)[-2:]
    xs, ys = zip(*(segment[-2:] for segment in outline[0]))
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    size = (max(xs) - min(xs)) / 2
    tube, bulb, top, middle = .2 * size, .42 * size, cy - .8 * size, cy + .38 * size
    def corner(px, py, x, y):
        return ('Q', px, py, x, y)
    stem = [('M', cx - tube, middle), ('L', cx - tube, top + tube), corner(cx - tube, top, cx, top),
            corner(cx + tube, top, cx + tube, top + tube), ('L', cx + tube, middle)]
    k = bulb * 0.4142
    d = bulb * 0.7071
    ring = [(0, -bulb), (k, -bulb), (d, -d), (bulb, -k), (bulb, 0), (bulb, k), (d, d), (k, bulb), (0, bulb),
            (-k, bulb), (-d, d), (-bulb, k), (-bulb, 0), (-bulb, -k), (-d, -d), (-k, -bulb), (0, -bulb)]
    circle = [('M', cx, middle - bulb)]
    for j in range(1, len(ring), 2):
        circle.append(corner(cx + ring[j][0], middle + ring[j][1], cx + ring[j + 1][0], middle + ring[j + 1][1]))
    return outline + [stem, circle]


paths = {key: write(figures(name)) for key, name in mapping.items()}
paths['cputemp'] = write(with_thermometer(mapping['cpu']))
paths['gputemp'] = write(with_thermometer(mapping['gpu']))

if __name__ == '__main__':
    target = root / 'src' / 'Symbols.cs'
    text = target.read_text(encoding='utf-8')
    start = text.index('    internal static readonly Dictionary<string,string> Paths=')
    end = text.index('    static readonly Dictionary<string,GraphicsPath>', start)
    generated = '    internal static readonly Dictionary<string,string> Paths=new Dictionary<string,string>{\n'
    generated += ',\n'.join('        {' + json.dumps(key) + ',' + json.dumps(value) + '}' for key, value in paths.items())
    generated += '\n    };\n'
    target.write_text(text[:start] + generated + text[end:], encoding='utf-8')
