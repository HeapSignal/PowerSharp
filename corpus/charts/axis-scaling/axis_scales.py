"""Charts whose axes PowerPoint scales, and the scales that it drew. See README.md.

  axis_scales.py write <blank.pptx> <folder> <cases.json>   writes the decks axis-<n>.pptx and the cases without scales
  axis_scales.py read <folder with axis-<n>.pdf> <cases.json> <producer>   adds the scales: Poppler (pdftotext, pdftocairo) reads PowerPoint's PDF files
"""
import datetime, json, math, os, random, re, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
import chart_decks

HEIGHTS = (120, 160, 200, 240, 300, 360, 420, 480, 540)
MAGNITUDES = tuple(10.0 ** e for e in (-6, -4, -2, 0, 2, 4, 6, 9, 12))
SLIDES = 39
NS = f'xmlns:c="{chart_decks.C}" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="{chart_decks.R}"'
# The line of each measured axis has a color of its own, so that its ends can be found in the file.
AXIS, OTHER = 'FF00FF', '00FFFF'
PLAIN = '0.##############E+00'
EPOCH = datetime.date(1899, 12, 30)


def digits(value):
    return float(f'{value:.4g}')


def data(rng, sign, size, count=6):
    """Values of one sign over a wide or a narrow range, or of both signs."""
    if sign in ('positive', 'negative'):
        values = [digits(size * rng.uniform(0.5, 9.5)) for _ in range(count)]
    elif sign == 'mixed':
        values = [digits(size * rng.uniform(-6, 9)) for _ in range(count - 2)] + [digits(size * rng.uniform(1, 9)), digits(-size * rng.uniform(1, 9))]
    else:
        base = size * rng.uniform(2, 9)
        values = [float(f'{base * (1 + rng.uniform(0, 0.1)):.5g}') for _ in range(count)]
    return [-v for v in values] if sign.startswith('negative') else values


def cases():
    rng = random.Random(20261229)
    signs = ('positive', 'positive-narrow', 'negative', 'negative-narrow', 'mixed')
    found, turn = [], 0
    def add(kind, series, height=300, width=480, size=10, sign='', **more):
        found.append(dict(kind=kind, sign=sign, width=width, height=height, font=size, **more, series=series))
    for sign in signs:
        for size in MAGNITUDES:
            for k in range(3):
                add('column', [data(rng, sign, size)], HEIGHTS[(turn := turn + 1) % 9], size=(10, 12, 18)[k], sign=sign)
            add('bar', [data(rng, sign, size)], width=(240, 360, 480, 640, 900)[turn % 5], size=(10, 14)[turn % 2], sign=sign)
            pairs = [data(rng, sign, size), data(rng, signs[turn % 5], MAGNITUDES[turn % 9])]
            add('scatter', pairs, HEIGHTS[turn % 9], (360, 480, 720)[turn % 3], sign=sign)
    for kind in ('stacked', 'percent'):
        for sign in ('positive', 'negative', 'mixed'):
            for i in range(9):
                add(kind, [data(rng, sign, MAGNITUDES[i], 4) for _ in range(3)], HEIGHTS[(turn := turn + 1) % 9], size=(10, 12, 18)[i % 3], sign=sign)
    for low, high in ((0, 1), (0, 3), (1, 2), (-3, 0), (-6, -2), (-2, 2), (0, 6), (3, 5), (6, 12), (-6, 6), (0, 9), (0, 12)):
        for height in (120, 240, 540):
            values = [digits(10 ** rng.uniform(low, high)) for _ in range(4)] + [digits(10.0 ** low * 1.7), digits(10.0 ** high * 0.6)]
            add('log', [values], height, sign='positive', base=10)
    for step, count in ((1, 5), (1, 20), (2, 30), (7, 12), (10, 40), (14, 30), (30.4375, 10), (30.4375, 40), (91.3125, 12), (365.25, 8), (365.25, 40), (45, 70)):
        for width in (240, 480, 900):
            start = datetime.date(2015 + rng.randrange(8), rng.randrange(1, 13), 1)
            if step in (30.4375, 91.3125, 365.25):
                months = round(step / 30.4375)
                days = [datetime.date(start.year + (start.month - 1 + i * months) // 12, (start.month - 1 + i * months) % 12 + 1, 1) for i in range(count)]
            else:
                days = [start + datetime.timedelta(days=i * step) for i in range(count)]
            add('date', [[(day - EPOCH).days for day in days]], width=width)
    return found


def values(tag, numbers, code='General'):
    points = ''.join(f'<c:pt idx="{i}"><c:v>{v!r}</c:v></c:pt>' for i, v in enumerate(numbers))
    return f'<c:{tag}><c:numLit><c:formatCode>{code}</c:formatCode><c:ptCount val="{len(numbers)}"/>{points}</c:numLit></c:{tag}>'


def axis(tag, own, cross, position, color, code, labels='nextTo', log='', tail=''):
    line = f'<c:spPr><a:ln w="12700" cap="flat"><a:solidFill><a:srgbClr val="{color}"/></a:solidFill></a:ln></c:spPr>'
    return (f'<c:{tag}><c:axId val="{own}"/><c:scaling>{log}<c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="{position}"/><c:numFmt formatCode="{code}" sourceLinked="0"/>'
            f'<c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="{labels}"/>{line}<c:crossAx val="{cross}"/><c:crosses val="min"/>{tail}</c:{tag}>')


def chart(case):
    kind, series = case['kind'], case['series']
    none = '<c:spPr><a:ln w="12700"><a:solidFill><a:srgbClr val="808080"/></a:solidFill></a:ln></c:spPr>'
    ids = '<c:axId val="111"/><c:axId val="222"/>'
    head = lambda i: f'<c:ser><c:idx val="{i}"/><c:order val="{i}"/>'
    if kind == 'scatter':
        body = f'<c:scatterChart><c:scatterStyle val="lineMarker"/><c:varyColors val="0"/>{head(0)}{none}{values("xVal", series[0])}{values("yVal", series[1])}<c:smooth val="0"/></c:ser>{ids}</c:scatterChart>'
        axes = axis('valAx', 111, 222, 'b', AXIS, 'General', 'low') + axis('valAx', 222, 111, 'l', OTHER, PLAIN + '&quot;y&quot;', 'low')
    elif kind == 'date':
        numbers = [i % 5 + 1 for i in range(len(series[0]))]
        body = f'<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>{head(0)}{none}<c:marker><c:symbol val="none"/></c:marker>{values("cat", series[0], "yyyy-mm-dd")}{values("val", numbers)}<c:smooth val="0"/></c:ser>{ids}</c:lineChart>'
        axes = axis('dateAx', 111, 222, 'b', AXIS, 'yyyy-mm-dd', tail='<c:auto val="1"/>') + axis('valAx', 222, 111, 'l', OTHER, 'General', 'none', tail='<c:crossBetween val="midCat"/>')
    else:
        grouping = {'stacked': 'stacked', 'percent': 'percentStacked'}.get(kind, 'clustered')
        overlap = '<c:overlap val="100"/>' if kind in ('stacked', 'percent') else ''
        sets = ''.join(f'{head(i)}<c:invertIfNegative val="0"/>{values("val", v)}</c:ser>' for i, v in enumerate(series))
        across = kind == 'bar'
        body = f'<c:barChart><c:barDir val="{"bar" if across else "col"}"/><c:grouping val="{grouping}"/><c:varyColors val="0"/>{sets}<c:gapWidth val="100"/>{overlap}{ids}</c:barChart>'
        log = f'<c:logBase val="{case["base"]}"/>' if 'base' in case else ''
        axes = (axis('catAx', 111, 222, 'l' if across else 'b', OTHER, 'General', 'none')
                + axis('valAx', 222, 111, 'b' if across else 'l', AXIS, 'General' if across else PLAIN, 'low', log, '<c:crossBetween val="between"/>'))
    size = case['font'] * 100
    text = f'<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz="{size}"><a:latin typeface="Arial"/></a:defRPr></a:pPr><a:endParaRPr lang="en-US"/></a:p></c:txPr>'
    return (f'<c:chartSpace {NS}><c:date1904 val="0"/><c:roundedCorners val="0"/><c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/>{body}{axes}</c:plotArea><c:plotVisOnly val="1"/>'
            f'<c:dispBlanksAs val="gap"/></c:chart>{text}</c:chartSpace>')


def lines(svg, color):
    """The ends of the lines of a color, in points: (x1, y1, x2, y2)."""
    rgb = [int(color[i:i + 2], 16) * 100 / 255 for i in (0, 2, 4)]
    found = []
    for path in re.findall(r'<path [^>]*>', svg):
        stroke = re.search(r'stroke="rgb\(([\d.]+)%, ([\d.]+)%, ([\d.]+)%\)"', path)
        if not stroke or any(abs(float(a) - b) > 1 for a, b in zip(stroke.groups(), rgb)):
            continue
        points = [float(v) for v in re.findall(r'-?[\d.]+', re.search(r' d="([^"]*)"', path)[1])]
        a, b, c, d, e, f = map(float, re.findall(r'-?[\d.]+', (re.search(r'transform="matrix\(([^)]*)\)"', path) or re.match('(.*)', '1 0 0 1 0 0'))[1]))
        xs = [a * x + c * y + e for x, y in zip(points[::2], points[1::2])]
        ys = [b * x + d * y + f for x, y in zip(points[::2], points[1::2])]
        found.append((min(xs), min(ys), max(xs), max(ys)))
    return found


NUMBER = r'-?(?:0|[1-9]\d*)(?:\.\d+)?(?:E[+-]\d\d+)?'
WIDTHS = {'.': 0.278, '-': 0.333, 'E': 0.667, '+': 0.584}


def splits(text):
    """The ways to read a word as numbers. Labels that touch each other are one word for Poppler."""
    if not text:
        yield []
    for end in range(1, len(text) + 1):
        if re.fullmatch(NUMBER, text[:end]):
            for rest in splits(text[end:]):
                yield [text[:end]] + rest


def even(numbers):
    steps = [b - a for a, b in zip(numbers, numbers[1:])]
    return not steps or min(steps) > 0 and max(steps) - min(steps) <= 1e-6 * max(steps)


def labels(words, raw, svg, case, name):
    """The labels of an axis: (place on the axis, value)."""
    if vertical(case, name):
        found = [((top + bottom) / 2, text.replace('\u2212', '-')) for _, top, _, bottom, text in words]
        return sorted(((at, float(text.rstrip('y'))) for at, text in found if case['kind'] != 'scatter' or text.endswith('y')), key=lambda item: item[1])
    # Labels that touch or are turned are cut into other words. The text of the page in the order of the file has them one after the other, and so has the picture its glyphs.
    raw = raw.replace('\u2212', '-')
    places = [float(x) for x in re.findall(r'<use [^>]* x="([^"]*)" y="', svg)]
    if len(places) != len(''.join(raw.split())):
        return []
    if case['kind'] == 'date':
        text = ''.join(raw.split())
        return [(places[i], float((datetime.date.fromisoformat(text[i:i + 10]) - EPOCH).days)) for i in range(0, len(text), 10)]
    ways, start = [[]], 0
    for text in raw.split():
        own = text
        if text.endswith('y'):
            own = re.match(r'(.*?)-?\d\.\d*E[+-]\d\dy$', text)[1]
        ways = [way + [(start + len(''.join(split[:i])), t) for i, t in enumerate(split)] for way in ways for split in splits(own)]
        ways = [way for way in ways if even([float(t) for _, t in way])]
        start += len(text)
    if len(ways) != 1:
        return []
    return [(places[i] + case['font'] * sum(WIDTHS.get(c, 0.556) for c in t) / 2, float(t)) for i, t in ways[0]]


def vertical(case, name):
    return name == 'y' or case['kind'] not in ('bar', 'scatter', 'date')


def scale(words, raw, svg, case, name):
    found = labels(words, raw, svg, case, name)
    if len(found) < 2:
        return None, f'{len(found)} labels'
    ends = lines(svg, OTHER if name == 'y' else AXIS)
    if len(ends) != 1:
        return None, f'{len(ends)} lines'
    x1, y1, x2, y2 = ends[0]
    first, last = (y2, y1) if vertical(case, name) else (x1, x2)
    numbers = [value for _, value in found]
    if case['kind'] == 'date':
        # All labels are turned by the same angle, so only their distances count. The first one stands at the first day.
        day = numbers[0] + (last - first) * (numbers[-1] - numbers[0]) / (found[-1][0] - found[0][0])
        if abs(day - round(day)) > 0.3 and day - numbers[0] < 1000:
            return None, f'the line ends at {day:.2f}'
        dates = sorted(set(case['series'][0]))
        if min(b - a for a, b in zip(dates, dates[1:])) >= 28:
            # An axis that counts in months ends at the first day of one, but has no label there: over years the distances of the labels give it to a day or two.
            near = EPOCH + datetime.timedelta(days=round(day) + 15)
            month = (near.replace(day=1) - EPOCH).days
            if abs(day - month) > 3:
                return None, f'the line ends at {day:.2f}, which is no first day of a month'
            day = month
        days = [EPOCH + datetime.timedelta(days=v) for v in numbers]
        if len({day.day for day in days}) == 1:
            steps, unit = {(b.year - a.year) * 12 + b.month - a.month for a, b in zip(days, days[1:])}, 'months'
        else:
            steps, unit = {(b - a).days for a, b in zip(days, days[1:])}, 'days'
        if len(steps) != 1:
            return None, 'the labels are not evenly spaced'
        # Labels do not tell a year from twelve months.
        return dict(minimum=numbers[0], maximum=round(day), majorUnit=steps.pop(), majorTimeUnit=unit, length=round(last - first, 2)), ''
    log = case['kind'] == 'log'
    at = math.log10 if log else lambda v: v
    marks = [at(v) for v in numbers]
    if not even(marks):
        return None, 'the labels are not evenly spaced'
    if abs(found[0][0] - first) > 1.5:
        return None, f'the first label at {found[0][0]:.1f}, line from {first:.1f}'
    # The bound lies on a tick or, where the unit was doubled or is a power of the base, between two.
    unit = (marks[-1] - marks[0]) / (len(marks) - 1)
    beyond = (last - found[-1][0]) * (len(marks) - 1) / (found[-1][0] - found[0][0])
    grid = 1 / round(unit) if log else 0.5
    steps = round(beyond / grid) * grid
    if abs(beyond - steps) > 0.12 or not 0 <= steps < 1:
        return None, f'the line ends {beyond:.2f} units after the last label'
    top = marks[-1] + steps * unit
    round12 = lambda v: float(f'{v:.12g}')
    if log:
        return dict(minimum=numbers[0], maximum=round12(10.0 ** round(top)), majorUnit=round12(10.0 ** round(unit)), length=round(abs(last - first), 2)), ''
    return dict(minimum=numbers[0], maximum=round12(top), majorUnit=round12(unit), length=round(abs(last - first), 2)), ''


def main():
    if sys.argv[1] == 'write':
        found = [dict(id=f'{case["kind"]}-{i}', deck=f'axis-{i // SLIDES + 1}', slide=i % SLIDES + 1, **case) for i, case in enumerate(cases())]
        for deck in sorted({case['deck'] for case in found}):
            slides = [(case['id'], ((960 - case['width']) / 2, (540 - case['height']) / 2, case['width'], case['height']), chart(case)) for case in found if case['deck'] == deck]
            chart_decks.write(os.path.join(sys.argv[3], deck + '.pptx'), sys.argv[2], slides)
        save(sys.argv[4], dict(license='CC0-1.0', author='PowerSharp team', producer=None, cases=found))
        return
    folder, path, producer = sys.argv[2:5]
    content = json.load(open(path, encoding='utf-8'))
    content['producer'] = producer
    pages, missing = {}, 0
    for case in content['cases']:
        pdf = os.path.join(folder, case['deck'] + '.pdf')
        if case['deck'] not in pages:
            pages[case['deck']] = chart_decks.words(pdf)
        svg = chart_decks.run('pdftocairo', '-svg', '-f', str(case['slide']), '-l', str(case['slide']), pdf, '-')
        raw = chart_decks.run('pdftotext', '-raw', '-f', str(case['slide']), '-l', str(case['slide']), pdf, '-')
        case['axes'] = {}
        for name in ('x', 'y') if case['kind'] == 'scatter' else ('value',):
            case['axes'][name], problem = scale(pages[case['deck']][case['slide'] - 1], raw, svg, case, name)
            if problem:
                missing += 1
                print(case['id'], name, problem)
    print(sum(len(case['axes']) for case in content['cases']), 'axes')
    save(path, content)
    print(missing, 'not read')


def save(path, content):
    rows = ',\n'.join('    ' + json.dumps(case) for case in content.pop('cases'))
    head = json.dumps(content, indent=2)[:-2]
    with open(path, 'w', encoding='utf-8', newline='\n') as target:
        target.write(f'{head},\n  "cases": [\n{rows}\n  ]\n}}\n')


main()
