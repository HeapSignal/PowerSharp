"""Charts whose legend and whose drawing show an order, and the order that PowerPoint gave them. See README.md.

  legend_order.py write <blank.pptx> <folder> <manifest.json>   writes the decks legend-order.pptx and drawing-order.pptx, and the manifest without PowerPoint's order
  legend_order.py read <folder with the two .pdf> <manifest.json> <producer>   adds the order: Poppler (pdftotext, pdftoppm) reads PowerPoint's PDF files
"""
import json, os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, '..'), os.path.join(HERE, '..', 'observations')]
import chart_decks
import new_chart_fixtures as nf

BOX = (60, 40, 840, 460)
COLORS = ('C00000', '0000C0', '00A000', 'E0A000', 'A000A0')
TREND, ERROR, AXIS, DROP = '404040', '808000', 'FF00FF', '008080'
PRIMARY, SECONDARY = ('111', '222'), ('333', '444')
DECKS = ('legend-order', 'drawing-order')
CASES = []


def solid(color):
    return f'<a:solidFill><a:srgbClr val="{color}"/></a:solidFill>'


def stroke(color, width):
    return f'<a:ln w="{round(width * 12700)}">{solid(color)}</a:ln>'


def trend(name, kind='linear', width=3, color=TREND):
    period = '<c:period val="2"/>' if kind == 'movingAvg' else ''
    return f'<c:trendline><c:name>{name}</c:name><c:spPr>{stroke(color, width)}</c:spPr><c:trendlineType val="{kind}"/>{period}<c:dispRSqr val="0"/><c:dispEq val="0"/></c:trendline>'


def series(k, kind, trends='', values=None, order=None, width=3, errors=''):
    values = values or nf.vals(k)
    look = f'<c:spPr>{stroke(COLORS[k], width)}</c:spPr>' if kind in ('line', 'scatter') else f'<c:spPr>{solid(COLORS[k])}</c:spPr>'
    look += {'line': '<c:marker><c:symbol val="none"/></c:marker>', 'scatter': '<c:marker><c:symbol val="none"/></c:marker>', 'bar': '<c:invertIfNegative val="0"/>'}.get(kind, '')
    name = nf.tx(k).replace(f'Name {k + 1}', f'S{k + 1}')
    head = f'<c:ser><c:idx val="{k}"/><c:order val="{k if order is None else order}"/>{name}{look}{trends}{errors}'
    column = nf.col(k + 1)
    if kind == 'scatter':
        return head + nf.num('xVal', 'Sheet1!$A$2:$A$5', (1, 2, 3, 4)) + nf.num('yVal', f'Sheet1!${column}$2:${column}$5', values) + '<c:smooth val="0"/></c:ser>'
    return head + nf.cat() + nf.num('val', f'Sheet1!${column}$2:${column}$5', values) + ('<c:smooth val="0"/>' if kind == 'line' else '') + '</c:ser>'


def group(kind, members, grouping=None, direction='col', axes=PRIMARY, gap=50, overlap=None, extra=''):
    ids = ''.join(f'<c:axId val="{i}"/>' for i in axes)
    grouping = f'<c:grouping val="{grouping or ("clustered" if kind == "bar" else "standard")}"/>'
    vary, members = '<c:varyColors val="0"/>', ''.join(members)
    if kind == 'bar':
        overlap = 100 if overlap is None and 'tacked' in grouping else overlap
        return f'<c:barChart><c:barDir val="{direction}"/>{grouping}{vary}{members}<c:gapWidth val="{gap}"/>' + (f'<c:overlap val="{overlap}"/>' if overlap else '') + ids + '</c:barChart>'
    if kind == 'scatter':
        return f'<c:scatterChart><c:scatterStyle val="lineMarker"/>{vary}{members}{ids}</c:scatterChart>'
    return f'<c:{kind}Chart>{grouping}{vary}{members}{extra}' + ('<c:marker val="1"/>' if kind == 'line' else '') + f'{ids}</c:{kind}Chart>'


def axes(kind='bar', direction='col', maximum=None, second=False, line=''):
    none = '<c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="none"/>'
    scale = f'<c:max val="{maximum}"/><c:min val="0"/>' if maximum else ''
    side, foot = ('b', 'l') if direction == 'bar' else ('l', 'b')
    own = f'<c:spPr>{stroke(AXIS, 6)}</c:spPr>' if line else ''
    value = nf.valax(extra=none + own, scal=scale, grid='', pos=side, tail='<c:crossBetween val="between"/>')
    if kind == 'scatter':
        return nf.valax(extra=none, scal='', grid='', pos='b', tail='<c:crossBetween val="midCat"/>', i=111, x=222) + value.replace('"between"', '"midCat"')
    text = nf.catax(extra=none + own, pos=foot) + value
    if second:
        text += (nf.catax(extra=none, d='<c:delete val="1"/>') + nf.valax(extra=none, scal=scale, grid='', pos='r', tail='<c:crossBetween val="between"/>')).replace('"111"', '"333"').replace('"222"', '"444"').replace(
            '<c:crosses val="autoZero"/><c:crossBetween', '<c:crosses val="max"/><c:crossBetween')
    return text


def legends(name, plot, ours=None):
    for side, letter in (('right', 'r'), ('top', 't'), ('bottom', 'b')):
        legend = f'<c:legend><c:legendPos val="{letter}"/><c:overlay val="0"/></c:legend>'
        CASES.append(dict(id=f'{name}-{side}', deck='legend-order', chart=nf.space(plot, legend=legend), **(dict(ours=ours) if ours else {})))


def drawing(name, plot, *places, ours=None):
    """A chart without a legend, whose plot area has 5 to 95 percent of it, and shares of the plot area from the left and from the bottom where series meet.
    With `ours`, the series that PowerSharp has in front at each place, because PowerPoint for Windows does it so or was not measured (README.md)."""
    found = [dict(x=round(BOX[0] + BOX[2] * (0.05 + 0.9 * x), 2), y=round(BOX[1] + BOX[3] * (0.95 - 0.9 * y), 2)) for x, y in places]
    for place, k in zip(found, ours or ()):
        place['ours'] = COLORS[k]
    CASES.append(dict(id='drawing-' + name, deck='drawing-order', chart=nf.space(plot, layout=nf.INNER), places=found))


def cases():
    three = lambda kind: [series(0, kind, trend('T1a') + trend('T1b', 'movingAvg')), series(1, kind), series(2, kind, trend('T3'))]
    legends('trend-columns', group('bar', three('bar')) + axes())
    legends('trend-bars', group('bar', three('bar'), direction='bar') + axes(direction='bar'))
    legends('trend-lines', group('line', three('line')) + axes())
    legends('trend-scatter', group('scatter', three('scatter')) + axes('scatter'))
    legends('trend-reordered', group('bar', [series(k, 'bar', trend(f'T{k + 1}'), order=2 - k) for k in (2, 1, 0)]) + axes())
    legends('file-order-columns', group('bar', [series(k, 'bar', trend(f'T{k + 1}')) for k in (2, 0, 1)]) + axes(), ours=['S1', 'S2', 'S3', 'T1', 'T2', 'T3'])
    legends('trend-combination', group('bar', [series(0, 'bar', trend('T1')), series(1, 'bar')]) + group('line', [series(2, 'line', trend('T3')), series(3, 'line')]) + axes())
    legends('trend-secondary', group('bar', [series(1, 'bar', trend('T2'))]) + group('line', [series(0, 'line', trend('T1'))], axes=SECONDARY) + axes(second=True))
    legends('combination', group('line', [series(0, 'line')]) + group('bar', [series(1, 'bar'), series(2, 'bar')]) + group('area', [series(3, 'area')]) + axes())
    legends('stacked-columns-line', group('bar', [series(k, 'bar') for k in range(3)], 'stacked') + group('line', [series(3, 'line')]) + axes())
    legends('stacked-bars', group('bar', [series(k, 'bar') for k in range(3)], 'stacked', 'bar') + axes(direction='bar'))
    legends('percent-areas', group('area', [series(k, 'area') for k in range(3)], 'percentStacked') + axes())

    flat = lambda value: (value,) * 4
    drawing('columns', group('bar', [series(k, 'bar', values=flat(2)) for k in range(3)], overlap=100) + axes(maximum=4), (0.375, 0.25))
    # The place in the file against c:order: S3 is first in the file, S1 second and S2 last, and c:order is that of the names, or the other way around.
    mixed = lambda kind, values=None, turn=False, width=3: [series(k, kind, values=values, order=2 - k if turn else k, width=width) for k in (2, 0, 1)]
    for turn in (False, True):
        suffix = '-turned' if turn else ''
        drawing('file-order-columns' + suffix, group('bar', mixed('bar', flat(2), turn), gap=0) + axes(maximum=4), (0.29, 0.25), (0.375, 0.25), (0.46, 0.25), ours=(2, 1, 0) if turn else (0, 1, 2))
        drawing('file-order-overlap' + suffix, group('bar', mixed('bar', flat(2), turn), overlap=100) + axes(maximum=4), (0.375, 0.25), ours=(0,) if turn else (2,))
        drawing('file-order-lines' + suffix, group('line', mixed('line', flat(2), turn, 8)) + axes(maximum=4), (0.5, 0.5), ours=(0,) if turn else (2,))
    # The groups are in the file from the front to the back.
    drawing('kinds', group('line', [series(0, 'line', values=flat(1), width=8)]) + group('bar', [series(1, 'bar', values=flat(2))]) + group('area', [series(2, 'area', values=flat(3))]) + axes(maximum=4),
            (0.375, 0.25), (0.375, 0.4), (0.375, 0.6))
    # One group on each axis: which kinds and which axis lie in front.
    values = dict(area=3, bar=2, line=1)
    for first in values:
        for second in values:
            low = min(values[first], values[second])
            shapes = [group(kind, [series(k, kind, values=flat(values[kind] if first != second else 2 - k * (kind != 'line')), width=8)], axes=ids) for k, (kind, ids) in enumerate(((first, PRIMARY), (second, SECONDARY)))]
            places = (0.375, low / 4 if 'line' in (first, second) else 0.2)
            if first == second == 'line':
                places = (0.375, 0.5)
            drawing(f'{first}-with-secondary-{second}', ''.join(shapes) + axes(maximum=4, second=True), places, ours=(1,) if values[first] < values[second] else None)
    drawing('secondary-line-first-in-the-file', group('line', [series(0, 'line', values=flat(1), width=8)], axes=SECONDARY) + group('line', [series(1, 'line', values=flat(1), width=8)]) + axes(maximum=4, second=True), (0.375, 0.25), ours=(1,))
    error = f'<c:errBars><c:errBarType val="both"/><c:errValType val="fixedVal"/><c:noEndCap val="1"/><c:val val="1"/><c:spPr>{stroke(ERROR, 8)}</c:spPr></c:errBars>'
    drawing('trend', group('bar', [series(0, 'bar', trend('T1', width=8), flat(2), errors=error), series(1, 'bar', values=flat(3))], overlap=100)
            + group('line', [series(2, 'line', values=(3, 1, 3, 1), width=8)]) + axes(maximum=4), (0.375, 0.5), (0.32, 0.5), (0.375, 0.65), (0.25, 0.5))
    drawing('errors-and-line', group('bar', [series(0, 'bar', values=flat(2), errors=error)]) + group('line', [series(1, 'line', values=flat(2.5), width=8)]) + axes(maximum=4), (0.375, 0.625))
    drops = f'<c:dropLines><c:spPr>{stroke(DROP, 8)}</c:spPr></c:dropLines>'
    drawing('drop-lines', group('line', [series(0, 'line', values=flat(3), width=8), series(1, 'line', values=flat(1), width=8)], extra=drops) + axes(maximum=4), (0.375, 0.25), (0.375, 0.5))
    drawing('axis', group('bar', [series(0, 'bar', values=flat(2))], gap=0) + axes(maximum=4, line='own'), (0.375, 0.004), (0.002, 0.25))


def main():
    if sys.argv[1] == 'write':
        cases()
        for deck in DECKS:
            own = [case for case in CASES if case['deck'] == deck]
            for slide, case in enumerate(own, 1):
                case['slide'] = slide
            chart_decks.write(os.path.join(sys.argv[3], deck + '.pptx'), sys.argv[2], [(case['id'], BOX, case.pop('chart')) for case in own])
        save(sys.argv[4], dict(license='CC0-1.0', author='PowerSharp team', producer=None), CASES)
        return
    folder, path, producer = sys.argv[2:5]
    content = json.load(open(path, encoding='utf-8'))
    found = content.pop('cases')
    content['producer'] = producer
    words = {deck: chart_decks.words(os.path.join(folder, deck + '.pdf')) for deck in DECKS}
    for case in found:
        pdf, page = os.path.join(folder, case['deck'] + '.pdf'), case['slide']
        if 'places' in case:
            header, pixels = chart_decks.run('pdftoppm', '-f', str(page), '-l', str(page), '-scale-to-x', '1920', '-scale-to-y', '1080', pdf, text=False).split(b'\n255\n', 1)
            assert header.split()[1:] == [b'1920', b'1080'], header
            for place in case['places']:
                at = 3 * (int(place['y'] * 2) * 1920 + int(place['x'] * 2))
                place['color'] = pixels[at:at + 3].hex().upper()
        else:
            # Entries of one row are within half a line of each other.
            entries = [word for word in words[case['deck']][page - 1] if re.fullmatch(r'[ST]\d[ab]?', word[4])]
            case['entries'] = [word[4] for word in sorted(entries, key=lambda word: (round(word[1] / 6), word[0]))]
    save(path, content, found)


def save(path, head, found):
    rows = ',\n'.join('    ' + json.dumps(case) for case in found)
    with open(path, 'w', encoding='utf-8', newline='\n') as target:
        target.write(json.dumps(head, indent=2)[:-2] + f',\n  "cases": [\n{rows}\n  ]\n}}\n')


if __name__ == '__main__':
    main()
