"""Charts without formatting of their own, and where to look at PowerPoint's pictures of them. See README.md.

  calibration.py write <blank.pptx> <folder> <manifest.json>   writes the decks calibration-<n>.pptx and the manifest
  calibration.py read <folder with calibration-<n>.pdf> <manifest.json> <producer>   adds the fonts of the texts: Poppler (pdftohtml, pdftotext) reads PowerPoint's PDF files
"""
import html, json, os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, '..'), os.path.join(HERE, '..', 'observations')]
import chart_decks
import new_chart_fixtures as nf

BOX = (60, 40, 840, 460)
SLIDES = 40
CS = 'http://schemas.microsoft.com/office/drawing/2012/chartStyle'
A = 'http://schemas.openxmlformats.org/drawingml/2006/main'
ACCENTS = ('4472C4', 'ED7D31', 'A5A5A5', 'FFC000', '5B9BD5', '70AD47')
# The height of a word of Arial in PDF files, in em: ascent 1854 and descent 434 of 2048.
ARIAL = 2288 / 2048
CASES = []


def point(x, y):
    """A place in the plot area, which has 5 to 95 percent of the chart: shares from the left and from the bottom, as points of the slide."""
    return [round(BOX[0] + BOX[2] * (0.05 + 0.9 * x), 2), round(BOX[1] + BOX[3] * (0.95 - 0.9 * y), 2)]


def sample(element, at, what='fill', **more):
    return dict(element=element, what=what, x=at[0], y=at[1], **more)


def on_mac(samples, elements, color):
    """PowerPoint for macOS draws these elements in another color than PowerPoint 16.0 build 20625 for Windows does (docs/notes/chart-observations.md, statements `structure` and `extras`)."""
    for item in samples:
        if item['element'] in elements:
            item['macOS'] = color
    return samples


def add(name, theme, chart, samples=(), texts=(), parts=()):
    CASES.append(dict(id=name, theme=theme, chart=chart, samples=list(samples), texts=list(texts), parts=list(parts)))


def style(number):
    return f'<c:style val="{number}"/>' if number else ''


def axes(maximum, major=None, minor=None, grid='<c:majorGridlines/>'):
    none = '<c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="none"/>'
    tail = (f'<c:majorUnit val="{major}"/>' if major else '') + (f'<c:minorUnit val="{minor}"/>' if minor else '')
    return nf.catax(extra=none) + nf.valax(extra=none, scal=f'<c:max val="{maximum}"/><c:min val="0"/>', grid=grid, tail='<c:crossBetween val="between"/>' + tail)


def bars(count, number, head='', vary=False, points=1, **more):
    """Bars of the value 1 on an axis to 1.25; with `vary` one series of several points."""
    gap = 100 if count * points < 10 else 0
    series = [nf.ser(k, v=(1,) * points, idx=k) for k in range(count)]
    chart = nf.space(nf.bar(series, vary=f'<c:varyColors val="{int(vary)}"/>', gap=f'<c:gapWidth val="{gap}"/>', axes=axes(1.25)), layout=nf.INNER, style=head + style(number), **more)
    found = []
    for i in range(points):
        for k in range(count):
            left = (i + (gap / 200 + k) / (count + gap / 100)) / points
            width = 1 / (count + gap / 100) / points
            index = dict(series=k, **(dict(point=i) if points > 1 else {}))
            found.append(sample('series', point(left + width / 2, 0.5), **index))
            if (number - 1) // 8 in (1, 4) and gap:
                found.append(sample('series', point(left, 0.45), 'line', **index))
    return chart, found


def structure(number, head='', look=0):
    """One bar in the right half, and gridlines every 0.25 with minor ones between."""
    chart = nf.space(nf.bar([nf.ser(0, v=(None, 1))], axes=axes(1, 0.5, 0.25, '<c:majorGridlines/><c:minorGridlines/>')), layout=nf.INNER, style=head + style(number))
    found = [
        sample('chartArea', [BOX[0] + 15, BOX[1] + 10]), sample('chartArea', [BOX[0], BOX[1] + 200], 'line'), sample('plotArea', point(0.2, 0.62)),
        sample('majorGridlines', point(0.2, 0.5), 'line'), sample('minorGridlines', point(0.2, 0.75), 'line'),
        sample('valueAxis', point(0, 0.6), 'line'), sample('categoryAxis', point(0.2, 0), 'line')]
    if (number or look) > 40:
        on_mac(found, ('majorGridlines', 'valueAxis', 'categoryAxis'), '8A8C92' if look else '102040')
    elif number > 34:
        on_mac(found, ('plotArea',), ACCENTS[number - 35])
    return chart, found


def lines(number):
    series = [nf.ser(k, v=(k + 1,) * 4, before='<c:marker><c:symbol val="none"/></c:marker>', after='<c:smooth val="0"/>') for k in range(3)]
    chart = nf.space(nf.line(series, axes=axes(4, grid='')), layout=nf.INNER, style=style(number))
    return chart, [sample('series', point(0.4, (k + 1) / 4), 'line', series=k, width=True) for k in range(3)]


def markers(number):
    own = '<c:marker><c:symbol val="square"/><c:size val="40"/></c:marker>'
    series = [nf.ser(k, v=(k + 1,) * 4, before=own, after='<c:smooth val="0"/>') for k in range(3)]
    chart = nf.space(nf.line(series, axes=axes(4, grid='')), layout=nf.INNER, style=style(number))
    # Above the line of the series, inside of the marker; and on its upper edge.
    up = lambda at, by: [at[0], round(at[1] - by, 2)]
    return chart, [sample('marker', up(point(0.375, (k + 1) / 4), 13), series=k) for k in range(3)] + [sample('marker', up(point(0.375, (k + 1) / 4), 20), 'line', series=k) for k in range(3)]


def extras(number):
    """Up and down bars, drop and high-low lines without the lines of the series: 4, 2 is a down bar and 2, 5 an up bar."""
    hidden = '<c:spPr><a:ln><a:noFill/></a:ln></c:spPr><c:marker><c:symbol val="none"/></c:marker>'
    series = [nf.ser(k, v=v, before=hidden, after='<c:smooth val="0"/>') for k, v in enumerate(((4, 2, 3, 5), (6, 7, 7, 8), (2, 5, 6, 1)))]
    chart = nf.space(nf.line(series, mid=nf.updown, axes=axes(10, grid='')), layout=nf.INNER, style=style(number))
    return chart, [
        sample('downBars', point(0.125 + 0.03, 0.3)), sample('upBars', point(0.375 + 0.03, 0.35)),
        sample('highLowLines', point(0.125, 0.5), 'line'), sample('dropLines', point(0.125, 0.1), 'line')]


def analysis(number):
    """A trendline through bars of the same height, and error bars above them."""
    own = ('<c:invertIfNegative val="0"/><c:trendline><c:trendlineType val="linear"/><c:dispRSqr val="0"/><c:dispEq val="0"/></c:trendline>'
           '<c:errBars><c:errBarType val="plus"/><c:errValType val="fixedVal"/><c:noEndCap val="1"/><c:val val="1"/></c:errBars>')
    chart = nf.space(nf.bar([nf.ser(0, v=(2,) * 4, before=own)], axes=axes(4, grid='')), layout=nf.INNER, style=style(number))
    found = [sample('trendline', point(0.25, 0.5), 'line', series=0), sample('errorBars', point(0.375, 0.65), 'line', series=0)]
    return chart, on_mac(found, ('errorBars',), '102040') if 34 < number < 41 else found


def style_part():
    """A style part with every entry of the schema, which asks for red and bold elements."""
    names = ('axisTitle categoryAxis chartArea dataLabel dataLabelCallout dataPoint dataPoint3D dataPointLine dataPointMarker dataPointMarkerLayout dataPointWireframe dataTable downBar dropLine errorBar '
             'floor gridlineMajor gridlineMinor hiLoLine leaderLine legend plotArea plotArea3D seriesAxis seriesLine title trendline trendlineLabel upBar valueAxis wall').split()
    red = '<a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>'
    entry = lambda n: (f'<cs:{n}><cs:lnRef idx="0"/><cs:fillRef idx="0"/><cs:effectRef idx="0"/><cs:fontRef idx="minor"/><cs:spPr>{red}<a:ln w="38100">{red}</a:ln></cs:spPr><cs:defRPr sz="2400" b="1"/></cs:{n}>'
                       if n != 'dataPointMarkerLayout' else '<cs:dataPointMarkerLayout symbol="circle" size="20"/>')
    return f'<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n<cs:chartStyle xmlns:cs="{CS}" xmlns:a="{A}" id="201">{"".join(map(entry, names))}</cs:chartStyle>'.encode()


def color_part():
    colors = ''.join(f'<a:srgbClr val="{c}"/>' for c in ('FF0000', '00FF00', '0000FF'))
    return f'<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n<cs:colorStyle xmlns:cs="{CS}" xmlns:a="{A}" meth="cycle" id="10">{colors}<cs:variation/></cs:colorStyle>'.encode()


LOOK = 'http://schemas.microsoft.com/office/2011/relationships/'
PARTS = [('style{i}.xml', LOOK + 'chartStyle', 'application/vnd.ms-office.chartstyle+xml', style_part()), ('colors{i}.xml', LOOK + 'chartColorStyle', 'application/vnd.ms-office.chartcolorstyle+xml', color_part())]
STYLE14 = '<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice Requires="c14" xmlns:c14="http://schemas.microsoft.com/office/drawing/2007/8/2/chart"><c14:style val="%d"/></mc:Choice><mc:Fallback><c:style val="%d"/></mc:Fallback></mc:AlternateContent>'


def heading(text):
    return f'<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr><a:r><a:rPr lang="en-US"/><a:t>{text}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title>'


def text(number=0, properties='', table=False):
    labels = nf.lbls().replace('<c:dLbls>', '<c:dLbls><c:numFmt formatCode="0.00" sourceLinked="0"/>')
    first = nf.ser(0, before='<c:invertIfNegative val="0"/>' + labels + '<c:trendline><c:trendlineType val="linear"/><c:dispRSqr val="0"/><c:dispEq val="1"/></c:trendline>')
    chart = nf.space(nf.bar([first, nf.ser(1)], axes=nf.catax(tx=heading('Kinds')) + nf.valax(tx=heading('Amounts')) + (nf.DT if table else '')),
                     title=heading('Overview'), atd='<c:autoTitleDeleted val="0"/>', legend=nf.LEG, style=style(number), txpr=properties)
    found = [dict(element=e, text=t) for e, t in (('title', 'Overview'), ('categoryAxisTitle', 'Kinds'), ('valueAxisTitle', 'Amounts'), ('legend', 'Name 2'), ('dataLabels', '4.00'), ('dataTable' if table else 'categoryAxis', 'C1'), ('valueAxis', '7'))]
    return chart, found


def cases():
    for number in range(1, 49):
        add(f'style-{number}', 'plain', *bars(3, number))
    for count in (1, 2, 4, 5, 7):
        for number in (1, 2, 3):
            add(f'style-{number}-series-{count}', 'plain', *bars(count, number))
    for count in (56, 60):
        for number in (1, 2, 3, 41):
            add(f'style-{number}-series-{count}', 'plain', *bars(count, number))
    add('style-absent', 'plain', *bars(3, 0))
    for number, points in ((2, 7), (3, 7), (1, 7), (2, 60), (3, 60)):
        add(f'vary-{number}-points-{points}', 'plain', *bars(1, number, vary=True, points=points))
    for number in range(1, 49, 1):
        if (number - 1) % 8 < 3:
            add(f'fills-{number}', 'marked', *bars(3, number))
    for number in (1, 2, 3, 9, 10, 11, 17, 18, 19, 25, 26, 27, 33, 34, 35, 36, 41, 42, 43):
        add(f'structure-{number}', 'plain', *structure(number))
        add(f'extras-{number}', 'plain', *extras(number))
    for number in (2, 10, 18, 26, 34, 35, 42):
        add(f'lines-{number}', 'plain', *lines(number))
        add(f'markers-{number}', 'plain', *markers(number))
        add(f'analysis-{number}', 'plain', *analysis(number))
    for number in (2, 10, 34, 42):
        add(f'c14-style-{number}', 'plain', *bars(3, 0, head=STYLE14 % (100 + number, number)))
        add(f'c14-structure-{number}', 'plain', *structure(0, head=STYLE14 % (100 + number, number), look=number))
        add(f'parts-{number}', 'plain', *bars(3, number), parts=PARTS)
        add(f'parts-structure-{number}', 'plain', *structure(number), parts=PARTS)
    for name, arguments in (('defaults', {}), ('style-10', dict(number=10)), ('style-34', dict(number=34)), ('style-42', dict(number=42)), ('table', dict(table=True)),
                            *((f'size-{s}', dict(properties=nf.tp(f'sz="{s}00"'))) for s in (7, 12, 20)), ('regular', dict(properties=nf.tp('b="0"'))), ('bold', dict(properties=nf.tp('b="1"')))):
        chart, found = text(**arguments)
        add('text-' + name, 'plain', chart, texts=found)
    chart, found = text(number=2)
    add('text-parts', 'plain', chart, texts=found, parts=PARTS)


def themed(theme):
    """The deck with a theme whose colors differ from every color that a chart could use by itself, and whose fills are all in the color (`plain`) or tell which of the three was used (`marked`)."""
    fills = ('<a:schemeClr val="phClr"/>',) * 3 if theme == 'plain' else ('<a:schemeClr val="phClr"/>', '<a:srgbClr val="00C000"/>', '<a:srgbClr val="C000C0"/>')
    scheme = ('<a:fmtScheme name="Test"><a:fillStyleLst>' + ''.join(f'<a:solidFill>{c}</a:solidFill>' for c in fills) + '</a:fillStyleLst><a:lnStyleLst>'
              + ''.join(f'<a:ln w="{w}"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>' for w in (25400, 50800, 101600))
              + '</a:lnStyleLst><a:effectStyleLst>' + '<a:effectStyle><a:effectLst/></a:effectStyle>' * 3 + '</a:effectStyleLst><a:bgFillStyleLst>'
              + '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>' * 3 + '</a:bgFillStyleLst></a:fmtScheme>')
    colors = dict(dk1='102040', lt1='E0F0D0', dk2='404000', lt2='F0C0C0', **{f'accent{i}': c for i, c in enumerate(ACCENTS, 1)})

    def change(name, content):
        if name.startswith('ppt/theme/') and name.endswith('.xml'):
            x = re.sub(r'(?s)<a:fmtScheme.*?</a:fmtScheme>', lambda _: scheme, content.decode())
            for key, value in colors.items():
                x = re.sub(rf'(?s)<a:{key}>.*?</a:{key}>', f'<a:{key}><a:srgbClr val="{value}"/></a:{key}>', x)
            return x.encode()
        if re.match(r'ppt/slides/slide\d+\.xml$', name):
            background = '<p:bg><p:bgPr><a:solidFill><a:srgbClr val="00FFFF"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>'
            return re.sub(r'(<p:cSld[^>]*>)(<p:bg>.*?</p:bg>)?', lambda m: m[1] + background, content.decode(), count=1).encode()
        return content
    return change


def main():
    if sys.argv[1] == 'write':
        cases()
        deck = 0
        for theme in ('plain', 'marked'):
            own = [case for case in CASES if case['theme'] == theme]
            for start in range(0, len(own), SLIDES):
                deck += 1
                group = own[start:start + SLIDES]
                for i, case in enumerate(group, 1):
                    case.update(deck=f'calibration-{deck}', slide=i)
                chart_decks.write(os.path.join(sys.argv[3], f'calibration-{deck}.pptx'), sys.argv[2], [(case['id'], BOX, case['chart'], case['parts']) for case in group], themed(theme))
        save(sys.argv[4], dict(license='CC0-1.0', author='PowerSharp team', producer=None, background='00FFFF'), CASES)
        return
    folder, path, producer = sys.argv[2:5]
    content = json.load(open(path, encoding='utf-8'))
    found = content.pop('cases')
    content['producer'] = producer
    for case in found:
        if case.get('texts'):
            fonts(os.path.join(folder, case['deck'] + '.pdf'), case)
    save(path, content, found)


def fonts(pdf, case):
    """The font, size, weight and color of each text."""
    page = str(case['slide'])
    xml = chart_decks.run('pdftohtml', '-xml', '-i', '-stdout', '-fontfullname', '-f', page, '-l', page, pdf)
    specs = {m[1]: m for m in re.finditer(r'<fontspec id="(\d+)" size="([\d.]+)" family="([^"]*)" color="#(\w+)"', xml)}
    texts = [(html.unescape(re.sub('<[^>]*>', '', m[2])).strip(), specs[m[1]], '<b>' in m[2]) for m in re.finditer(r'<text [^>]*font="(\d+)">(.*?)</text>', xml)]
    boxes = chart_decks.words(pdf)[case['slide'] - 1]
    for item in case['texts']:
        own = [t for t in texts if item['text'] in t[0]]
        if not own:
            # Turned text can come in pieces, which are next to each other.
            own = [t for i, t in enumerate(texts) if any(''.join(p[0] for p in texts[i:i + n]) == item['text'] for n in range(2, 9))]
        if not own:
            print(case['id'], 'has no text', item['text'], [t[0] for t in texts])
            continue
        _, spec, bold = own[0]
        # The box of a word is as high as the ascent and the descent of its font, here Arial, or as wide when the word is turned.
        extents = {round((min(x2 - x1, y2 - y1) if item['element'] == 'valueAxisTitle' else y2 - y1) / ARIAL, 1) for x1, y1, x2, y2, word in boxes if word == item['text'].split()[0]}
        assert len(extents) <= 1, (case['id'], item, extents)
        item.update(font=re.sub(r'^[A-Z]{6}\+', '', spec[3]), size=extents.pop() if extents else None, color=spec[4].upper(), bold=bold)


def save(path, head, found):
    rows = ',\n'.join('    ' + json.dumps({k: case[k] for k in ('id', 'deck', 'slide', 'theme', 'samples', 'texts') if case.get(k) or k not in ('samples', 'texts')}) for case in found)
    with open(path, 'w', encoding='utf-8', newline='\n') as target:
        target.write(json.dumps(head, indent=2)[:-2] + f',\n  "cases": [\n{rows}\n  ]\n}}\n')


if __name__ == '__main__':
    main()
