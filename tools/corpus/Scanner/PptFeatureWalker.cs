using System.Buffers.Binary;

namespace PowerSharp.CorpusTool;

/// <summary>
/// Walks every record of a PowerPoint document stream ([MS-PPT] 2.3.1, [MS-ODRAW] 2.2) and tags what the presentation has, as <c>ppt:&lt;feature&gt;</c> (FR-TST-044, TR-PPT-001): the PPT file
/// has no part names and elements that could say it. <c>ppt:placeholder:&lt;type&gt;</c> has the name of the value in [MS-PPT] 2.13.23 without its prefix, <c>ppt:picture:&lt;kind&gt;</c> the kind of a
/// stored picture, and <c>ppt:fill:&lt;kind&gt;</c> the kind of a fill.
/// </summary>
/// <param name="data">The stream.</param>
/// <param name="context">The scan.</param>
internal sealed class PptFeatureWalker(byte[] data, ScanContext context)
{
    private const int MaxDepth = 64;
    private const int RecordsPerLimit = 10;
    private const int HeaderSize = 8;
    private const int PropertySize = 6;
    private const ushort RecordTagData = 0x138B;
    private const ushort RecordUserEdit = 0x0FF5;
    private const ushort RecordGroup = 0xF003;
    private const ushort RecordStoredPicture = 0xF007;
    private const ushort RecordShape = 0xF00A;

    private const ushort PropertyGeometryText = 0x00C0;
    private const ushort PropertyVertices = 0x0145;
    private const ushort PropertyFillType = 0x0180;
    private const ushort PropertyShadow = 0x023F;
    private const ushort PropertyExtrusion = 0x02BF;
    private const ushort PropertyInk = 0x0700;
    private const ushort PropertyTable = 0x039F;
    private const ushort PropertyPackage = 0x03A9;
    private const ushort ComplexProperty = 0x8000;
    private const ushort PropertyNumber = 0x3FFF;

    // fUsefShadow with fShadow, and fUsef3D with f3D.
    private const uint ShadowIsOn = 0x0002_0002;
    private const uint ExtrusionIsOn = 0x0008_0008;

    private static readonly Dictionary<ushort, string> s_records = new()
    {
        [0x03F0] = "notes",
        [0x040E] = "round-trip-theme",
        [0x0411] = "custom-show",
        [0x07E6] = "sound",
        [0x0FAC] = "text-of-2000",
        [0x0FB1] = "text-of-2002",
        [0x0FB8] = "embedded-font",
        [0x0FC9] = "handout-master",
        [0x0FD7] = "hyperlink",
        [0x0FF1] = "animation-of-97",
        [0x0FF2] = "action",
        [0x1005] = "video",
        [0x1006] = "video",
        [0x1007] = "video",
        [0x100D] = "audio",
        [0x100E] = "audio",
        [0x100F] = "audio",
        [0x1010] = "audio",
        [0x1389] = "string-tag",
        [0x2B02] = "build-list",
        [0x2EE0] = "comment",
        [0xF017] = "callout-rule",
        [0xF012] = "connector-rule",
    };

    // The values of PlaceholderEnum from 1 on.
    private static readonly string[] s_placeholders =
    [
        "master-title", "master-body", "master-center-title", "master-subtitle", "master-notes-slide-image", "master-notes-body", "master-date", "master-slide-number", "master-footer", "master-header",
        "notes-slide-image", "notes-body", "title", "body", "center-title", "subtitle", "vertical-title", "vertical-body", "object", "graph", "table", "clip-art", "org-chart", "media", "vertical-object",
        "picture",
    ];

    private static readonly Dictionary<byte, string> s_pictures = new()
    {
        [2] = "emf",
        [3] = "wmf",
        [4] = "pict",
        [5] = "jpeg",
        [6] = "png",
        [7] = "dib",
        [0x11] = "tiff",
        [0x12] = "jpeg",
    };

    // MSOFILLTYPE from 1 on; 0 is a solid fill, which says nothing.
    private static readonly string[] s_fills = ["pattern", "texture", "picture", "gradient", "gradient", "gradient", "gradient", "gradient", "background"];

    private int _budget = context.Limits.MaxRecords * RecordsPerLimit;
    private int _edits;

    /// <summary>Tags the features of the stream.</summary>
    public void Run()
    {
        Walk(0, data.Length, 0, 0);
        if (_edits > 1)
        {
            Tag("incremental-save");
        }
    }

    private void Tag(string feature)
    {
        context.Tags.Add("ppt:" + feature);
    }

    private void Walk(int start, int end, int depth, int groups)
    {
        int position = start;
        while (position + HeaderSize <= end)
        {
            if (--_budget < 0)
            {
                throw new ScanLimitException("records");
            }

            ushort versionInstance = UInt16(position);
            ushort type = UInt16(position + 2);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));
            int body = position + HeaderSize;
            if (length > (uint)(end - body))
            {
                return;
            }

            int next = body + (int)length;
            int inner = groups + (type == RecordGroup ? 1 : 0);
            Visit(type, versionInstance >> 4, body, (int)length, inner);

            // The data of a tag has records too (___PPT9, ___PPT10); what is no record ends the walk of it.
            if (((versionInstance & 0xF) == 0xF || type == RecordTagData) && depth < MaxDepth)
            {
                Walk(body, next, depth + 1, inner);
            }

            position = next;
        }
    }

    private void Visit(ushort type, int instance, int body, int length, int groups)
    {
        if (s_records.TryGetValue(type, out string? feature))
        {
            Tag(feature);
            return;
        }

        switch (type)
        {
            // The behaviors of effects, from TimeAnimateBehaviorContainer to TimeCommandBehaviorContainer. Other time nodes are in files without an effect too.
            case >= 0xF12B and <= 0xF132:
                Tag("animation-of-2002");
                break;
            case RecordUserEdit:
                _edits++;
                break;
            case 0x0BC3 when length >= 8 && data[body + 4] is > 0 and byte placeholder && placeholder <= s_placeholders.Length:
                Tag("placeholder:" + s_placeholders[placeholder - 1]);
                break;

            // SlideShowSlideInfoAtom: effectType, and the flags fHidden and fManualAdvance.
            case 0x03F9 when length >= 16:
                if (data[body + 9] != 0 || data[body + 8] != 0)
                {
                    Tag("transition");
                }

                if ((data[body + 10] & 4) != 0)
                {
                    Tag("hidden-slide");
                }

                break;

            // SlideAtom: a slide of the layout SL_MasterTitle is a title master.
            case 0x03EF when length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(body)) == 2:
                Tag("title-master");
                break;
            case RecordStoredPicture when length > 0 && s_pictures.TryGetValue(data[body], out string? picture):
                Tag("picture:" + picture);
                break;
            case RecordGroup when groups > 1:
                Tag("group");
                break;
            case RecordShape when instance is >= 32 and <= 40:
                Tag("connector");
                break;
            case 0xF00B or 0xF121 or 0xF122:
                VisitProperties(instance, body, length);
                break;
            default:
                break;
        }
    }

    private void VisitProperties(int count, int body, int length)
    {
        for (int i = 0; i < count && (i + 1) * PropertySize <= length; i++)
        {
            ushort id = UInt16(body + (i * PropertySize));
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(body + (i * PropertySize) + 2));
            bool hasData = (id & ComplexProperty) == 0 || value > 0;
            switch (id & PropertyNumber)
            {
                case PropertyGeometryText when hasData:
                    Tag("word-art");
                    break;
                case PropertyVertices when hasData:
                    Tag("custom-geometry");
                    break;
                case PropertyFillType when value > 0 && value <= s_fills.Length:
                    Tag("fill:" + s_fills[value - 1]);
                    break;
                case PropertyShadow when (value & ShadowIsOn) == ShadowIsOn:
                    Tag("shadow");
                    break;
                case PropertyExtrusion when (value & ExtrusionIsOn) == ExtrusionIsOn:
                    Tag("extrusion");
                    break;
                case PropertyInk when hasData:
                    Tag("ink");
                    break;
                case PropertyTable when (value & 1) != 0:
                    Tag("table");
                    break;
                case PropertyPackage when hasData:
                    Tag("drawingml");
                    break;
                default:
                    break;
            }
        }
    }

    private ushort UInt16(int position)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position));
    }
}
