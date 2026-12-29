"""Writes decks with one chart on each slide from the XML of the charts, and reads what PowerPoint drew of them. Used by the scripts beside it; it needs Python 3 and nothing else, for reading Poppler too."""
import html, re, subprocess, zipfile

C = 'http://schemas.openxmlformats.org/drawingml/2006/chart'
CX = 'http://schemas.microsoft.com/office/drawing/2014/chartex'
R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
P = 'http://schemas.openxmlformats.org/package/2006/relationships'
EMU = 12700


def frame(name, box, extended):
    x, y, w, h = (round(v * EMU) for v in box)
    uri = CX if extended else C
    chart = f'<cx:chart xmlns:cx="{CX}" r:id="rId90"/>' if extended else f'<c:chart xmlns:c="{C}" r:id="rId90"/>'
    text = (f'<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="2" name="{html.escape(name)}"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="{x}" y="{y}"/>'
            f'<a:ext cx="{w}" cy="{h}"/></p:xfrm><a:graphic><a:graphicData uri="{uri}">{chart}</a:graphicData></a:graphic></p:graphicFrame>')
    if extended:
        text = ('<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice xmlns:cx1="http://schemas.microsoft.com/office/drawing/2015/9/8/chartex" Requires="cx1">'
                + text + '</mc:Choice><mc:Fallback/></mc:AlternateContent>')
    return text


def write(path, blank, slides, change=lambda name, content: content):
    """Writes a copy of the deck `blank`, which has one empty slide, with one slide for each (name, box in points, chart XML[, extra parts of the chart])."""
    source = zipfile.ZipFile(blank)
    parts = {name: source.read(name) for name in source.namelist()}
    slide = parts.pop('ppt/slides/slide1.xml').decode()
    rels = parts.pop('ppt/slides/_rels/slide1.xml.rels').decode()
    types, deck, deck_rels = (parts[n].decode() for n in ('[Content_Types].xml', 'ppt/presentation.xml', 'ppt/_rels/presentation.xml.rels'))
    for i, (name, box, chart, *extra) in enumerate(slides, 1):
        extended = '<cx:chartSpace' in chart
        part = f'chartEx{i}' if extended else f'chart{i}'
        kind = 'http://schemas.microsoft.com/office/2014/relationships/chartEx' if extended else R + '/chart'
        body = re.sub(r'</p:spTree>', lambda _: frame(name, box, extended) + '</p:spTree>', slide.replace('<p:spTree/>', '<p:spTree></p:spTree>'))
        parts[f'ppt/slides/slide{i}.xml'] = body.encode()
        own = rels.replace('</Relationships>', f'<Relationship Id="rId90" Type="{kind}" Target="../charts/{part}.xml"/></Relationships>')
        parts[f'ppt/slides/_rels/slide{i}.xml.rels'] = own.encode()
        parts[f'ppt/charts/{part}.xml'] = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n' + chart).encode()
        content = 'application/vnd.ms-office.chartex+xml' if extended else 'application/vnd.openxmlformats-officedocument.drawingml.chart+xml'
        added = f'<Override PartName="/ppt/charts/{part}.xml" ContentType="{content}"/>'
        links = ''
        for k, (target, kind, content, data) in enumerate(extra[0] if extra else (), 1):
            target = target.format(i=i)
            parts[f'ppt/charts/{target}'] = data
            added += f'<Override PartName="/ppt/charts/{target}" ContentType="{content}"/>'
            links += f'<Relationship Id="rId{k}" Type="{kind}" Target="{target}"/>'
        if links:
            parts[f'ppt/charts/_rels/{part}.xml.rels'] = f'<Relationships xmlns="{P}">{links}</Relationships>'.encode()
        if i > 1:
            added += f'<Override PartName="/ppt/slides/slide{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slide+xml"/>'
            deck = deck.replace('</p:sldIdLst>', f'<p:sldId id="{1000 + i}" r:id="rId{1000 + i}"/></p:sldIdLst>')
            deck_rels = deck_rels.replace('</Relationships>', f'<Relationship Id="rId{1000 + i}" Type="{R}/slide" Target="slides/slide{i}.xml"/></Relationships>')
        types = types.replace('</Types>', added + '</Types>')
    parts['[Content_Types].xml'], parts['ppt/presentation.xml'], parts['ppt/_rels/presentation.xml.rels'] = types.encode(), deck.encode(), deck_rels.encode()
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as target:
        for name, content in parts.items():
            info = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            target.writestr(info, change(name, content))


def run(*command, text=True):
    output = subprocess.run(command, capture_output=True, check=True).stdout
    return output.decode() if text else output


def words(pdf):
    """The words of each page: (left, top, right, bottom, text), in points."""
    pages = []
    for page in re.findall(r'(?s)<page [^>]*>(.*?)</page>', run('pdftotext', '-bbox', pdf, '-')):
        pages.append([(*map(float, w[:4]), html.unescape(w[4])) for w in re.findall(r'<word xMin="([^"]*)" yMin="([^"]*)" xMax="([^"]*)" yMax="([^"]*)">(.*?)</word>', page)])
    return pages
