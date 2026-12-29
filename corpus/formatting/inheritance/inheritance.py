"""Decks whose shapes, placeholders and backgrounds take their formatting from every level of the chain, and what PowerPoint draws for them. See README.md.

  inheritance.py write <blank.pptx> <folder> <cases.json>   writes the decks, and the cases without what PowerPoint draws
  inheritance.py read <folder with the .pdf files> <cases.json> <producer>   adds it: Poppler (pdftoppm, pdftocairo) reads PowerPoint's PDF files
"""
import json, os, re, sys, zipfile
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'charts'))
from chart_decks import run

NS = ('xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" '
      'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"')
R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
P = 'http://schemas.openxmlformats.org/package/2006/relationships'
CT = 'application/vnd.openxmlformats-officedocument.presentationml.'
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
SIZE = (180, 100)
# The deck inheritance-range has style references behind the last entry of the theme. PowerPoint has not opened it (README.md).
DECKS = ('inheritance-shapes', 'inheritance-grounds', 'inheritance-range')
CASES = []


def solid(color):
    return f'<a:solidFill><a:srgbClr val="{color}"/></a:solidFill>' if color else '<a:noFill/>'


def scheme(name, change=''):
    return f'<a:solidFill><a:schemeClr val="{name}">{change}</a:schemeClr></a:solidFill>'


def ln(width=None, color=None, dash='', cap='', join=''):
    fill = '' if color is None else solid(color)
    return (f'<a:ln{f""" w="{round(width * 12700)}" """.rstrip() if width else ""}{f""" cap="{cap}" """.rstrip() if cap else ""}>{fill}'
            + (f'<a:prstDash val="{dash}"/>' if dash else '') + (f'<a:{join}/>' if join else '') + '</a:ln>')


def shadow(color, direction):
    """A sharp shadow, 20 pt to the right (0) or below (90)."""
    return f'<a:effectLst><a:outerShdw blurRad="0" dist="254000" dir="{direction * 60000}" algn="ctr" rotWithShape="0">{color}</a:outerShdw></a:effectLst>'


def style(fill=0, line=0, effect=0, colors=('accent1', 'accent2', 'accent3')):
    ref = lambda tag, index, color: f'<a:{tag} idx="{index}">' + (f'<a:schemeClr val="{color}"/>' if color else '') + f'</a:{tag}>'
    return f'<p:style>{ref("lnRef", line, colors[1])}{ref("fillRef", fill, colors[0])}{ref("effectRef", effect, colors[2])}<a:fontRef idx="minor"/></p:style>'


def place(slot):
    """The box of a place on the slide in points: four columns and three rows."""
    return 30 + slot % 4 * 235, 30 + slot // 4 * 170, *SIZE


def shape(name, number, slot=None, look='', styled='', holder='', attributes=''):
    x, y, w, h = place(slot) if slot is not None else (0, 0, 0, 0)
    frame = f'<a:xfrm><a:off x="{x * 12700}" y="{y * 12700}"/><a:ext cx="{w * 12700}" cy="{h * 12700}"/></a:xfrm>' if slot is not None else ''
    preset = '' if holder and slot is None else '<a:prstGeom prst="rect"><a:avLst/></a:prstGeom>'
    locks = '<p:cNvSpPr><a:spLocks noGrp="1"/></p:cNvSpPr>' if holder else '<p:cNvSpPr/>'
    return (f'<p:sp{attributes}><p:nvSpPr><p:cNvPr id="{number}" name="{name}"/>{locks}<p:nvPr>{holder}</p:nvPr></p:nvSpPr><p:spPr>{frame}{preset}{look}</p:spPr>{styled}'
            '<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US" sz="800"/><a:t>x</a:t></a:r></a:p></p:txBody></p:sp>')


def tree(shapes, background=''):
    return (f'<p:cSld>{f"<p:bg>{background}</p:bg>" if background else ""}<p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x="0" y="0"/>'
            f'<a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>{"".join(shapes)}</p:spTree></p:cSld>')


def own_bg(color):
    return f'<p:bgPr>{solid(color)}<a:effectLst/></p:bgPr>'


def ref_bg(index, color='accent4'):
    return f'<p:bgRef idx="{index}"><a:schemeClr val="{color}"/></p:bgRef>'


# What the levels above the slide say. The layouts come first with the background and the placeholders: (index, formatting, style).
FULL = solid('C00040') + ln(6, '004080', 'dash', 'rnd', 'round') + shadow('<a:srgbClr val="808000"/>', 0)
BODY, TITLE = '<p:ph type="body" idx="{}"/>', '<p:ph type="title"/>'
MASTERS = [
    dict(background=own_bg('F0F0D0'), body=(FULL, ''), title=('', style(2, 2, 3)),
         layouts=[dict(background='', title=('', ''), bodies={
             11: ('', ''),
             12: (solid('0080C0') + ln(3), ''),
             13: ('<a:noFill/>' + ln(color='') + '<a:effectLst/>', ''),
             14: ('', style(1, 3, 2, ('accent5', 'accent6', 'accent1'))),
             15: (ln(dash='sysDot', join='miter lim="800000"'), ''),
             16: ('<a:effectLst/>', '')}),
             dict(background=own_bg('D0F0F0'), title=(solid('40C040'), ''), bodies={11: ('', '')}),
             dict(background=ref_bg(1002), title=('', style(1, 1, 0, ('accent5', 'accent6', 'accent1'))), bodies={11: ('', '')})]),
    dict(background=ref_bg(1003), body=('', style(1, 2, 2)), title=(ln(5, 'A02000'), ''),
         layouts=[dict(background='', title=('', ''), bodies={11: ('', ''), 12: (solid('0080C0'), ''), 13: ('', style(3, 0, 0)), 14: ('<a:effectLst/>', ''), 15: (ln(cap='sq'), '')})]),
]
SLIDES = {deck: [] for deck in DECKS}


def slide(name, layout, shapes, background='', checks=(), deck=DECKS[0]):
    """`checks` are the names of the shapes with their places."""
    SLIDES[deck].append((name, layout, tree(shapes, background)))
    if deck == DECKS[2]:
        return
    where = dict(deck=deck, slide=len(SLIDES[deck]))
    CASES.append(dict(id=f'{name}: background', **where))
    CASES.extend(dict(id=f'{name}: {shape_name}', **where, shape=shape_name, box=place(slot)) for shape_name, slot in checks)


def holders(name, layout, look='', styled='', only=None):
    """All placeholders of a layout, each with the same formatting of its own."""
    title, bodies = layout_of(layout)['title'], layout_of(layout)['bodies']
    kinds = ([('title', TITLE)] if title is not None else []) + [(f'body {i}', BODY.format(i)) for i in bodies]
    slide(name, layout, [shape(kind, 2 + k, k, look, styled, holder) for k, (kind, holder) in enumerate(kinds)], checks=[(kind, k) for k, (kind, _) in enumerate(kinds)])


def layout_of(number):
    return [item for master in MASTERS for item in master['layouts']][number]


def plain(name, items, deck=DECKS[1]):
    slide(name, 0, [shape(title, 2 + k, k, look, styled) for k, (title, look, styled) in enumerate(items)], '', [(item[0], k) for k, item in enumerate(items)], deck)


def cases():
    variants = [('nothing', '', ''), ('own fill', solid('8000C0'), ''), ('own no fill', '<a:noFill/>', ''), ('own line color', ln(color='FF8000'), ''), ('own line width', ln(9), ''), ('own no line', ln(color=''), ''),
                ('own dash, cap and join', ln(dash='lgDash', cap='sq', join='bevel'), ''), ('own style', '', style(3, 1, 0)), ('own empty effects', '<a:effectLst/>', ''),
                ('own shadow', shadow('<a:srgbClr val="FF00FF"/>', 90), '')]
    for layout in (0, 3):
        for name, look, styled in variants:
            holders(f'layout {layout + 1}, {name}', layout, look, styled)
    holders('layout 2, nothing', 1)
    holders('layout 3, nothing', 2)

    plain('fill references', [(f'fillRef {i}', '', style(fill=i)) for i in (0, 1, 2, 3, 1000, 1001, 1002, 1003)] + [('no color', '', style(1, 0, 0, (None, None, None)))])
    plain('line and effect references', [(f'lnRef {i}', '', style(line=i)) for i in range(4)] + [(f'effectRef {i}', solid('C0C0C0'), style(effect=i)) for i in range(4)] + [('nothing', '', '')])
    merged = [('only width', ln(9)), ('only color', ln(color='FF8000')), ('only dash', ln(dash='lgDash')), ('only solid dash', ln(dash='solid')), ('only cap', ln(cap='flat')), ('only square cap', ln(cap='sq')), ('only join', ln(join='bevel')),
              ('empty line', '<a:ln/>'), ('no line', ln(color=''))]
    plain('own parts of a line over lnRef 2', [(name, look, style(1, 2)) for name, look in merged])
    plain('own parts of a line without a style', [(name, look, '') for name, look in merged])
    plain('own effects over effectRef', [('empty effects', solid('C0C0C0') + '<a:effectLst/>', style(effect=2)), ('other effects', solid('C0C0C0') + shadow('<a:srgbClr val="FF00FF"/>', 90), style(effect=2)),
                                         ('scheme color', scheme('accent2', '<a:lumMod val="50000"/>'), style(1)), ('no fill', '<a:noFill/>', style(2, 1)), ('dark text color', scheme('tx2'), ''), ('background color', scheme('bg2'), '')])

    # Groups give their fill to the members that ask for it.
    def group(number, look, members, slot):
        x, y, w, h = (12700 * v for v in place(slot))
        frame = f'<a:off x="{x}" y="{y}"/><a:ext cx="{w}" cy="{h}"/><a:chOff x="{x}" y="{y}"/><a:chExt cx="{w}" cy="{h}"/>'
        return f'<p:grpSp><p:nvGrpSpPr><p:cNvPr id="{number}" name="group {number}"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm>{frame}</a:xfrm>{look}</p:grpSpPr>{members}</p:grpSp>'
    asks = '<a:grpFill/>'
    items = [('in a filled group', 0, lambda s: group(20, solid('00A060'), s, 0), asks, ''), ('in a nested group', 1, lambda s: group(21, solid('00A060'), group(22, asks, s, 1), 1), asks, ''),
             ('in a group in a group', 2, lambda s: group(23, solid('00A060'), group(24, solid('A06000'), s, 2), 2), asks, ''), ('in a group without a fill', 3, lambda s: group(25, '', s, 3), asks, ''),
             ('in a group with no fill', 4, lambda s: group(26, '<a:noFill/>', s, 4), asks, ''), ('not asking', 5, lambda s: group(27, solid('00A060'), s, 5), '', ''),
             ('not asking, with a style', 6, lambda s: group(28, solid('00A060'), s, 6), '', style(1)), ('asking, with a style', 7, lambda s: group(29, solid('00A060'), s, 7), asks, style(1)),
             ('asking without a group', 8, lambda s: s, asks, ''), ('nested, the inner group is empty', 9, lambda s: group(30, solid('00A060'), group(31, '', s, 9), 9), asks, '')]
    slide('group fills', 0, [wrap(shape(name, 2 + k, slot, look, styled)) for k, (name, slot, wrap, look, styled) in enumerate(items)], checks=[(item[0], item[1]) for item in items], deck=DECKS[1])

    # Backgrounds: of the slide, of its layout and of its master; and a shape that shows the background over another one.
    for index in (0, 1, 2, 3, 1000, 1001, 1002, 1003):
        slide(f'bgRef {index}', 0, [], ref_bg(index), deck=DECKS[1])
    slide('own background over a layout', 1, [], own_bg('C0FFC0'), deck=DECKS[1])
    slide('background of the layout', 1, [], deck=DECKS[1])
    slide('background reference of the layout', 2, [], deck=DECKS[1])
    slide('background reference of the master', 3, [], deck=DECKS[1])
    under, over = shape('under', 2, 0, solid('000080')), shape('over', 3, 0, '', '', attributes=' useBgFill="1"')
    slide('shape with the background', 0, [under, over], own_bg('C0FFC0'), [('over', 0)], deck=DECKS[1])
    slide('shape with the background of the layout', 1, [under, over], checks=[('over', 0)], deck=DECKS[1])
    slide('shape with the background and a style', 1, [under, over.replace('</p:spPr>', '</p:spPr>' + style(1, 1))], checks=[('over', 0)], deck=DECKS[1])
    slide('shape with the background and a fill', 1, [under, over.replace('</p:spPr>', solid('A02000') + '</p:spPr>')], checks=[('over', 0)], deck=DECKS[1])

    # Behind the last entry of the format scheme.
    plain('range', [(f'fillRef {i}', '', style(fill=i)) for i in (4, 5, 1004)] + [(f'lnRef {i}', '', style(line=i)) for i in (4, 5)] + [('effectRef 4', solid('C0C0C0'), style(effect=4))], DECKS[2])
    for index in (4, 1004):
        slide(f'bgRef {index}', 0, [], ref_bg(index), deck=DECKS[2])


def theme(source):
    fills = scheme('phClr') + scheme('phClr', '<a:lumMod val="50000"/>') + solid('00C000')
    lines = (f'<a:ln w="25400" cap="flat" cmpd="sng" algn="ctr">{scheme("phClr")}<a:prstDash val="solid"/><a:miter lim="800000"/></a:ln>'
             f'<a:ln w="50800" cap="rnd" cmpd="sng" algn="ctr">{scheme("phClr")}<a:prstDash val="sysDash"/><a:round/></a:ln><a:ln w="101600" cap="flat" cmpd="sng" algn="ctr">{solid("804000")}<a:prstDash val="solid"/><a:bevel/></a:ln>')
    effects = ''.join(f'<a:effectStyle>{e}</a:effectStyle>' for e in ('<a:effectLst/>', shadow('<a:schemeClr val="phClr"/>', 0), shadow('<a:srgbClr val="008080"/>', 90)))
    grounds = scheme('phClr') + scheme('phClr', '<a:lumMod val="50000"/>') + solid('E0C0E0')
    x = re.sub(r'(?s)<a:fmtScheme.*?</a:fmtScheme>', lambda _: f'<a:fmtScheme name="Test"><a:fillStyleLst>{fills}</a:fillStyleLst><a:lnStyleLst>{lines}</a:lnStyleLst><a:effectStyleLst>{effects}</a:effectStyleLst>'
               f'<a:bgFillStyleLst>{grounds}</a:bgFillStyleLst></a:fmtScheme>', source)
    colors = dict(dk1='102040', lt1='FFFFFF', dk2='404000', lt2='F0C0C0', accent1='4472C4', accent2='ED7D31', accent3='A5A5A5', accent4='FFC000', accent5='5B9BD5', accent6='70AD47')
    for key, value in colors.items():
        x = re.sub(rf'(?s)<a:{key}>.*?</a:{key}>', f'<a:{key}><a:srgbClr val="{value}"/></a:{key}>', x)
    return x


def rels(*items):
    return HEAD + f'<Relationships xmlns="{P}">' + ''.join(f'<Relationship Id="rId{i}" Type="{R}/{kind}" Target="{target}"/>' for i, (kind, target) in enumerate(items, 1)) + '</Relationships>'


def write(blank, path, slides):
    source = zipfile.ZipFile(blank)
    parts = {n: source.read(n).decode() for n in source.namelist() if not re.search(r'slideMaster|slideLayout|ppt/slides/|ppt/theme/', n)}
    look = theme(source.read('ppt/theme/theme1.xml').decode())
    types, links, master_ids, slide_ids, number, layouts = '', [], '', '', 2147483648, 0
    for m, master in enumerate(MASTERS, 1):
        first = layouts + 1
        ids = ''
        master_ids += f'<p:sldMasterId id="{number}" r:id="rId{100 + m}"/>'
        for layout in master['layouts']:
            layouts += 1
            number += 1
            ids += f'<p:sldLayoutId id="{number}" r:id="rId{layouts - first + 1}"/>'
            shapes = [shape('title', 2, None, *layout['title'], TITLE)] + [shape(f'body {i}', 3 + k, k + 1, *item, BODY.format(i)) for k, (i, item) in enumerate(layout['bodies'].items())]
            parts[f'ppt/slideLayouts/slideLayout{layouts}.xml'] = HEAD + f'<p:sldLayout {NS} preserve="1" userDrawn="1">{tree(shapes, layout["background"])}<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>'
            parts[f'ppt/slideLayouts/_rels/slideLayout{layouts}.xml.rels'] = rels(('slideMaster', f'../slideMasters/slideMaster{m}.xml'))
            types += f'<Override PartName="/ppt/slideLayouts/slideLayout{layouts}.xml" ContentType="{CT}slideLayout+xml"/>'
        number += 1
        shapes = [shape('title', 2, 0, *master['title'], TITLE), shape('body', 3, 1, *master['body'], BODY.format(1))]
        mapping = 'bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"'
        parts[f'ppt/slideMasters/slideMaster{m}.xml'] = HEAD + f'<p:sldMaster {NS}>{tree(shapes, master["background"])}<p:clrMap {mapping}/><p:sldLayoutIdLst>{ids}</p:sldLayoutIdLst></p:sldMaster>'
        parts[f'ppt/slideMasters/_rels/slideMaster{m}.xml.rels'] = rels(*(('slideLayout', f'../slideLayouts/slideLayout{i}.xml') for i in range(first, layouts + 1)), ('theme', f'../theme/theme{m}.xml'))
        parts[f'ppt/theme/theme{m}.xml'] = look
        types += f'<Override PartName="/ppt/slideMasters/slideMaster{m}.xml" ContentType="{CT}slideMaster+xml"/><Override PartName="/ppt/theme/theme{m}.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>'
        links.append((f'rId{100 + m}', 'slideMaster', f'slideMasters/slideMaster{m}.xml'))
    for i, (_, layout, content) in enumerate(slides, 1):
        parts[f'ppt/slides/slide{i}.xml'] = HEAD + f'<p:sld {NS}>{content}<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>'
        parts[f'ppt/slides/_rels/slide{i}.xml.rels'] = rels(('slideLayout', f'../slideLayouts/slideLayout{layout + 1}.xml'))
        types += f'<Override PartName="/ppt/slides/slide{i}.xml" ContentType="{CT}slide+xml"/>'
        slide_ids += f'<p:sldId id="{255 + i}" r:id="rId{200 + i}"/>'
        links.append((f'rId{200 + i}', 'slide', f'slides/slide{i}.xml'))
    old = re.sub(r'<Relationship [^>]*Type="[^"]*/(slideMaster|slide|theme)"[^>]*/>', '', parts['ppt/_rels/presentation.xml.rels'])
    links.append(('rId100', 'theme', 'theme/theme1.xml'))
    parts['ppt/_rels/presentation.xml.rels'] = old.replace('</Relationships>', ''.join(f'<Relationship Id="{i}" Type="{R}/{kind}" Target="{target}"/>' for i, kind, target in links) + '</Relationships>')
    deck = re.sub(r'<p:sldMasterIdLst>.*?</p:sldMasterIdLst>', lambda _: f'<p:sldMasterIdLst>{master_ids}</p:sldMasterIdLst>', parts['ppt/presentation.xml'])
    parts['ppt/presentation.xml'] = re.sub(r'<p:sldIdLst>.*?</p:sldIdLst>', lambda _: f'<p:sldIdLst>{slide_ids}</p:sldIdLst>', deck)
    old = re.sub(r'<Override [^>]*PartName="/ppt/(slideMasters|slideLayouts|slides|theme)/[^>]*/>', '', parts['[Content_Types].xml'])
    parts['[Content_Types].xml'] = old.replace('</Types>', types + '</Types>')
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as target:
        for name, content in parts.items():
            info = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            target.writestr(info, content)


def stroke(svg, box):
    """
    The line around a box: its width, its color, the length of a dash in line widths (0: solid), its cap and its join.
    PowerPoint writes a line as a stroke or as the area that it covers. The cap shows only in dashes, the join only in a solid line; else they are null.
    """
    x, y, w, h = box
    for path in re.findall(r'<path [^>]*>', svg):
        values = dict(re.findall(r'([\w-]+)="([^"]*)"', path))
        is_stroke = values.get('stroke', 'none') != 'none'
        color = re.match(r'rgb\(([\d.]+)%, ([\d.]+)%, ([\d.]+)%\)', values['stroke'] if is_stroke else values.get('fill', ''))
        if not color:
            continue
        a, b, c, d, e, f = map(float, re.findall(r'-?[\d.]+', values.get('transform', '1 0 0 1 0 0')))
        parts = []
        for part in values['d'].split('M')[1:]:
            points = [float(v) for v in re.findall(r'-?[\d.]+', part)]
            pairs = [(a * u + c * v + e, b * u + d * v + f) for u, v in zip(points[::2], points[1::2])]
            if len(pairs) > 1:
                parts.append((pairs, 'C' in part))
        if not parts:
            continue
        every = [pair for pairs, _ in parts for pair in pairs]
        sides = x - min(u for u, _ in every), y - min(v for _, v in every), max(u for u, _ in every) - x - w, max(v for _, v in every) - y - h
        if max(sides) - min(sides) > 0.6 or min(sides) < -0.3:
            continue
        found = dict(color=''.join(f'{round(float(v) * 2.55):02X}' for v in color.groups()))
        if is_stroke:
            scale = abs(a * d - b * c) ** 0.5
            width = float(values['stroke-width']) * scale
            dashes = [float(v) * scale for v in re.findall(r'[\d.]+', values.get('stroke-dasharray', ''))]
            cap = values.get('stroke-linecap', 'butt')
            on = (dashes[0] + (width if cap != 'butt' else 0)) / width if dashes else 0
            return dict(width=round(width, 2), dash=round(on, 1), cap=cap if on else None, join=None if on else values.get('stroke-linejoin', 'miter'), **found)
        width = 2 * sum(sides) / 4
        if width < 0.3:
            continue   # The fill of the shape.
        if len(parts) > 2:
            lengths = sorted(max(max(u for u, _ in pairs) - min(u for u, _ in pairs), max(v for _, v in pairs) - min(v for _, v in pairs)) for pairs, _ in parts)
            return dict(width=round(width, 2), dash=round(lengths[len(lengths) // 2] / width, 1), cap='round' if 2 * sum(curved for _, curved in parts) > len(parts) else 'butt', join=None, **found)
        outer = max(parts, key=lambda part: max(u for u, _ in part[0]) - min(u for u, _ in part[0]))
        return dict(width=round(width, 2), dash=0, cap=None, join='round' if outer[1] else 'bevel' if len(set((round(u, 1), round(v, 1)) for u, v in outer[0])) > 4 else 'miter', **found)
    return None


def read(folder, found):
    """What is drawn: the color inside of a shape, 12 pt to the right of it and below it, and its line. A page without a shape has the color of its background."""
    pages = {}
    for case in found:
        key = os.path.join(folder, case['deck'] + '.pdf'), str(case['slide'])
        if key not in pages:
            pdf, page = key
            header, pixels = run('pdftoppm', '-f', page, '-l', page, '-scale-to-x', '1920', '-scale-to-y', '1080', pdf, text=False).split(b'\n255\n', 1)
            assert header.split()[1:] == [b'1920', b'1080'], header
            pages[key] = pixels, run('pdftocairo', '-svg', '-f', page, '-l', page, pdf, '-')
        pixels, svg = pages[key]
        color = lambda x, y: pixels[(at := 3 * (int(y * 2) * 1920 + int(x * 2))):at + 3].hex().upper()
        if 'box' not in case:
            case['fill'] = color(955, 535)
            continue
        x, y, w, h = case['box']
        case.update(fill=color(x + 0.75 * w, y + 0.75 * h), right=color(x + w + 12, y + 0.75 * h), below=color(x + 0.75 * w, y + h + 12), line=stroke(svg, case['box']))


def main():
    if sys.argv[1] == 'read':
        content = json.load(open(sys.argv[3], encoding='utf-8'))
        found = content.pop('cases')
        content['producer'] = sys.argv[4]
        read(sys.argv[2], found)
        save(sys.argv[3], content, found)
    else:
        cases()
        for deck, slides in SLIDES.items():
            write(sys.argv[2], os.path.join(sys.argv[3], deck + '.pptx'), slides)
        save(sys.argv[4], dict(license='CC0-1.0', author='PowerSharp team', producer=None), CASES)


def save(path, head, found):
    rows = ',\n'.join('    ' + json.dumps(case) for case in found)
    with open(path, 'w', encoding='utf-8', newline='\n') as target:
        target.write(json.dumps(head, indent=2)[:-2] + f',\n  "cases": [\n{rows}\n  ]\n}}\n')


if __name__ == '__main__':
    main()
