"""Convert vendored Lucide SVGs to shared WPF/GDI geometry. No network access."""
from pathlib import Path
import xml.etree.ElementTree as ET
import json
import re

root = Path(__file__).parent
mapping = dict(cpu='cpu', ram='memory-stick', page='layers', disk='hard-drive',
               read='arrow-down-to-line', write='arrow-up-from-line', used='chart-pie',
               free='circle-check', up='arrow-up', down='arrow-down', gpu='gpu',
               temperature='thermometer', gputemp='thermometer', cputemp='cpu-temperature', settings='sliders-horizontal')
def geometry(name):
    parts = []
    for el in ET.parse(root / 'assets' / 'icons' / (name + '.svg')).getroot():
        tag = el.tag.split('}')[-1]
        # Each SVG path starts at its own origin. A leading relative move
        # must become absolute before joining separate paths into one geometry.
        if tag == 'path':
            d = el.attrib['d']
            number = r'([-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?)'
            match = re.match(r'^\s*m\s*' + number + r'[\s,]*' + number + r'(.*)$', d)
            if match:
                x, y, tail = match.groups()
                # Extra pairs following an SVG move are implicit line commands.
                # Preserve their relative mode when making the first move absolute.
                if tail.lstrip() and tail.lstrip()[0] not in 'AaCcHhLlMmQqSsTtVvZz':
                    tail = ' l' + tail
                d = 'M' + x + ',' + y + tail
            parts.append(d)
        elif tag == 'rect':
            x,y,w,h,r = [float(el.get(k,'0')) for k in ('x','y','width','height','rx')]
            parts.append(f'M{x+r},{y} H{x+w-r} Q{x+w},{y} {x+w},{y+r} V{y+h-r} Q{x+w},{y+h} {x+w-r},{y+h} H{x+r} Q{x},{y+h} {x},{y+h-r} V{y+r} Q{x},{y} {x+r},{y} Z')
        elif tag == 'circle':
            x,y,r = [float(el.get(k,'0')) for k in ('cx','cy','r')]
            parts.append(f'M{x-r},{y} A{r},{r} 0 1 0 {x+r},{y} A{r},{r} 0 1 0 {x-r},{y} Z')
        elif tag == 'line': parts.append(f'M{el.get("x1")},{el.get("y1")} L{el.get("x2")},{el.get("y2")}')
        elif tag in ('polyline','polygon'): parts.append('M'+el.get('points')+(' Z' if tag=='polygon' else ''))
        else: raise ValueError(tag)
    return ' '.join(parts)
p = root / 'src' / 'Symbols.cs'
text = p.read_text(encoding='utf-8')
start = text.index('    internal static readonly Dictionary<string,string> Paths=')
end = text.index('    static readonly Dictionary<string,GraphicsPath>', start)
generated = '    internal static readonly Dictionary<string,string> Paths=new Dictionary<string,string>{\n'
generated += ',\n'.join('        {'+json.dumps(key)+','+json.dumps(geometry(name))+'}' for key,name in mapping.items())
generated += '\n    };\n'
text = text[:start] + generated + text[end:]
text = text.replace('Pen(color,1.7f)', 'Pen(color,2f)')
p.write_text(text,encoding='utf-8')
