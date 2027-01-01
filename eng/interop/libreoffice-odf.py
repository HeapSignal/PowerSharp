# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Drives a headless LibreOffice for the interoperability checks of OpenDocument (T23.22.03, T23.25.05, T23.21.02) and of encrypted PPTX and PPT files (T32.15.02).

  python3 libreoffice-odf.py open [--password P] FILE...            loads each file without repair and lists its pages; exit code 1 when one does not load
  python3 libreoffice-odf.py signatures FILE...                     lists the document signatures of each file as LibreOffice judges them; exit code 1 for an invalid one
  python3 libreoffice-odf.py batch [--odf-version N] JOBS LOG       loads each file of a list and stores it in the forms of the list, in one LibreOffice
  python3 libreoffice-odf.py save --as odp|fodp|otp|pptx|ppt [--password P] [--odf-version N] IN OUT   loads a file and stores it again, encrypted when there is a password
  python3 libreoffice-odf.py pictures FOLDER                       makes the picture decks of the corpus (T14.25.01), each as ODP and as PPTX

JOBS of `batch` is a JSON array: {"id", "source", "targets": [{"format", "path"}]}, where a format is one of `save` or pdf, which has the hidden slides too. LOG gets a JSON line for each
file when it is done, {"id", "outcome": "ok"|"failed", "slides", "error"}. A file that has a line is left out the next time, and so is the one at which LibreOffice ended: it gets the
outcome `crashed`.

The script starts soffice with a profile of its own in a temporary folder, into which it copies itself as a user script, and soffice runs that script in its own Python. So no Python of
LibreOffice has to be started, which macOS does not allow. Documents are loaded without macros and without links.
"""

import argparse
import json
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import zlib
from pathlib import Path

FILTERS = {'odp': 'impress8', 'fodp': 'OpenDocument Presentation Flat XML', 'otp': 'impress8_template',
           'pptx': 'Impress MS PowerPoint 2007 XML', 'ppt': 'MS PowerPoint 97', 'pps': 'MS PowerPoint 97 AutoPlay', 'pot': 'MS PowerPoint 97 Vorlage'}
JOB = 'POWERSHARP_LIBREOFFICE_JOB'
TIMEOUT = 1800
SETTINGS = ('<?xml version="1.0" encoding="UTF-8"?>\n<oor:items xmlns:oor="http://openoffice.org/2001/registry" xmlns:xs="http://www.w3.org/2001/XMLSchema">'
            '<item oor:path="/org.openoffice.Office.Common/Save/ODF"><prop oor:name="DefaultVersion" oor:op="fuse"><value>%d</value></prop></item></oor:items>\n')

lines = []


def print_line(text):
    lines.append(text)


def value(name, content):
    from com.sun.star.beans import PropertyValue
    item = PropertyValue()
    item.Name = name
    item.Value = content
    return item


def url(path):
    import uno
    return uno.systemPathToFileUrl(os.path.abspath(path))


class Office:
    """The LibreOffice that runs the script."""

    def __init__(self, context):
        self.context = context
        self.desktop = self.create('com.sun.star.frame.Desktop')

    def create(self, service, *arguments):
        manager = self.context.ServiceManager
        return manager.createInstanceWithArgumentsAndContext(service, arguments, self.context) if arguments else manager.createInstanceWithContext(service, self.context)

    def load(self, path, password=None):
        # MacroExecutionMode 0: never. RepairPackage false: a damaged package is an error, as it is a question in the user interface.
        properties = [value('Hidden', True), value('ReadOnly', True), value('MacroExecutionMode', 0), value('UpdateDocMode', 0), value('RepairPackage', False)]
        if password is not None:
            properties.append(value('Password', password))
        document = self.desktop.loadComponentFromURL(url(path), '_blank', 0, tuple(properties))
        if document is None:
            raise RuntimeError('LibreOffice did not load the file')
        if not document.supportsService('com.sun.star.presentation.PresentationDocument'):
            document.close(True)
            raise RuntimeError('LibreOffice did not take the file for a presentation')
        return document


def open_files(office, arguments):
    failures = 0
    for path in arguments.files:
        try:
            document = office.load(path, arguments.password)
            pages = document.DrawPages
            shapes = sum(pages.getByIndex(i).Count for i in range(pages.Count))
            print_line('ok      ' + os.path.basename(path) + ': ' + str(pages.Count) + ' slides, ' + str(shapes) + ' shapes, ' + str(document.MasterPages.Count) + ' master pages')
            document.close(True)
        except Exception as error:
            failures += 1
            print_line('FAILED  ' + os.path.basename(path) + ': ' + (getattr(error, 'Message', '') or str(error)))
    return failures


def signatures(office, arguments):
    import uno
    failures = 0
    for path in arguments.files:
        factory = office.create('com.sun.star.embed.StorageFactory')
        # As a plain archive: the storage of a document hides META-INF.
        form = uno.Any('[]com.sun.star.beans.PropertyValue', (value('StorageFormat', 'ZipFormat'),))
        storage = uno.invoke(factory, 'createInstanceWithArguments', ((url(path), 1, form),))
        reader = office.create('com.sun.star.security.DocumentDigitalSignatures', arguments.version, True)
        found = reader.verifyDocumentContentSignatures(storage, None)
        for item in found:
            failures += 0 if item.SignatureIsValid else 1
            print_line(('valid   ' if item.SignatureIsValid else 'INVALID ') + os.path.basename(path) + ': ' + (item.Signer.SubjectName if item.Signer else 'no certificate')
                  + ', ' + '-'.join(str(part) for part in (item.SignatureDate, item.SignatureTime))
                  + ', certificate status ' + str(item.CertificateStatus) + ', partial ' + str(getattr(item, 'PartialDocumentSignature', None)))
        if not found:
            failures += 1
            print_line('FAILED  ' + os.path.basename(path) + ': no signature')
    return failures


def save(office, arguments):
    document = office.load(arguments.source, None)
    properties = [value('FilterName', FILTERS[arguments.format]), value('Overwrite', True)]
    if arguments.password is not None:
        properties.append(value('Password', arguments.password))
    document.storeToURL(url(arguments.target), tuple(properties))
    document.close(True)
    return 0


def png(width, height):
    """Six columns of color over a light ground, as eng/windows/office/New-PictureDecks.ps1 draws them."""
    rows = bytearray()
    for y in range(height):
        rows.append(0)
        for x in range(width):
            column = x * 6 // width
            rows += bytes((40 + 35 * column, 120, 200 - 30 * column)) if y < height // 2 or (y // 20 + x // 20) % 2 else bytes((228, 234, 242))

    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))

    # 96 dots an inch: without them LibreOffice takes the resolution of the screen.
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 2, 0, 0, 0))
            + chunk(b'pHYs', struct.pack('>IIB', 3780, 3780, 1)) + chunk(b'IDAT', zlib.compress(bytes(rows), 9)) + chunk(b'IEND', b''))


SVG = ('<svg xmlns="http://www.w3.org/2000/svg" width="300" height="200" viewBox="0 0 300 200"><rect width="300" height="200" fill="#E4EAF2"/><circle cx="100" cy="100" r="70" fill="#3C78B8"/>'
       '<path d="M170 170 L230 40 L290 170 Z" fill="#D07828"/></svg>')


def write_links(path, files):
    """A flat document with a linked picture for each file."""
    frames = ''.join('<draw:frame draw:name="link %s" svg:x="%dcm" svg:y="1cm" svg:width="6cm" svg:height="4cm"><draw:image xlink:href="%s" xlink:type="simple" xlink:show="embed" xlink:actuate="onLoad"/></draw:frame>'
                     % (file.suffix[1:], 1 + i * 8, file.as_uri()) for i, file in enumerate(files))
    names = {'office': 'office:1.0', 'style': 'style:1.0', 'draw': 'drawing:1.0', 'svg': 'svg-compatible:1.0', 'fo': 'xsl-fo-compatible:1.0'}
    path.write_text('<?xml version="1.0" encoding="UTF-8"?>\n<office:document %s xmlns:xlink="http://www.w3.org/1999/xlink" office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.presentation">'
                    '<office:automatic-styles><style:page-layout style:name="p"><style:page-layout-properties fo:page-width="28cm" fo:page-height="15.75cm"/></style:page-layout></office:automatic-styles>'
                    '<office:master-styles><style:master-page style:name="Default" style:page-layout-name="p"/></office:master-styles>'
                    '<office:body><office:presentation><draw:page draw:name="links" draw:master-page-name="Default">%s</draw:page></office:presentation></office:body></office:document>'
                    % (' '.join('xmlns:%s="urn:oasis:names:tc:opendocument:xmlns:%s"' % item for item in names.items()), frames), 'utf-8')
    return str(path)


def pictures(office, arguments):
    """Crops, links, kinds and places of pictures as LibreOffice itself writes them. The sources of the links are in a folder without the name of an account, which is deleted at the end."""
    from com.sun.star.awt import Point, Size
    from com.sun.star.drawing.BitmapMode import REPEAT, STRETCH
    from com.sun.star.drawing.FillStyle import BITMAP
    from com.sun.star.drawing.LineStyle import NONE
    from com.sun.star.style.NumberingType import BITMAP as BITMAP_BULLET
    from com.sun.star.text import GraphicCrop

    target = Path(arguments.folder).resolve()
    target.mkdir(parents=True, exist_ok=True)
    sources = Path(os.environ.get('PUBLIC') or '/tmp') / 'powersharp-pictures'
    sources.mkdir(exist_ok=True)
    provider = office.create('com.sun.star.graphic.GraphicProvider')
    try:
        raster, photo, vector = sources / 'picture.png', sources / 'picture.jpg', sources / 'picture.svg'
        raster.write_bytes(png(600, 400))
        vector.write_text(SVG, 'utf-8')

        def graphic(path):
            return provider.queryGraphic((value('URL', url(path)),))

        provider.storeGraphic(graphic(raster), (value('URL', url(photo)), value('MimeType', 'image/jpeg')))

        def deck(slides):
            document = office.desktop.loadComponentFromURL('private:factory/simpress', '_blank', 0, (value('Hidden', True),))
            while document.DrawPages.Count < slides:
                document.DrawPages.insertNewByIndex(document.DrawPages.Count)
            for i in range(slides):
                slide = document.DrawPages.getByIndex(i)
                slide.Layout = 20  # blank
                slide.Width, slide.Height = 28000, 15750
            return document

        def add(document, slide, name, x, y, kind='com.sun.star.drawing.GraphicObjectShape', width=6000, height=4000):
            shape = document.createInstance(kind)
            shape.Position, shape.Size = Point(x, y), Size(width, height)
            document.DrawPages.getByIndex(slide).add(shape)
            shape.Name = name
            return shape

        def store(document, name):
            for form in ('odp', 'pptx'):
                # A link is relative to the file, so the file is written beside the sources and then moved.
                file = sources / (name + '.' + form)
                document.storeToURL(url(file), (value('FilterName', FILTERS[form]), value('Overwrite', True)))
                shutil.move(file, target / file.name)
            print_line('ok      ' + name + ': ' + str(document.DrawPages.Count) + ' slides')
            document.close(True)

        # Crops are in hundredths of a millimeter of the picture at its own size.
        document = deck(2)
        size = graphic(raster).Size100thMM
        if size.Width == 0:
            size = Size(15875, 10583)
        for i, (left, top, right, bottom) in enumerate(((0, 0, 0, 0), (20, 0, 0, 0), (10, 15, 20, 25), (-10, -15, -10, -15), (-20, 15, 10, -10), (0, 0, 60, 0))):
            shape = add(document, 0, 'crop %d %d %d %d' % (left, top, right, bottom), 1000 + i % 3 * 8500, 1000 + i // 3 * 7000)
            shape.Graphic = graphic(raster)
            crop = GraphicCrop()
            crop.Left, crop.Right, crop.Top, crop.Bottom = size.Width * left // 100, size.Width * right // 100, size.Height * top // 100, size.Height * bottom // 100
            shape.GraphicCrop = crop
        shape = add(document, 1, 'turned', 2000, 2000)
        shape.Graphic = graphic(photo)
        shape.RotateAngle = 3000
        shape = add(document, 1, 'mirrored', 11000, 2000)
        shape.Graphic = graphic(photo)
        shape.IsMirrored = True
        shape = add(document, 1, 'half clear and gray', 20000, 2000)
        shape.Graphic = graphic(photo)
        shape.Transparency = 50
        from com.sun.star.drawing.ColorMode import GREYS
        shape.GraphicColorMode = GREYS
        store(document, 'libreoffice-picture-crops')

        # A picture that gets an address through the interface of LibreOffice is copied, so the links come from a document that has them. They are not loaded: in the PPTX file the pictures have
        # an empty r:embed.
        document = office.load(write_links(sources / 'links.fodp', (raster, photo, vector)))
        store(document, 'libreoffice-linked-pictures')

        document = deck(3)
        add(document, 0, 'svg', 1000, 1000).Graphic = graphic(vector)
        add(document, 0, 'jpeg', 9500, 1000).Graphic = graphic(photo)
        add(document, 0, 'png', 18000, 1000).Graphic = graphic(raster)
        add(document, 0, 'the same png again', 1000, 8000).Graphic = graphic(raster)
        for i, (name, mode) in enumerate((('stretched fill', STRETCH), ('tiled fill', REPEAT))):
            shape = add(document, 0, name, 9500 + i * 8500, 8000, 'com.sun.star.drawing.RectangleShape')
            shape.FillStyle, shape.LineStyle = BITMAP, NONE
            shape.FillBitmap = graphic(raster)
            shape.FillBitmapMode = mode
        # The same picture on another slide, as its background and as a bullet.
        add(document, 1, 'the same png on another slide', 1000, 1000).Graphic = graphic(raster)
        background = document.createInstance('com.sun.star.drawing.Background')
        background.FillStyle, background.FillBitmap, background.FillBitmapMode = BITMAP, graphic(photo), STRETCH
        document.DrawPages.getByIndex(1).Background = background
        text = add(document, 1, 'picture bullet', 9500, 1000, 'com.sun.star.drawing.TextShape', 12000, 2000)
        text.String = 'Picture bullet'
        cursor = text.createTextCursor()
        rules = cursor.NumberingRules
        rules.replaceByIndex(0, uno_any((value('NumberingType', BITMAP_BULLET), value('GraphicBitmap', graphic(raster)), value('GraphicSize', Size(500, 500)), value('LeftMargin', 800), value('FirstLineOffset', -800))))
        cursor.NumberingRules = rules
        cursor.NumberingIsNumber = True
        cursor.NumberingLevel = 0
        # A picture in the place for an object of a layout, and an empty one.
        slide = document.DrawPages.getByIndex(2)
        slide.Layout = 3  # title, two contents
        place = slide.getByIndex(1)
        filled = document.createInstance('com.sun.star.presentation.GraphicObjectShape')
        filled.Position, filled.Size = place.Position, Size(6000, 4000)
        slide.remove(place)
        slide.add(filled)
        filled.Graphic = graphic(photo)
        filled.Name = 'picture of the layout'
        store(document, 'libreoffice-picture-kinds')
    finally:
        shutil.rmtree(sources, ignore_errors=True)
    return 0


def uno_any(properties):
    import uno
    return uno.Any('[]com.sun.star.beans.PropertyValue', properties)


def read_log(path):
    if not os.path.exists(path):
        return []
    with open(path, encoding='utf-8') as lines_of_log:
        return [json.loads(line) for line in lines_of_log if line.strip()]


def append_log(path, entry):
    with open(path, 'a', encoding='utf-8') as log:
        log.write(json.dumps(entry) + '\n')


def batch(office, arguments):
    import uno
    with open(arguments.jobs, encoding='utf-8-sig') as file:
        jobs = json.load(file)
    started = arguments.log + '.started'
    done = {entry['id'] for entry in read_log(arguments.log)}
    failures = 0
    for job in jobs:
        if job['id'] in done:
            continue
        Path(started).write_text(job['id'], 'utf-8')
        entry = {'id': job['id'], 'outcome': 'ok'}
        try:
            document = office.load(job['source'])
            try:
                entry['slides'] = document.DrawPages.Count
                for target in job['targets']:
                    os.makedirs(os.path.dirname(os.path.abspath(target['path'])), exist_ok=True)
                    properties = [value('FilterName', 'impress_pdf_Export' if target['format'] == 'pdf' else FILTERS[target['format']]), value('Overwrite', True)]
                    if target['format'] == 'pdf':
                        properties.append(value('FilterData', uno.Any('[]com.sun.star.beans.PropertyValue', (value('ExportHiddenSlides', True),))))
                    document.storeToURL(url(target['path']), tuple(properties))
            finally:
                document.close(True)
        except Exception as error:
            failures += 1
            entry['outcome'] = 'failed'
            entry['error'] = getattr(error, 'Message', '') or str(error)
        append_log(arguments.log, entry)
        os.remove(started)
    print_line(str(len(jobs)) + ' files, ' + str(failures) + ' failed in this run')
    return failures


def parse(arguments):
    parser = argparse.ArgumentParser(prog='libreoffice-odf.py')
    parser.add_argument('--soffice', default=os.environ.get('SOFFICE', 'soffice'))
    commands = parser.add_subparsers(required=True)
    opening = commands.add_parser('open')
    opening.add_argument('--password')
    opening.add_argument('files', nargs='+')
    opening.set_defaults(run=open_files)
    checking = commands.add_parser('signatures')
    checking.add_argument('--version', default='1.3')
    checking.add_argument('files', nargs='+')
    checking.set_defaults(run=signatures)
    many = commands.add_parser('batch')
    many.add_argument('--odf-version', type=int, help='as for save')
    many.add_argument('jobs')
    many.add_argument('log')
    many.set_defaults(run=batch)
    storing = commands.add_parser('save')
    storing.add_argument('--as', dest='format', choices=sorted(FILTERS), required=True)
    storing.add_argument('--password')
    storing.add_argument('--odf-version', type=int, help='the value of ODFDefaultVersion in the options of LibreOffice, such as 2 for ODF 1.0/1.1 and 4 for ODF 1.2')
    storing.add_argument('source')
    storing.add_argument('target')
    storing.set_defaults(run=save)
    making = commands.add_parser('pictures')
    making.add_argument('folder')
    making.set_defaults(run=pictures)
    return parser.parse_args(arguments)


def powersharp(*_):
    """Runs the job in LibreOffice and ends LibreOffice."""
    folder = Path(os.environ[JOB])
    context = XSCRIPTCONTEXT.getComponentContext()  # noqa: F821, LibreOffice defines it for a user script.
    failures = 1
    try:
        job = json.loads((folder / 'job.json').read_text('utf-8'))
        os.chdir(job['folder'])
        arguments = parse(job['arguments'])
        failures = arguments.run(Office(context), arguments)
    except (Exception, SystemExit) as error:
        print_line('FAILED  ' + (getattr(error, 'Message', '') or repr(error)))
    (folder / 'result.json').write_text(json.dumps({'lines': lines, 'failures': failures}), 'utf-8')
    context.ServiceManager.createInstanceWithContext('com.sun.star.frame.Desktop', context).terminate()


g_exportedScripts = (powersharp,)


def main():
    arguments = parse(sys.argv[1:])
    if arguments.run is batch and os.path.exists(arguments.log + '.started'):
        append_log(arguments.log, {'id': Path(arguments.log + '.started').read_text('utf-8'), 'outcome': 'crashed'})
        os.remove(arguments.log + '.started')
    folder = Path(tempfile.mkdtemp(prefix='powersharp-lo-'))
    try:
        scripts = folder / 'profile' / 'user' / 'Scripts' / 'python'
        scripts.mkdir(parents=True)
        shutil.copy(__file__, scripts / 'powersharp_odf.py')
        if getattr(arguments, 'odf_version', None) is not None:
            (folder / 'profile' / 'user' / 'registrymodifications.xcu').write_text(SETTINGS % arguments.odf_version, 'utf-8')
        # Certificates come from a store of its own as well, and not from the one of a browser on the machine.
        certificates = folder / 'certificates'
        certificates.mkdir()
        (folder / 'job.json').write_text(json.dumps({'folder': os.getcwd(), 'arguments': sys.argv[1:]}), 'utf-8')
        subprocess.run(
            [arguments.soffice, '-env:UserInstallation=' + (folder / 'profile').as_uri(), '--headless', '--norestore', '--nologo', '--nodefault',
             'vnd.sun.star.script:powersharp_odf.py$powersharp?language=Python&location=user'],
            env={'MOZILLA_CERTIFICATE_FOLDER': 'sql:' + str(certificates), **os.environ, JOB: str(folder)}, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=TIMEOUT, check=False)
        result = folder / 'result.json'
        if not result.exists():
            print('FAILED: LibreOffice did not run the script. On Debian and Ubuntu it needs the package libreoffice-script-provider-python.')
            return 2
        answer = json.loads(result.read_text('utf-8'))
        print('\n'.join(answer['lines']))
        return 1 if answer['failures'] else 0
    finally:
        shutil.rmtree(folder, ignore_errors=True)


if __name__ == '__main__':
    sys.exit(main())
