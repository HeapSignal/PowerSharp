// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.DocsSite.Slides;

/// <summary>A story that one can find in the house: its place in pixels of the slide, the first and the last slide on which it is to be seen there, and what it says when it is found.</summary>
internal sealed record HouseStory(string Name, double X, double Y, double Width, double Height, int From, int To, string Text);

/// <summary>
/// A house, one day, 48 slides: a flip book with one slide for every half hour. Nothing is stored but the drawings below and the hours at which things happen;
/// each slide is the same drawing at another time. Hours go on after midnight, so 25.5 is half past one in the night. Places are points of a slide of 1280 by 720.
/// </summary>
internal static class HouseSlides
{
    public const string Picture = "An apartment house, cut open, over one day from six in the morning: the sun and the moon go over it, and in every window somebody has a story, from burnt toast to a party and a rocket made of a cardboard box.";

    private const int Count = 48;

    // Colors that many things have.
    private const string Wood = "8A5A3C";
    private const string White = "FFF8EA";
    private const string Dark = "2B2233";
    private const string Gold = "FFC845";
    private const string Coral = "FF6B4A";
    private const string Green = "1D5B50";
    private const string Metal = "8FA0AA";
    private const string Teal = "4BB09C";
    private const string Purple = "7A4E9A";
    private const string Blue = "4C66B0";
    private const string Pink = "FFB5A3";
    private const string Pale = "F2C6A0";
    private const string Tan = "CF9560";

    public static IReadOnlyList<string> Times { get; } = [.. Enumerable.Range(0, Count).Select(static i => $"{(6 + (i / 2)) % 24:00}:{i % 2 * 30:00}")];

    /// <summary>Twelve stories to look for. Two of them are never at the same place at the same time.</summary>
    public static IReadOnlyList<HouseStory> Stories { get; } =
    [
        InWindow("Toast", 0, 1, "07:30", "08:30", "The toast is done. It was done ten minutes ago."),
        InWindow("Portrait", 2, 0, "09:30", "12:00", "The cat sits for a portrait. It asked for more whiskers."),
        InWindow("Cushion", 3, 2, "11:00", "13:30", "The cushion started it."),
        InWindow("Night shift", 1, 0, "15:00", "17:00", "She works at night, sleeps by day, and lives next to a tuba."),
        InWindow("Box", 3, 1, "16:30", "19:30", "There was something in the box. Nobody remembers what."),
        InWindow("Tuba", 0, 0, "20:00", "21:00", "He practices three times a day. He knows one song."),
        InWindow("Chess", 2, 2, "21:30", "22:00", "The game took twelve hours. The cat needed one second."),
        new("Plant", 1000, 56, 100, 170, SlideAt("23:30"), SlideAt("02:30"), "She only watered it four times. Now it wants to see the moon."),
        InWindow("Guest", 1, 1, "00:30", "01:30", "One guest came through the wall. He dances best."),
        InWindow("Writer", 2, 1, "02:00", "05:00", "Chapter one is almost finished. The coffee is finished."),
        new("Rocket", 1104, 36, 150, 316, SlideAt("02:30"), SlideAt("03:30"), "His bed is empty, and the box is gone. Back before breakfast!"),
        InWindow("Baker", 0, 2, "03:30", "05:30", "Somebody gets up at three, so that somebody can burn the toast at seven."),
    ];

    public static Presentation Build()
    {
        Presentation deck = SlideGallery.NewDeck();
        deck.SetSlideSize(new DeckSize(Points(1280), Points(720)));
        SlideLayout blank = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Blank);
        for (int i = 0; i < Count; i++)
        {
            Slide slide = deck.Slides.Add(blank);
            Draw(slide, 6 + (i / 2.0), Times[i]);
            SlideTransition transition = slide.GetOrCreateTransition();
            transition.AdvanceAfter = TimeSpan.FromMilliseconds(i == 0 ? 1500 : 320);
        }

        return deck;
    }

    private static void Draw(Slide slide, double hour, string time)
    {
        var sky = Sky.At(hour);
        slide.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(90), new GradientStop(Ratio.Zero, ColorSpec.FromHex(sky.Top)), new GradientStop(Ratio.FromPercent(88), ColorSpec.FromHex(sky.Low))));
        var stage = new Stage(hour, [], Depth.Behind);
        Heaven(slide, stage, sky);
        stage.Fill(Layer.Prop, "EE7A5F", "M210 176H1070V626H210ZM606 160V108L640 76L674 108V160Z");
        foreach (Room room in s_rooms)
        {
            Stage inside = stage.In(Depth.Room).At(room.X, room.Y);
            inside.Fill(Layer.Wall, room.Wall, Window);
            inside.Line(Layer.Floor, White, 5, Window);
            inside.Fill(Layer.Floor, Dark, "M2 98H185V116H2Z", alpha: 0.22);
            room.Draw(inside);
        }

        House(stage, sky);
        Street(stage.In(Depth.Street));
        Wanderers(stage);
        stage.Print(slide);

        VectorShape clock = slide.Shapes.Shapes.AddTextBox(Box(30, 24, 200, 64), time);
        clock.Name = "Time";
        RunProperties digits = clock.TextBody!.Paragraphs[0].Runs.First().Properties;
        digits.Size = Points(44);
        digits.Bold = true;
        digits.Fill = Solid(sky.Shade > 0.17 ? White : "123B36");
    }

    private static HouseStory InWindow(string name, int column, int floor, string from, string to, string text)
    {
        return new(name, WindowX(column), WindowY(floor), 187, 118, SlideAt(from), SlideAt(to), text);
    }

    private static int SlideAt(string time)
    {
        return Times.ToList().IndexOf(time);
    }

    private static double WindowX(int column)
    {
        return 224 + (215 * column);
    }

    private static double WindowY(int floor)
    {
        return 192 + (150 * floor);
    }

    // ---- The sky ----

    /// <summary>The colors of the sky, and the shade that lies on everything below it.</summary>
    private sealed record Sky(double Hour, string Top, string Low, string Tone, double Shade)
    {
        private static readonly Sky[] s_day =
        [
            new(6, "3D4C94", Pink, "3A2F72", 0.42), new(7, "6FA3CF", "FFD9A8", "E27B62", 0.18), new(8.5, "5CC0C4", "E3F5DF", "E27B62", 0),
            new(12, "3FB2BE", "D2F1E6", "FF9A55", 0), new(16.5, "57B9BE", "F8EBC4", "FF9A55", 0), new(17.5, "5FA3C6", "FFD79A", "FF8A4A", 0.06), new(18.5, "8278C4", "FFA868", "F0653F", 0.14),
            new(19.5, "5A4E9C", "FF8560", "8A2E62", 0.3), new(20.5, "2C2C6E", "C4608A", "2A1C5E", 0.48), new(22, "121A48", "3D3A80", "101744", 0.6),
            new(26, "0B1138", "26336F", "0E1540", 0.64), new(28.5, "18235A", "5B4C8C", "141A4C", 0.6), new(29.5, "2E3C80", "D98A90", "2B2766", 0.48),
        ];

        public static Sky At(double hour)
        {
            Sky to = s_day.First(sky => sky.Hour >= hour);
            Sky from = s_day.Last(sky => sky.Hour <= hour);
            double part = to == from ? 0 : (hour - from.Hour) / (to.Hour - from.Hour);
            return new(hour, Mix(from.Top, to.Top, part), Mix(from.Low, to.Low, part), Mix(from.Tone, to.Tone, part), from.Shade + ((to.Shade - from.Shade) * part));
        }
    }

    private static void Heaven(Slide slide, Stage s, Sky sky)
    {
        double night = Math.Clamp((sky.Shade - 0.3) / 0.3, 0, 1);
        if (night > 0)
        {
            s.Line(Layer.Back, White, 3, "M60 130h.1M126 210h.1M182 96h.1M262 52h.1M354 28h.1M448 70h.1M548 34h.1M722 24h.1M802 66h.1M880 26h.1M1200 180h.1M1112 330h.1M1094 78h.1M1162 40h.1M1228 122h.1M1142 226h.1M1246 262h.1M34 300h.1M164 322h.1", night * 0.9);
        }

        // The sun has the arc from six to eight in the evening, the moon the one of the night.
        if (Arc(s.Hour, 5.5, 20) is { } sun)
        {
            Glow(slide, sun.X, sun.Y, 150, Mix(Gold, "FFFFFF", 0.3), 0.75);
            s.Fill(Layer.Back, Mix("FFF0B8", "FF8A5C", Math.Abs(s.Hour - 12.5) / 8), Disc(sun.X, sun.Y, 34));
        }

        if (Arc(s.Hour, 19, 30.5) is { } moon)
        {
            Glow(slide, moon.X, moon.Y, 130, "BFD0FF", 0.55 * night);
            s.Fill(Layer.Pants, White, Disc(moon.X, moon.Y, 30));
            s.Fill(Layer.Shirt, "E8D6B4", Disc(moon.X - 9, moon.Y - 8, 7) + Disc(moon.X + 11, moon.Y + 3, 5) + Disc(moon.X - 4, moon.Y + 14, 4));
        }

        double wind = (s.Hour - 6) * 22;
        if (night < 1)
        {
            foreach ((double x, double y, double size) in ((double, double, double)[])[(-90 + wind, 150, 1), (690 + wind, 84, 0.8), (1040 + (wind * 0.6), 300, 1.1)])
            {
                s.At(x, y, size).Fill(Layer.Skin, Mix("FFFFFF", sky.Low, 0.25), "M0 0C-24 0 -24 -30 4 -28C10 -54 54 -54 60 -28C74 -40 98 -30 92 -14C108 -12 106 0 96 0Z", alpha: 0.78 * (1 - night));
            }
        }

        s.Fill(Layer.Hair, Mix(sky.Low, "2E6E74", 0.32 + (night * 0.25)), "M0 640V430H46V390H92V452H128V340L150 318L172 340V470H240V640ZM1050 640V420H1088V372H1140V450H1176V350H1218V404H1280V640Z");
        if (night > 0)
        {
            s.Fill(Layer.Face, Gold, "M56 402h8v10h-8zM74 424h8v10h-8zM140 352h8v10h-8zM1098 390h8v10h-8zM1120 412h8v10h-8zM1186 366h8v10h-8zM1240 486h8v10h-8z", alpha: night * 0.85);
        }

        string leaves = Mix("2F8F6B", "12304A", sky.Shade * 1.3);
        s.Fill(Layer.Front, Mix(Wood, "1A1C3C", sky.Shade * 1.2), "M85 626V574L60 542L68 536L85 556V500H99V626ZM1183 626V500H1197V552L1216 530L1224 536L1197 572V626Z");
        s.Line(Layer.Front, leaves, 74, "M92 486h.1M58 516h.1M128 514h.1M1190 482h.1M1156 512h.1M1226 510h.1");
        s.Line(Layer.Prop, Mix("55B884", "1C4256", sky.Shade * 1.3), 26, "M80 470h.1M110 490h.1M52 504h.1M1178 466h.1M1206 488h.1M1150 502h.1");
    }

    private static (double X, double Y)? Arc(double hour, double rise, double set)
    {
        double angle = Math.PI * (hour - rise) / (set - rise);
        return angle is <= 0 or >= Math.PI ? null : (640 - (570 * Math.Sign(Math.Cos(angle)) * Math.Pow(Math.Abs(Math.Cos(angle)), 0.7)), 625 - (570 * Math.Pow(Math.Sin(angle), 0.7)));
    }

    // ---- The house ----

    private const string Window = "M0 0H187V118H0Z";

    private sealed record Room(int Column, int Floor, string Wall, (double From, double To)[] Lamp, Action<Stage> Draw)
    {
        public double X => WindowX(Column);

        public double Y => WindowY(Floor);

        public string Outline => $"M{X} {Y}h187v118h-187z";

        public bool IsLit(double hour)
        {
            return Lamp.Any(lamp => hour >= lamp.From && hour < lamp.To);
        }
    }

    private static readonly Room[] s_rooms =
    [
        new(0, 0, "2F8A8E", [(18.5, 22)], Tubist),
        new(1, 0, "93A4DC", [(6.5, 7.5), (18.5, 20)], Nurse),
        new(2, 0, "D3E9D3", [(18.5, 21.5)], Painter),
        new(3, 0, "FFC2AE", [(6.5, 7), (18.5, 23)], Gardener),
        new(0, 1, "F7D272", [(6.5, 7.5), (18, 22.5), (26.5, 27.5)], Cook),
        new(1, 1, "C9A3DA", [(18.5, 27)], Party),
        new(2, 1, "E3B070", [(6, 8), (17, 30)], Writer),
        new(3, 1, "93A4DC", [(7, 7.5), (18.5, 20.5)], Child),
        new(0, 2, "FFC2AE", [(6, 8), (17.5, 18.5), (27.5, 30)], Bakery),
        new(2, 2, "A6505A", [(17.5, 23)], ChessPlayers),
        new(3, 2, "D3E9D3", [(6.5, 7.5), (18.5, 23)], Dog),
    ];

    private static void House(Stage stage, Sky sky)
    {
        const string Outline = "M196 178L238 108H286V56H330V108H604L640 74L676 108H1042L1084 178H1070V626H1280V720H0V626H210V178Z";
        Stage s = stage.In(Depth.House);
        s.Fill(Layer.Pants, Coral, "M210 176H1070V186H210ZM286 108V62H330V108ZM428 520h14v6h-14zM446 530h14v6h-14zM430 580h14v6h-14zM604 560h14v6h-14zM620 550h14v6h-14zM612 596h14v6h-14zM214 330h8v6h-8zM1060 480h8v6h-8z");
        s.Fill(Layer.Pants, Green, "M196 178L238 108H606V160H674V108H1042L1084 178ZM497 626V536Q532 502 567 536V626Z");
        s.Line(Layer.Shirt, Dark, 3, "M250 130H598M682 130H1030M236 154H598M682 154H1044");
        s.Fill(Layer.Shirt, Teal, "M505 560h24v26h-24zM535 560h24v26h-24zM505 594h24v24h-24zM535 594h24v24h-24z");
        s.Fill(Layer.Hair, Green, "M594 114L640 70L686 114H674L640 82L606 114Z");
        s.Fill(Layer.Hair, White, "M280 56h56v8h-56zM486 626V532Q532 486 578 532V626H567V536Q532 502 497 536V626ZM478 622h108v6h-108zM210 310H1070V318H210ZM210 460H1070V468H210ZM216 610H419V618H216ZM646 610H1064V618H646Z");
        s.Fill(Layer.Face, White, Disc(640, 121, 17));
        s.Fill(Layer.Face, Dark, Disc(640, 121, 14));
        s.Line(Layer.Face, Dark, 3, "M985 108V56M968 62H1002M974 72H996");
        s.Fill(Layer.Front, Gold, Disc(556, 588, 3) + "M440 548h36v20h-36zM592 526h10v16h-10z");

        // The awning of the bakery.
        s.Fill(Layer.Front, White, "M218 478H417L425 504H210Z");
        s.Fill(Layer.Prop, Green, string.Concat(Enumerable.Range(0, 4).Select(static i => $"M{218 + (i * 50)} 478h25l{(i * 2) - 3} 26q-13 12 -27 0z")));

        s.Fill(Layer.Back, "E8D9C4", "M0 626H1280V696H0Z");
        s.Fill(Layer.Back, "6B7480", "M0 696H1280V720H0Z");
        s.Fill(Layer.Shirt, Metal, "M40 707h90v4h-90zM290 707h90v4h-90zM540 707h90v4h-90zM790 707h90v4h-90zM1040 707h90v4h-90z");
        s.Line(Layer.Shirt, Dark, 7, "M176 676V478Q176 462 192 462H206M168 676H184");

        // The shade of the hour lies on the house and on the street; the windows with a lamp are holes in it.
        Room[] lit = [.. s_rooms.Where(room => room.IsLit(s.Hour))];
        string holes = string.Concat(lit.Select(static room => room.Outline));
        Stage light = stage.In(Depth.Light);
        if (sky.Shade > 0)
        {
            light.Fill(Layer.Back, sky.Tone, Outline + holes, alpha: sky.Shade, whole: true);
        }

        if (sky.Shade > 0.1 && holes.Length > 0)
        {
            light.Line(Layer.Pants, "FFD08A", 20, holes, sky.Shade * 0.36);
        }

        if (sky.Shade > 0.25)
        {
            light.Fill(Layer.Skin, "FFD98A", "M196 466L116 690H296L216 466Z", alpha: 0.24);
            light.Fill(Layer.Hair, "FFF0B0", "M194 460h24l-4 10h-16zM592 526h10v16h-10z");
        }
    }

    // ---- The stories, one in every window ----

    // He plays the tuba, morning, afternoon and evening. He sleeps well.
    private static void Tubist(Stage s)
    {
        bool plays = s.During(10, 12.5) || s.During(15, 17.5) || s.During(20, 21.5);
        s.Fill(Layer.Back, White, "M22 58h28v20h-28zM112 18h34v28h-34z");
        s.Fill(Layer.Back, Coral, "M116 22h26v20h-26z");
        s.Line(Layer.Back, Dark, 3, "M36 78V108M26 112L36 102L46 112");
        bool sleeps = s.During(6, 8) || s.Hour >= 22;
        Bed(s.At(98, 112), Gold, sleeps ? Players.Tubist : null);
        if (plays)
        {
            double sway = s.Beat * 2;
            s.Fill(Layer.Back, Wood, "M60 80h26v6h-26zM62 86h4v26h-4zM80 86h4v26h-4z");
            Person(s.At(73 + sway, 110), Players.Tubist, -30, 40, seat: -1);
            Tuba(s.At(70 + sway, 112 - Math.Abs(sway)), Layer.Front);
            return;
        }

        Tuba(s.At(80, 122), Layer.Back);
        if (!sleeps && !s.During(13, 14.5) && !s.During(18, 19))
        {
            // The smoke of the toast comes up from the kitchen.
            bool smoke = s.During(8, 9.5);
            Person(s.At(smoke ? 50 : 62 + (s.Beat * 5), 112), Players.Tubist, smoke ? 150 + (s.Beat * 15) : 20, smoke ? 150 - (s.Beat * 15) : 60, gaze: -2);
        }
    }

    private static void Tuba(Stage s, Layer layer)
    {
        s.Line(layer, Gold, 7, "M-16 -54C-34 -54 -34 -16 -16 -16C2 -16 2 -54 -16 -54ZM-4 -34Q8 -44 -1 -60");
        s.Fill(layer, Gold, "M-22 -52C-24 -70 -30 -80 -38 -92H6C-2 -80 -8 -70 -10 -52Z");
        s.Fill(layer, Wood, "M-38 -92Q-16 -104 6 -92Q-16 -82 -38 -92Z");
    }

    // She works at night and wants to sleep by day, next door to the tuba.
    private static void Nurse(Stage s)
    {
        Look nurse = Players.Nurse;
        bool loud = s.During(10, 12.5) || s.During(15, 17.5);
        s.Fill(Layer.Back, White, "M30 22h22v30h-22z");
        s.Fill(Layer.Back, Coral, "M38 27h6v8h8v6h-8v8h-6v-8h-8v-6h8z");
        s.Fill(Layer.Back, Blue, "M152 0h35v98h-35zM80 0h20l-6 50h-14z");
        bool sleeps = s.During(8, 10) || s.During(12.5, 15) || s.During(17.5, 18.5);
        Bed(s.At(92, 112), White, sleeps ? nurse : null);
        if (sleeps)
        {
            s.Fill(Layer.Prop, Coral, "M144 66h14v9h-14z");
        }
        else if (loud)
        {
            // First she holds her ears, then she takes the broom.
            bool broom = s.Hour % 1 != 0;
            if (broom)
            {
                Person(s.At(56, 112), nurse, 105, 60, gaze: -3);
                s.Line(Layer.Front, Dark, 3, "M42 62L2 44");
                s.Line(Layer.Front, Gold, 3, "M5 30l8 -8M10 42l11 -3M4 58l8 6");
                s.Line(Layer.Front, Gold, 9, "M66 70l-22 -8");
            }
            else
            {
                Person(s.At(104, 106), nurse, 152, 152, seat: -1);
            }
        }
        else if (s.During(7, 8) || s.During(18.5, 20))
        {
            bool work = s.Hour is 7 or >= 19;
            Person(s.At(s.Hour < 8 ? 44 : 62, 112), work ? nurse with { Shirt = White } : nurse, s.Hour == 7.5 ? 165 : 15, s.Hour == 7.5 ? 165 : 70);
        }
    }

    // A cat sits for her as long as a cat sits.
    private static void Painter(Stage s)
    {
        s.Fill(Layer.Back, Tan, "M8 98V76h22v22zM12 76l2 -14h3v14zM20 76l4 -18h3l-3 18z");
        s.Line(Layer.Back, Dark, 3, "M64 20L44 112M64 20L88 112M46 88H86");
        s.Fill(Layer.Back, White, "M34 26h62v54h-62z");
        double cat = s.Along((9, 0), (12.5, 1));
        if (s.During(9.5, 17.5))
        {
            s.Fill(Layer.Pants, Mix(White, Pink, cat), "M38 30h54v46h-54z");
            string part = cat < 0.35 ? "M52 74C50 60 58 54 66 54C74 54 80 62 78 74Z" : "M52 74C50 60 58 54 66 54C74 54 80 62 78 74ZM56 46L55 32L62 37H70L77 32L76 46Q74 54 66 54Q58 54 56 46Z";
            s.Fill(Layer.Shirt, Dark, part);
            if (cat > 0.6)
            {
                s.Fill(Layer.Skin, Gold, "M61 43h3v3h-3zM68 43h3v3h-3z");
            }
        }
        else if (s.Hour >= 18)
        {
            // In the evening she paints what is outside.
            double done = s.Along((18, 0), (20.5, 1));
            s.Fill(Layer.Pants, Mix(White, Purple, done), "M38 30h54v46h-54z");
            s.Fill(Layer.Shirt, Mix(White, Coral, done), "M38 60h54v16h-54z");
            s.Fill(Layer.Shirt, Mix(White, Gold, done), Disc(66, 56, 9));
        }

        if (s.Hour >= 17.5)
        {
            s.Fill(Layer.Back, Gold, "M142 16h38v36h-38z");
            s.Fill(Layer.Pants, Pink, "M145 19h32v30h-32z");
            s.Fill(Layer.Shirt, Dark, "M152 48C150 38 156 36 161 36C167 36 171 40 170 48ZM154 32L153 23L158 26H164L169 23L168 32Q166 37 161 37Q156 37 154 32Z");
        }

        if (s.During(8.5, 21.5) && !s.During(14, 15))
        {
            bool away = s.During(13, 14) || s.During(15, 16.5);
            double x = away ? 150 : 122 + (s.Beat * 3);
            Person(s.At(x, 112), Players.Painter, away ? 20 : 95 + (s.Beat * 18), away ? 140 : 25, gaze: away ? 2 : -3);
            s.At(x, 112).Fill(Layer.Front, Coral, "M-13 -76C-14 -88 12 -90 13 -78Q0 -82 -13 -76Z");
            s.Line(Layer.Front, Dark, 3, away ? "" : $"M{x - 34} {60 - (s.Beat * 5)}l-10 -8");
        }
    }

    // She waters her plant and knits. Both grow.
    private static void Gardener(Stage s)
    {
        s.Fill(Layer.Back, Purple, "M22 60Q22 46 36 46H62Q76 46 76 60V104H22Z");
        s.Fill(Layer.Back, Purple, "M14 74h14v32h-14zM70 74h14v32h-14z");
        s.Fill(Layer.Front, Coral, "M134 84H170L164 112H140Z");
        if (s.Hour < 7)
        {
            return;
        }

        bool waters = s.Hour % 4 < 1;
        if (waters && s.During(7, 22))
        {
            Person(s.At(104, 112), Players.Gardener, 20, 75, gaze: 3);
            s.Fill(Layer.Front, Metal, "M126 52h18v16h-18zM144 56l12 -8l2 3l-14 12z");
            s.Line(Layer.Front, White, 3, "M158 54q5 8 4 26M154 56q4 8 3 24");
        }
        else
        {
            if (s.Hour < 23.5)
            {
                Person(s.At(49, 110), Players.Gardener, 55, 55, seat: 1);
            }

            double scarf = s.Along((8, 4), (23, 62));
            s.Fill(Layer.Front, Gold, $"M40 72h20v{scarf / 2}h-20z");
            s.Fill(Layer.Prop, Coral, $"M40 {72 + (scarf / 2)}q0 6 8 6h{scarf}v-12h-{scarf - 12}v-{scarf / 2}h-8z");
            s.Line(Layer.Prop, Dark, 3, s.Beat > 0 ? "M36 66L56 76M64 66L44 76" : "M38 62L54 78M62 62L46 78");
        }
    }

    // Burnt toast in the morning, burnt dinner in the evening, then pizza.
    private static void Cook(Stage s)
    {
        s.Fill(Layer.Back, Coral, "M0 24h72v5h-72z");
        s.Fill(Layer.Back, White, "M8 12h9v12h-9zM22 8h12v16h-12zM40 14h10v10h-10zM150 30h37v72h-37z");
        s.Fill(Layer.Pants, Metal, "M150 56h37v2h-37zM154 38h3v12h-3zM154 64h3v14h-3z");
        s.Fill(Layer.Front, Teal, "M0 82h112v36h-112z");
        s.Fill(Layer.Front, White, "M0 78h116v5h-116z");
        s.Fill(Layer.Front, Dark, "M60 90h40v20h-40z");
        s.Fill(Layer.Prop, Metal, "M14 62h26q4 0 4 5v11h-34v-11q0 -5 4 -5z");
        double x = s.Along((6.5, 150), (7, 60), (8.5, 60), (9, 130), (18, 130), (18.5, 92), (30, 92));
        bool alarm = s.During(7.5, 9) || s.During(19, 20);
        if (s.During(6.5, 9.5) || s.During(18, 22.5))
        {
            Person(s.At(x + (alarm ? s.Beat * 6 : 0), 112), Players.Cook, alarm ? 150 : 35, alarm ? 150 : s.During(20.5, 22.5) ? 125 : 50, gaze: alarm ? -2 : 0);
        }

        if (s.During(7, 10))
        {
            s.Fill(Layer.Front, s.Hour < 7.5 ? Tan : Dark, "M18 50q0 -4 9 -4q9 0 9 4v14h-18z");
        }

        if (s.Hour >= 7.5)
        {
            // The ceiling keeps the memory of it.
            s.Fill(Layer.Floor, Dark, "M4 0Q10 12 28 10Q48 14 56 0Z", alpha: 0.22);
        }

        if (s.During(18.5, 20.5))
        {
            s.Fill(Layer.Prop, Dark, "M62 62h32v16h-32zM94 66h12v4h-12z");
            if (s.During(19, 20))
            {
                s.Fill(Layer.Prop, Coral, "M64 62Q58 42 70 34Q72 44 78 26Q88 40 84 46Q92 44 92 62Z");
                s.Fill(Layer.Prop, Gold, "M70 62Q68 50 76 44Q84 52 84 62Z");
            }
        }
        else if (s.During(20.5, 23))
        {
            s.Fill(Layer.Prop, Gold, "M50 77Q70 66 90 77Z");
            s.Fill(Layer.Prop, Coral, "M50 77h40v3h-40z");
        }

        if (s.During(26.5, 27.5))
        {
            // At night there is a light in the fridge.
            s.Fill(Layer.Back, "BFF1FF", "M153 34h31v64h-31z");
            s.Fill(Layer.Pants, Coral, "M158 50h8v8h-8zM170 76h10v8h-10z");
            Person(s.At(132, 112), Players.Cook with { Shirt = White }, 25, 80, gaze: 4);
        }
    }

    // Balloon after balloon, then nobody comes, then everybody. One guest was not invited.
    private static void Party(Stage s)
    {
        string[] colors = [Coral, Gold, Teal, Blue, Pink];
        s.Fill(Layer.Back, Purple, "M4 80Q4 70 14 70H58Q68 70 68 80V108H4Z");
        double blown = s.Along((14, 0), (17, 5));
        for (int i = 0; i < Math.Ceiling(blown) && s.Hour < 28.5; i++)
        {
            double sink = s.Along((24, 0), (28, 64));
            double x = 14 + (i * 17) + (s.Beat * (i % 2 == 0 ? 1 : -1));
            double y = 20 + (i % 3 * 7) + sink;
            s.Fill(Layer.Pants, colors[i], Disc(x, y, 8 * Math.Min(1, blown - i)));
            s.Line(Layer.Pants, Dark, 3, $"M{x} {y + 8}q3 8 0 {16 - (sink / 6)}");
        }

        if (s.During(17.5, 29))
        {
            string[] flags = [Coral, Gold, Teal];
            for (int i = 0; i < 9; i++)
            {
                s.Fill(Layer.Back, flags[i % 3], $"M{96 + (i * 10)} {4 + (Math.Sin(i * Math.PI / 8) * 8)}h8l-4 10z");
            }
        }

        if (s.During(19, 27))
        {
            double cake = s.Along((22, 32), (26, 6));
            s.Fill(Layer.Front, Wood, "M142 88h44v4h-44zM162 92h4v20h-4z");
            s.Fill(Layer.Front, Pink, $"M148 74h{cake}v14h-{cake}z");
            s.Fill(Layer.Prop, White, $"M148 71h{cake}v6h-{cake}z");
        }

        bool dance = s.During(22, 26);
        if (dance)
        {
            // The ball turns, and its light goes round.
            double turn = s.Beat * 14;
            s.Fill(Layer.Wall, Dark, "M0 0H187V118H0Z", alpha: 0.5);
            s.Fill(Layer.Floor, "FF5CA8", $"M94 16L{10 + turn} 118H{50 + turn}Z", alpha: 0.45);
            s.Fill(Layer.Floor, "4BE0D0", $"M94 16L{74 - turn} 118H{112 - turn}Z", alpha: 0.45);
            s.Fill(Layer.Floor, Gold, $"M94 16L{136 + turn} 118H{178 + turn}Z", alpha: 0.4);
            s.Line(Layer.Pants, White, 3, "M94 0V10");
            s.Fill(Layer.Pants, White, Disc(94, 17, 9));
            s.Fill(Layer.Shirt, Metal, "M88 14h4v4h-4zM96 14h4v4h-4zM92 20h4v3h-4z");
        }

        if (s.During(9, 28))
        {
            bool waits = s.During(20, 21.5);
            bool blows = s.During(14, 17);
            double x = s.Along((9, 150), (10, 120), (14, 120), (17, 120), (18, 130), (19, 118), (22, 104), (26, 104), (26.5, 60), (27, 36));
            Guest(s, Players.Host, x, dance, s.Hour >= 18 ? Coral : null, blows ? 60 : waits ? 12 : 70, seat: s.Hour >= 27 ? 1 : 0);
            if (s.During(10, 12.5))
            {
                s.Line(Layer.Front, Dark, 3, $"M{x + 24} 70L{x + 38} 108h10");
            }
        }

        (Look Look, double From, double To, double X, string Hat)[] guests =
        [
            (Players.Painter, 21.5, 26.5, 26, Gold), (Players.GuestA, 22, 26, 66, Teal), (Players.GuestB, 22.5, 26.5, 140, Blue),
        ];
        foreach ((Look look, double from, double to, double x, string hat) in guests)
        {
            if (s.During(from, to))
            {
                Guest(s, look, x, dance, hat, 60);
            }
        }
    }

    private static void Guest(Stage s, Look look, double x, bool dance, string? hat, double arm, int seat = 0)
    {
        double beat = s.Beat * ((int)x % 4 == 0 ? 1 : -1);
        Stage at = s.At(x + (dance ? beat * 5 : 0), dance && beat > 0 ? 106 : 112);
        Person(at, look, dance ? 110 + (beat * 50) : 15, dance ? 110 - (beat * 50) : arm, dance ? 9 : 6, seat);
        if (hat is not null)
        {
            at.Fill(Layer.Front, hat, "M-8 -78L1 -98L9 -78Z");
        }
    }

    // The light that is on all night. Count the cups.
    private static void Writer(Stage s)
    {
        s.Fill(Layer.Back, Wood, "M6 14h54v4h-54zM6 40h54v4h-54z");
        s.Fill(Layer.Back, Green, "M10 -1h6v15h-6zM18 1h5v13h-5zM34 0h7v14h-7zM12 24h5v16h-5zM40 22h7v18h-7z");
        s.Fill(Layer.Back, Coral, "M24 2h7v12h-7zM19 26h8v14h-8zM50 24h5v16h-5z");
        s.Fill(Layer.Front, Wood, "M52 82h135v5h-135zM60 87h5v26h-5zM176 87h5v26h-5z");
        s.Line(Layer.Front, Dark, 3, "M172 82V52L152 42");
        s.Fill(Layer.Front, Green, "M140 44L158 34L164 46L146 54Z");
        if (Sky.At(s.Hour).Shade > 0.1)
        {
            s.Fill(Layer.Prop, "FFD98A", "M144 52L160 46L170 82H112Z", alpha: 0.5);
        }

        bool asleep = s.Hour >= 29.5 || s.During(6, 7.5) || s.During(14.5, 15.5);
        bool cheers = s.Hour is 29;
        bool stretches = s.Hour is 11 or 19.5 or 25;
        Look writer = Players.Writer;
        if (asleep)
        {
            Person(s.At(84, 122), writer, -70, 80, seat: 1);
        }
        else
        {
            Person(s.At(84, 112), writer, cheers || stretches ? 160 : 50 + (s.Beat * 8), cheers || stretches ? 160 : 62 - (s.Beat * 8), seat: 1, gaze: 2);
            s.Line(Layer.Front, Dark, 3, "M77 40h8v6h-8zM88 40h8v6h-8z");
        }

        s.Fill(Layer.Prop, Metal, "M96 80L102 60H128L124 80Z");
        int cups = s.Hour < 7.5 ? 10 : (int)s.Along((8, 1), (29, 10));
        double pages = s.Hour < 7.5 ? 20 : s.Along((8, 1), (29, 20));
        s.Fill(Layer.Prop, White, $"M132 {82 - pages}h16v{pages}h-16z" + string.Concat(Enumerable.Range(0, cups).Select(static i => Cup(i))));
    }

    private static string Cup(int number)
    {
        (int column, int row) = (number % 2, number / 2);
        return $"M{57 + (column * 12) + (row % 2)} {82 - (row * 9)}l-1 -8h10l-1 8z";
    }

    // The box that came with the parcel is better than what was in it.
    private static void Child(Stage s)
    {
        bool night = s.During(20.5, 26) || s.Hour >= 29 || s.Hour < 7;
        bool flies = s.During(26, 29);
        s.Fill(Layer.Back, Blue, "M2 2H185V8Q170 24 155 8Q139 24 124 8Q109 24 94 8Q78 24 63 8Q48 24 32 8Q17 24 2 8Z");
        s.Fill(Layer.Back, White, Disc(150, 34, 9));
        Bed(s.At(89, 112, mirror: true), Coral, night ? Players.Child : null);
        if (s.During(21, 22.5))
        {
            // Reading under the blanket.
            s.Fill(Layer.Prop, Gold, "M30 92V74Q46 62 66 76L84 92Z", alpha: 0.75);
        }

        if (s.During(15, 17))
        {
            int blocks = (int)s.Along((15, 2), (16.5, 5));
            for (int i = 0; i < blocks; i++)
            {
                s.Fill(Layer.Front, new[] { Coral, Gold, Green }[i % 3], $"M{104 + (i % 2 * 2)} {98 - (i * 13)}h14v12h-14z");
            }
        }

        if (s.During(16.5, 18))
        {
            Parcel(s.At(154, 112), 1.25, ribbon: s.Hour < 17);
        }
        else if (s.Hour >= 18 && !flies)
        {
            Rocket(s.At(156, 112));
        }

        if (s.Hour >= 29)
        {
            // He brought something back.
            s.Fill(Layer.Prop, Gold, "M112 88L116 98L127 98L118 105L122 115L112 109L102 115L106 105L97 98L108 98Z");
        }

        if (s.During(7, 8) || s.During(15, 20.5))
        {
            double x = s.Hour < 8 ? 110 : s.During(16.5, 17) ? 122 : s.Hour < 16.5 ? 134 : 116 + (s.Beat * 4);
            bool glad = s.Hour >= 16.5;
            Person(s.At(x, 114, 0.74), Players.Child, glad ? 120 + (s.Beat * 30) : s.Hour < 16.5 && s.Hour > 14 ? 80 : 20, glad ? 120 - (s.Beat * 20) : 20, gaze: 2);
        }
    }

    private static void Rocket(Stage s)
    {
        s.Fill(Layer.Front, Coral, "M-14 -28L-24 0H-14ZM14 -28L24 0H14ZM-14 -58Q-8 -80 0 -88Q8 -80 14 -58Z");
        s.Fill(Layer.Front, Tan, "M-14 -58H14V-4H-14Z");
        s.Fill(Layer.Front, White, Disc(0, -40, 8));
        s.Fill(Layer.Prop, Blue, Disc(0, -40, 5.5));
    }

    // Everything on the shelves in the morning, nothing in the evening.
    private static void Bakery(Stage s)
    {
        s.Fill(Layer.Back, Wood, "M12 46h118v4h-118zM12 72h118v4h-118z");
        int loaves = s.Hour < 7.5 ? (int)s.Along((6, 9), (7, 14)) : s.Hour < 27 ? (int)Math.Ceiling(s.Along((7.5, 14), (18, 0))) : (int)s.Along((28, 0), (29.5, 7));
        s.Line(Layer.Pants, Tan, 7, string.Concat(Enumerable.Range(0, loaves).Select(static i => $"M{20 + (i % 7 * 16)} {41 + (i / 7 * 26)}h7")));
        s.Fill(Layer.Front, Teal, "M0 92h140v26h-140z");
        s.Fill(Layer.Front, White, "M0 88h144v5h-144z");
        if (s.During(6, 18.5) || s.Hour >= 27.5)
        {
            bool kneads = s.Hour >= 27.5;
            double x = kneads ? 84 : 96 + (Math.Sin(s.Hour * 2) * 26);
            Person(s.At(x, 112), Players.Baker, kneads ? 40 + (s.Beat * 8) : 25, kneads ? 40 - (s.Beat * 8) : 70);
            s.At(x, 112).Fill(Layer.Front, White, "M-11 -76V-84C-20 -98 -6 -102 0 -97C8 -103 20 -96 11 -84V-76Z");
            if (kneads)
            {
                s.Fill(Layer.Prop, "F2D7A2", $"M64 88q4 {-12 + (s.Beat * 3)} 20 -11q18 0 20 11z");
            }
        }
    }

    // One game, all day long. The cat ends it.
    private static void ChessPlayers(Stage s)
    {
        s.Line(Layer.Back, Dark, 3, "M93 2V18");
        s.Fill(Layer.Back, Gold, "M76 30Q78 16 93 16Q108 16 110 30Z");
        s.Fill(Layer.Front, Wood, "M58 80h70v5h-70zM90 85h6v26h-6zM80 110h26v4h-26zM18 84h26v4h-26zM22 88h4v24h-4zM142 84h26v4h-26zM160 88h4v24h-4z");
        s.Fill(Layer.Front, White, "M68 76h50v4h-50z");
        bool chaos = s.During(21.5, 22.5);
        if (s.During(9, 23))
        {
            bool nap = s.During(11, 17) && s.Hour % 2 < 1;
            Person(s.At(31, 112), Players.OldMan, chaos ? 150 : -20, chaos ? 150 : s.Hour % 2 < 1 ? 75 : 40, seat: 1, gaze: 2);
            Person(s.At(155, nap ? 114 : 112), Players.OldFriend, chaos ? 150 : s.Hour % 2 >= 1 ? 75 : 40, chaos ? 150 : -20, seat: -1, gaze: -2);
            s.At(32, 112).Fill(Layer.Front, White, "M-9 -66Q0 -60 9 -66Q8 -48 0 -46Q-8 -48 -9 -66Z");
        }

        if (chaos)
        {
            s.Fill(Layer.Prop, White, "M60 50h5v9h-5zM74 38h5v9h-5zM116 44h5v9h-5z");
            s.Fill(Layer.Prop, Dark, "M66 62h5v9h-5zM126 58h5v9h-5zM108 30h5v9h-5zM52 102h9v5h-9zM120 104h9v5h-9z");
        }
        else
        {
            int left = s.Hour < 9 || s.Hour > 22 ? 5 : (int)s.Along((9, 5), (21, 1));
            s.Line(Layer.Prop, White, 3, string.Concat(Enumerable.Range(0, left).Select(static i => $"M{71 + (i * 5)} 74v-9")));
            s.Line(Layer.Prop, Dark, 3, string.Concat(Enumerable.Range(0, left).Select(static i => $"M{115 - (i * 5)} 74v-9")));
        }

        if (s.During(25.5, 28))
        {
            // Somebody small has a better move.
            double x = s.Along((25.5, 66), (26.5, 92), (27.5, 112));
            s.At(x, 76).Fill(Layer.Prop, White, "M-8 0C-9 -9 2 -11 8 -2V0ZM0 -9l2 -4l3 5z");
            s.Line(Layer.Prop, White, 3, $"M{x - 8} 75q-7 1 -9 -5");
        }
    }

    // Home alone.
    private static void Dog(Stage s)
    {
        s.Fill(Layer.Back, Coral, "M66 62Q66 50 78 50H168Q180 50 180 62V104H66Z");
        s.Fill(Layer.Pants, Coral, "M58 74h14v34h-14zM174 74h13v34h-13zM72 84h102v4h-102z");
        s.Fill(Layer.Back, Green, "M8 108V96H50V108Z");
        s.Fill(Layer.Pants, White, "M76 58h20v20h-20z");
        bool alone = s.During(8.5, 12.5);
        if (s.During(11, 14))
        {
            // It was the cushion.
            double fall = Math.Min(s.Hour - 11, 1.5) * 14;
            s.Line(Layer.Prop, White, 3, $"M30 {24 + fall}l4 3M62 {40 + fall}l5 -2M96 {16 + fall}l3 4M124 {34 + fall}l5 1M150 {20 + fall}l4 -3M46 {66 + (fall / 2)}l4 3M112 {60 + fall}l4 3M170 {44 + fall}l3 3M20 112h5M80 113h5M140 112h5");
        }

        Look owner = Players.Owner;
        if (s.During(6.5, 8.5) || s.During(12.5, 14) || s.During(16, 16.5))
        {
            Person(s.At(s.Hour < 9 ? 120 : 104, 112), owner, s.Hour == 12.5 ? 150 : 20, s.Hour == 12.5 ? 150 : 30, gaze: -3);
        }

        if (s.During(12.5, 16.5))
        {
            Parcel(s.At(150, 112), 1.1, ribbon: true);
        }

        bool couch = s.During(19.5, 23);
        if (couch)
        {
            Person(s.At(130, 108), owner, 30, 30, seat: -1, gaze: -3);
            s.Fill(Layer.Front, Dark, "M4 60h8v34h-8z");
        }

        // Where the dog is, and what it does there.
        (double x, double y, string pose) = s.Hour switch
        {
            < 8.5 => (34.0, 112.0, "sit"),
            < 9.5 => (44, 114, "bark"),
            < 11 => (120, 84, "lie"),
            < 12.5 => (118 + (s.Beat * 6), 84, "bark"),
            < 14.5 => (30, 98, "lie"),
            < 16 => (92 + (s.Beat * 4), 113, "bark"),
            < 17.5 => (30, 98, "lie"),
            < 19.5 => (0, 0, ""),
            < 23 => (96, 84, "sit"),
            _ => (120, 84, "lie"),
        };
        if (pose.Length > 0)
        {
            Hound(s.At(x, y, mirror: alone || pose == "bark"), pose);
        }
    }

    // ---- Outside ----

    private static void Street(Stage s)
    {
        // Who is on the way, from which hour to which, and from where to where.
        (Look Look, double From, double To, double Start, double End, double Size)[] walks =
        [
            (Players.Nurse with { Shirt = White }, 6, 6.5, 330, 500, 1), (Players.GuestA, 6.5, 8, 40, 320, 1), (Players.GuestA, 8.5, 10.5, 250, -60, 1),
            (Players.Child, 8, 11.5, 560, 1310, 0.74), (Players.Owner, 9, 10, 640, 860, 1), (Players.GuestB, 9.5, 13, 1310, 300, 1), (Players.Owner, 11.5, 12, 860, 660, 1),
            (Players.GuestB, 13.5, 15, 280, -60, 1), (Players.Child, 12, 14.5, 1310, 600, 0.74), (Players.Owner, 17.5, 19, 640, 260, 1), (Players.Nurse with { Shirt = White }, 20, 23, 600, 1310, 1),
            (Players.GuestA, 20, 21.5, 120, 480, 1), (Players.GuestB, 21.5, 22, 320, 480, 1), (Players.GuestA, 26.5, 29, 480, -60, 1),
        ];
        foreach ((Look look, double from, double to, double start, double end, double size) in walks)
        {
            if (s.Hour < from || s.Hour > to)
            {
                continue;
            }

            double x = s.Along((from, start), (to, end));
            double swing = s.Beat * 22;
            Person(s.At(x, 690, size), look, swing, -swing, 7 + (s.Beat * 3), gaze: end > start ? 3 : -3);
            if (look == Players.Child)
            {
                s.At(x + (end > start ? -10 : 8), 690, size).Fill(Layer.Front, Gold, "M-5 -54h12v22h-12z");
            }
            else if (look == Players.Owner && from > 17)
            {
                s.Line(Layer.Front, Dark, 3, $"M{x - 14} 660Q{x - 26} 672 {x - 44} 666");
                Hound(s.At(x - 58, 690, mirror: true), "walk");
            }
        }

        // The courier rings at the wrong door in the morning, and brings a pizza in the evening.
        double courier = s.Along((9, 1340), (10, 660), (10.5, 660), (12, 1340), (19, 1340), (20, 660), (20.5, 660), (22, 1340));
        if (courier < 1340)
        {
            Courier(s.At(courier, 716, mirror: s.Hour is < 10.5 or (> 15 and < 20.5)), s.Hour < 10.5 ? Tan : s.Hour is > 15 and < 20.5 ? Coral : null);
        }

        if (s.During(10.5, 12.5))
        {
            Parcel(s.At(604, 654), 1.2, ribbon: true);
        }

        // Long after midnight the street belongs to the fox.
        if (s.During(24, 28))
        {
            Fox(s.At(s.Along((24, -40), (28, 1330)), 690));
        }
    }

    private static void Wanderers(Stage stage)
    {
        double hour = stage.Hour;
        Stage air = stage.In(Depth.Air);

        // Smoke from the kitchen.
        foreach ((double start, double end) in ((double, double)[])[(7.5, 9.5), (19, 21)])
        {
            for (double born = start; born < start + 1.5 && born <= hour; born += 0.25)
            {
                double age = (hour - born) * 2;
                if (hour < end && age < 5)
                {
                    air.Line(Layer.Back, hour > 15 ? "8D86A0" : "8C8C94", age < 2 ? 22 : 38, $"M{262 - (age * 8) + (Math.Sin(born * 9) * 12)} {382 - (age * 62)}h.1", 0.5);
                }
            }
        }

        // The tuba is heard outside, and in the next room.
        foreach (double start in (double[])[10, 15, 20])
        {
            double playing = hour - start;
            for (int i = 0; i < 5 && playing is >= 0 and < 3.5; i++)
            {
                double age = (playing * 2) - i;
                if (age is >= 0 and < 5)
                {
                    Note(air.At(236 - (age * 12) + (i % 2 * 16), 214 - (age * 30)), i % 2 == 0 ? Gold : White);
                }
            }

            if (playing is >= 0 and < 2.5)
            {
                Note(air.At(462 + (stage.Beat * 8), 232), Gold);
            }
        }

        // The plant leaves the window at noon and reaches the roof at night.
        Plant(stage, stage.Along((7, 0.06), (14, 0.36), (22, 0.86), (26, 1), (30, 1)));

        // One balloon does not stay for the party. It waits at the antenna until the cat has looked at it.
        if (hour is >= 17.5 and < 28.5)
        {
            (double Hour, double X, double Y)[] flight = [(17.5, 580, 380), (18, 650, 324), (18.5, 736, 254), (19, 828, 180), (19.5, 916, 110), (20, 972, 48), (27, 972, 48), (27.5, 990, 6), (28, 1010, -50)];
            (double x, double y) = stage.Way(flight);
            x += stage.Beat * 3;
            air.Line(Layer.Pants, Dark, 3, hour is >= 20 and < 27.5 ? $"M{x} {y + 16}Q{x + 2} 70 984 66" : $"M{x} {y + 16}q-6 14 2 30");
            air.At(x, y).Fill(Layer.Shirt, Coral, "M0 -18C22 -18 18 10 0 16C-18 10 -22 -18 0 -18ZM-4 20L0 15L4 20Z");
            air.At(x, y).Fill(Layer.Skin, Pink, "M-9 -6q1 -7 7 -8q-3 5 -7 8z");
        }

        // Somebody lives under the roof. He heard that there is a party.
        Ghost(stage);

        // The rocket is back before breakfast.
        if (hour is >= 26 and < 29)
        {
            (double Hour, double X, double Y)[] flight = [(26, 1096, 420), (26.5, 1150, 300), (27, 1196, 180), (27.5, 1150, 84), (28, 1080, 90), (28.5, 1100, 330)];
            (double x, double y) = stage.Way(flight);
            FlyingRocket(air.At(x, y, 0.8, mirror: hour >= 27.5));
        }

        Cat(stage);
    }

    private static void Plant(Stage stage, double grown)
    {
        // The stem as points: in the room, over the sill, up the wall and over the edge of the roof.
        (double X, double Y)[] stem = [(1021, 276), (1026, 258), (1014, 240), (1030, 222), (1044, 208), (1060, 200), (1066, 184), (1058, 168), (1066, 152), (1050, 138), (1056, 120), (1040, 104), (1046, 88), (1032, 74)];
        const int Inside = 5;
        double length = grown * (stem.Length - 1);
        int whole = (int)length;
        (double x, double y) = whole + 1 < stem.Length ? (Between(stem[whole].X, stem[whole + 1].X, length - whole), Between(stem[whole].Y, stem[whole + 1].Y, length - whole)) : stem[^1];
        Stem(stage.In(Depth.Room), Teal, [.. stem.Take(Math.Min(whole + 1, Inside)), whole < Inside ? (x, y) : stem[Inside]]);
        if (whole >= Inside)
        {
            var sky = Sky.At(stage.Hour);
            Stem(stage.In(Depth.Air), Mix(Teal, sky.Tone, sky.Shade / 2), [.. stem[Inside..(whole + 1)], (x, y)]);
        }

        double bloom = stage.Along((22, 0), (25, 1), (28.5, 1), (30, 0.6));
        if (bloom > 0)
        {
            Stage air = stage.In(Depth.Air);
            foreach ((double fx, double fy) in ((double, double)[])[(1060, 196), (1064, 148), (x, y)])
            {
                air.Line(Layer.Light, White, 7, string.Concat(Enumerable.Range(0, 5).Select(i => $"M{fx + (Math.Sin(i * 1.2566) * 8 * bloom)} {fy - (Math.Cos(i * 1.2566) * 8 * bloom)}h.1")));
                air.Line(Layer.Light, Gold, 7, $"M{fx} {fy}h.1");
            }
        }
    }

    private static void Stem(Stage s, string color, (double X, double Y)[] points)
    {
        s.Line(Layer.Prop, color, 7, "M" + string.Join('L', points.Select(static point => $"{point.X} {point.Y}")));
        for (int i = 0; i < points.Length - 1; i++)
        {
            s.At(points[i].X, points[i].Y, mirror: i % 2 != 0).Fill(Layer.Prop, color, "M0 0Q6 -14 20 -10Q14 4 0 0Z");
        }

        s.At(points[^1].X, points[^1].Y).Fill(Layer.Prop, color, "M0 2Q-8 -8 0 -14Q8 -8 0 2Z");
    }

    private static void Ghost(Stage stage)
    {
        double hour = stage.Hour;
        if (hour is < 23.5 or >= 27)
        {
            // Two eyes in the attic, and now and then they are closed.
            stage.In(Depth.Air).Fill(Layer.Prop, Gold, stage.Hour % 2.5 == 0 ? "M632 121h5v2h-5zM643 121h5v2h-5z" : "M633 119h4v4h-4zM644 119h4v4h-4z");
            return;
        }

        bool dances = hour is >= 24.5 and < 26;
        double x = stage.Along((23.5, 640), (24, 606), (24.5, 530), (25.5, 530), (26, 600), (26.5, 640)) + (dances ? stage.Beat * 8 : 0);
        double y = stage.Along((23.5, 146), (24, 262), (24.5, 440), (25.5, 440), (26, 280), (26.5, 160));
        Stage s = stage.In(dances ? Depth.Room : Depth.Air).At(x, y, hour is 23.5 or 26.5 ? 0.6 : 1);
        s.Fill(dances ? Layer.Hair : Layer.Skin, "F4F6FF", "M-17 0C-20 -34 -16 -56 0 -56C16 -56 20 -34 17 0L11 -7L6 0L0 -7L-6 0L-11 -7ZM-16 -30L-29 -40L-27 -28ZM16 -30L29 -40L27 -28Z", alpha: 0.92);
        s.Line(Layer.Face, Dark, 4.5, "M-5 -38h.1M6 -38h.1");
        s.Line(Layer.Face, Dark, 3, "M-3 -28q4 5 7 0");
        if (hour >= 24.5)
        {
            s.Fill(Layer.Front, Gold, "M-9 -53L1 -76L10 -53Z");
        }
    }

    // The cat has a key for every place where it stays; between two places it walks.
    private static void Cat(Stage stage)
    {
        (double Hour, double X, double Y)[] way =
        [
            (6, 566, 268), (6.5, 566, 268), (7, 560, 312), (9, 754, 312), (13, 754, 312), (14, 930, 312), (14.5, 960, 312), (15, 890, 612), (15.5, 890, 612),
            (16, 800, 684), (17, 606, 684), (18.5, 606, 684), (19.5, 440, 684), (20, 440, 684), (20.5, 560, 684), (21, 690, 612), (21.5, 748, 568), (22, 748, 568),
            (22.5, 850, 612), (23, 960, 462), (23.5, 1052, 312), (24, 1040, 108), (24.5, 1010, 108), (27, 1010, 108), (28.5, 520, 108), (29, 510, 312), (29.5, 566, 268),
        ];
        double hour = stage.Hour;
        (double x, double y) = stage.Way(way);
        double next = (stage with { Hour = hour + 0.5 }).Way(way).X;
        bool bed = hour is 6 or 29.5;
        Stage s = stage.In(bed || hour is 6.5 or 21.5 or 22 ? Depth.Room : hour is >= 24 and < 29 ? Depth.Air : Depth.Street).At(x, y, 1.15, mirror: next < x || hour is >= 24 and < 27.5 or >= 9 and < 13);
        if (bed)
        {
            s.Fill(Layer.Prop, Dark, "M-20 0C-22 -16 12 -20 18 -6Q20 0 14 0ZM6 -8L8 -18L13 -13L19 -16L20 -4Z");
            return;
        }

        if (Math.Abs(next - x) > 1)
        {
            double step = stage.Beat * 4;
            s.Fill(Layer.Prop, Dark, "M-16 -20Q0 -24 14 -21L15 -9Q0 -7 -16 -9ZM11 -30L12 -38L17 -33H22L27 -37V-26Q24 -18 17 -19Q11 -21 11 -30Z");
            s.Line(Layer.Prop, Dark, 3, $"M-13 -10L{-14 + step} 0M-8 -10L{-9 - step} 0M8 -10L{8 + step} 0M13 -10L{13 - step} 0M-15 -18Q-26 -20 -26 -34");
            s.Fill(Layer.Light, Gold, "M16 -29h3v3h-3zM22 -29h3v3h-3z");
            return;
        }

        s.Fill(Layer.Prop, Dark, "M-11 0C-14 -16 -5 -24 1 -24C9 -22 11 -10 11 0ZM-6 -30L-7 -42L0 -37H6L12 -42V-30Q10 -22 3 -22Q-5 -22 -6 -30Z");
        s.Line(Layer.Prop, Dark, 3, stage.Beat > 0 ? "M-9 -3Q-22 0 -22 -12" : "M-9 -3Q-22 2 -24 -6");
        s.Fill(Layer.Light, Gold, "M-2 -33h3v3h-3zM5 -33h3v3h-3z");
    }

    // ---- People, animals and things ----

    private sealed record Look(string Skin, string Hair, string Style, string Shirt, string Pants);

    private static class Players
    {
        private const string Short = "M-12 -68C-15 -88 15 -88 12 -68Q0 -80 -12 -68Z";
        private const string Long = "M-12 -68C-15 -89 15 -89 12 -68L14 -52L8 -56V-72Q0 -78 -8 -72V-56L-14 -52Z";
        private const string Bun = "M-12 -68C-15 -88 15 -88 12 -68Q0 -80 -12 -68ZM-6 -84C-8 -94 8 -94 6 -84Z";
        private const string Curls = "M-11 -66C-20 -70 -16 -82 -9 -80C-8 -90 8 -90 9 -80C16 -82 20 -70 11 -66Q8 -76 0 -75Q-8 -76 -11 -66Z";
        private const string Sides = "M-12 -64Q-15 -72 -10 -76L-8 -68ZM12 -64Q15 -72 10 -76L8 -68Z";

        public static readonly Look Tubist = new(Pale, Dark, Short, White, Dark);
        public static readonly Look Nurse = new(Wood, Dark, Bun, Pink, Blue);
        public static readonly Look Painter = new(Pale, "C2552B", Long, Blue, Dark);
        public static readonly Look Gardener = new(Pale, White, Bun, Teal, Dark);
        public static readonly Look Cook = new(Tan, Dark, Short, Coral, Dark);
        public static readonly Look Host = new(Tan, Dark, Long, Gold, Dark);
        public static readonly Look Writer = new(Pale, Dark, Curls, Blue, Dark);
        public static readonly Look Child = new(Wood, Dark, Curls, Coral, Blue);
        public static readonly Look Baker = new(Tan, Dark, Sides, White, Dark);
        public static readonly Look OldMan = new(Pale, White, Sides, Teal, Dark);
        public static readonly Look OldFriend = new(Wood, White, Short, Gold, Dark);
        public static readonly Look Owner = new(Pale, Gold, Short, Purple, Blue);
        public static readonly Look Courier = new(Tan, Green, Short, Coral, Dark);
        public static readonly Look GuestA = new(Wood, Dark, Short, Teal, Dark);
        public static readonly Look GuestB = new(Pale, Gold, Long, Purple, Dark);
    }

    // Somebody who stands on the origin of the stage. The arms are angles: 0 hangs down, 90 points to the side, 180 up, and less than 0 is before the body.
    private static void Person(Stage s, Look look, double left, double right, double stride = 6, int seat = 0, double gaze = 0)
    {
        (string leftArm, string leftHand) = Arm(left);
        (string rightArm, string rightHand) = Arm(right);
        s.Fill(Layer.Pants, look.Pants, seat == 0
            ? $"M-8 -28h7L{4 - stride} -1h-7ZM1 -28h7L{stride + 3} -1h-7Z"
            : $"M0 -30H{seat * 25}V-1h{seat * -7}V-23H0Z");
        s.At(0, 0, mirror: true).Fill(Layer.Shirt, look.Shirt, $"M0 -55H9{leftArm}L13 -25H0Z");
        s.Fill(Layer.Shirt, look.Shirt, $"M0 -55H9{rightArm}L13 -25H0Z");
        s.Fill(Layer.Skin, look.Skin, Disc(gaze / 3, -69, 11.5) + rightHand);
        s.At(0, 0, mirror: true).Fill(Layer.Skin, look.Skin, leftHand);
        s.Fill(Layer.Hair, look.Hair, look.Style);
        s.Line(Layer.Face, Dark, 3, $"M{gaze - 4} -68h.1M{gaze + 4} -68h.1M{gaze - 3} -63q3 3 6 0");
    }

    // The outline of an arm from the shoulder and back to the armpit, and its hand.
    private static (string Arm, string Hand) Arm(double degrees)
    {
        double angle = (degrees < 0 ? degrees : Math.Max(degrees, 18)) * Math.PI / 180;
        (double across, double down) = (Math.Sin(angle), Math.Cos(angle));
        (double x, double y) = (9 + (25 * across), -51 + (25 * down));
        string arm = degrees < 0 ? "" : $"L{x + (3.5 * down)} {y - (3.5 * across)}L{x - (3.5 * down)} {y + (3.5 * across)}L10 -43";
        return (arm, $"M{x - 5} {y}q5 -9 10 0q-5 9 -10 0z");
    }

    // A bed with its head on the right, and perhaps with somebody in it.
    private static void Bed(Stage s, string blanket, Look? sleeper)
    {
        s.Fill(Layer.Back, Wood, "M0 -20h86v12h-86zM80 -46h7v46h-7zM0 -28h5v28h-5z");
        s.Fill(Layer.Back, White, "M5 -29h75v9h-75zM54 -36q12 -5 24 0v7h-24z");
        if (sleeper is null)
        {
            s.Fill(Layer.Front, blanket, "M5 -18v-14q20 -3 42 0v14z");
            return;
        }

        s.Fill(Layer.Skin, sleeper.Skin, Disc(62, -41, 11.5));
        s.Fill(Layer.Hair, sleeper.Hair, "M62 -53C80 -54 80 -29 64 -30Q71 -41 62 -53Z");
        s.Line(Layer.Face, Dark, 3, "M54 -41q2 2 4 0M56 -35h3");
        s.Fill(Layer.Front, blanket, $"M5 -18V-34Q30 {-47 - s.Beat} 54 -36L60 -18Z");
    }

    private static void Parcel(Stage s, double size, bool ribbon)
    {
        s.At(0, 0, size).Fill(Layer.Front, Tan, "M-16 -30H16V0H-16Z");
        if (ribbon)
        {
            s.At(0, 0, size).Fill(Layer.Front, Coral, "M-3 -30H3V0H-3Z");
        }
    }

    private static void FlyingRocket(Stage s)
    {
        s.Fill(Layer.Front, Gold, "M-24 14Q-44 22 -56 46Q-30 40 -14 26Z");
        s.Fill(Layer.Front, Coral, "M-20 -4L-42 0L-26 14ZM2 20L-4 42L-18 28ZM14 -36Q34 -46 46 -44Q46 -30 36 -12Z");
        s.Fill(Layer.Front, Tan, "M14 -36L36 -12L-6 28L-28 4Z");
        s.Fill(Layer.Front, White, Disc(12, -12, 9));
        s.Fill(Layer.Prop, Wood, Disc(12, -11, 6));
    }

    private static void Note(Stage s, string color)
    {
        s.Fill(Layer.Front, color, "M-8 0C-8 -7 4 -9 4 -2C4 5 -8 7 -8 0ZM2 -2V-24L14 -18V-11L5 -16V-2Z");
    }

    private static void Hound(Stage s, string pose)
    {
        (string body, string legs, double x, double y) = pose switch
        {
            "sit" => ("M-12 0C-14 -20 -4 -34 6 -34L12 0Z", "M-12 -3Q-22 -4 -22 -14", 8, -40),
            "lie" => ("M-26 0C-28 -14 -16 -16 0 -15L20 -10V0Z", "M-25 -4Q-34 -6 -34 -12", 22, -16),
            _ => ("M-20 -26Q0 -30 16 -28L16 -14Q0 -12 -20 -14Z", $"M-17 -16L{-17 + (s.Beat * 4)} 0M-11 -16L{-11 - (s.Beat * 4)} 0M9 -16L{9 + (s.Beat * 4)} 0M14 -16L{14 - (s.Beat * 4)} 0M-18 -24L{-28 - (s.Beat * 2)} -36", 22, -34),
        };
        s.Line(Layer.Front, Tan, 7, legs);
        s.Fill(Layer.Front, Tan, body);
        s.At(x, y).Fill(Layer.Prop, Tan, "M-9 0C-10 -13 8 -13 9 -4L19 -1V6Q10 10 0 8Q-8 8 -9 0Z");
        s.At(x, y).Fill(Layer.Prop, Dark, "M-8 -8Q-16 -4 -11 10Q-3 8 -4 -7ZM15 -3h6v5h-6z");
        s.Line(Layer.Prop, Dark, 3, pose == "lie" ? $"M{x + 2} {y - 3}h4" : $"M{x + 5} {y - 3}h.1");
    }

    private static void Fox(Stage s)
    {
        int step = s.Beat * 5;
        s.Fill(Layer.Front, "F07A35", "M-18 -20Q0 -25 16 -22L17 -11Q0 -9 -18 -11ZM12 -32L14 -40L20 -34L36 -24Q28 -16 18 -17Q12 -20 12 -32ZM-16 -20Q-30 -34 -46 -22Q-34 -10 -16 -13Z");
        s.Line(Layer.Front, Dark, 3, $"M-14 -11L{-15 + step} 0M-9 -11L{-9 - step} 0M9 -11L{9 + step} 0M14 -11L{14 - step} 0");
        s.Fill(Layer.Prop, White, "M-46 -22Q-40 -28 -36 -26Q-38 -20 -36 -16Q-42 -16 -46 -22Z");
        s.Line(Layer.Prop, Dark, 3, "M22 -27h.1");
    }

    private static void Courier(Stage s, string? cargo)
    {
        Person(s.At(0, -10), Players.Courier, -70, 62, seat: 1, gaze: 3);
        s.Line(Layer.Front, Dark, 3, "M-24 -30C-8 -30 -8 -2 -24 -2C-40 -2 -40 -30 -24 -30ZM36 -30C52 -30 52 -2 36 -2C20 -2 20 -30 36 -30Z");
        s.Line(Layer.Front, Gold, 3, "M-24 -16L-6 -38H28L36 -16M-6 -38L8 -16L28 -38M28 -38V-48H36");
        s.Fill(Layer.Front, Dark, "M-46 -42h30v4h-30z");
        if (cargo is not null)
        {
            s.Fill(Layer.Front, cargo, "M-46 -68h28v26h-28z");
            s.Fill(Layer.Prop, White, "M-34 -68h4v26h-4z");
        }
    }

    // ---- The stage ----

    /// <summary>What hides what: everything of one depth lies over everything of the depth before it.</summary>
    private enum Depth
    {
        Behind,
        Room,
        House,
        Street,
        Light,
        Air,
    }

    private enum Layer
    {
        Wall,
        Floor,
        Back,
        Pants,
        Shirt,
        Skin,
        Hair,
        Face,
        Front,
        Prop,
        Light,
    }

    /// <summary>
    /// A place to draw at an hour. As in a print shop, what has the same ink becomes one shape as long as nothing that lies between is hidden by that,
    /// so a slide with a whole house on it has less than a hundred shapes.
    /// </summary>
    private sealed record Stage(double Hour, List<Drawing> Drawings, Depth Depth, double X = 0, double Y = 0, double ScaleX = 1, double ScaleY = 1)
    {
        /// <summary>1 on one slide and -1 on the next: the rhythm of steps, dances and breath.</summary>
        public int Beat => (int)(Hour * 2) % 2 == 0 ? 1 : -1;

        public Stage In(Depth depth)
        {
            return this with { Depth = depth };
        }

        public Stage At(double x, double y, double scale = 1, bool mirror = false)
        {
            return this with { X = X + (x * ScaleX), Y = Y + (y * ScaleY), ScaleX = ScaleX * (mirror ? -scale : scale), ScaleY = ScaleY * scale };
        }

        public bool During(double from, double to)
        {
            return Hour >= from && Hour < to;
        }

        /// <summary>The value at this hour, on the way from one key to the next.</summary>
        public double Along(params (double Hour, double Value)[] keys)
        {
            int next = Array.FindIndex(keys, key => key.Hour >= Hour);
            return next < 0 ? keys[^1].Value
                : next == 0 ? keys[0].Value
                : Between(keys[next - 1].Value, keys[next].Value, (Hour - keys[next - 1].Hour) / (keys[next].Hour - keys[next - 1].Hour));
        }

        /// <summary>The place at this hour, on the way from one key to the next.</summary>
        public (double X, double Y) Way((double Hour, double X, double Y)[] keys)
        {
            return (Along([.. keys.Select(static key => (key.Hour, key.X))]), Along([.. keys.Select(static key => (key.Hour, key.Y))]));
        }

        /// <summary>Fills an outline. The parts of a whole outline stay together, so the inner ones are holes.</summary>
        public void Fill(Layer layer, string color, string path, double alpha = 1, bool whole = false)
        {
            Add(layer, new Ink(color, true, 0, alpha), path, whole);
        }

        public void Line(Layer layer, string color, double width, string path, double alpha = 1)
        {
            Add(layer, new Ink(color, false, width, alpha), path, whole: false);
        }

        public void Print(Slide slide)
        {
            Drawing[] drawings = [.. Drawings.OrderBy(static drawing => drawing.Depth).ThenBy(static drawing => drawing.Layer)];
            int[][] below = [.. drawings.Select((drawing, i) => Enumerable.Range(0, i).Where(k => drawing.Touches(drawings[k])).ToArray())];

            // How many other inks have to wait for a drawing.
            int[] waiting = new int[drawings.Length];
            for (int i = drawings.Length - 1; i > 0; i--)
            {
                foreach (int k in below[i])
                {
                    waiting[k] = Math.Max(waiting[k], waiting[i] + (drawings[k].Ink == drawings[i].Ink ? 0 : 1));
                }
            }

            bool[] printed = new bool[drawings.Length];
            List<int[]> inks = [.. Enumerable.Range(0, drawings.Length).GroupBy(i => drawings[i].Ink).Select(static ink => ink.ToArray())];
            while (inks.Count > 0)
            {
                // Best is an ink that is not needed again after this; if there is none, the one that the most others wait for.
                (int[] Ink, List<int> Ready) next = inks.Select(ink => (Ink: ink, Ready: Ready(ink))).Where(static plate => plate.Ready.Count > 0)
                    .MaxBy(plate => plate.Ready.Count == plate.Ink.Length ? int.MaxValue : plate.Ready.Max(i => waiting[i]) + ((double)plate.Ready.Count / plate.Ink.Length));
                Press(slide, drawings[next.Ink[0]].Ink, string.Concat(next.Ready.Select(i => drawings[i].Path)));
                next.Ready.ForEach(i => printed[i] = true);
                inks = [.. inks.Select(ink => ink.Where(i => !printed[i]).ToArray()).Where(static ink => ink.Length > 0)];
            }

            // What can be printed now, because everything below it is there.
            List<int> Ready(int[] ink)
            {
                var ready = new List<int>();
                ready.AddRange(ink.Where(i => Array.TrueForAll(below[i], k => printed[k] || (!drawings[i].Ink.IsFilled && ready.Contains(k)))));
                return ready;
            }
        }

        private static void Press(Slide slide, Ink ink, string path)
        {
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(0, 0, 1280, 720));
            shape.Name = "Ink";
            shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1280, 720) });
            shape.Format.Fill = ink.IsFilled ? Solid(ink.Color, ink.Alpha) : Formatting.Fill.None;
            shape.Format.Line = ink.IsFilled ? new LineProperties { Fill = Formatting.Fill.None } : new LineProperties { Fill = Solid(ink.Color, ink.Alpha), Width = Points(ink.Width), Cap = LineCap.Round, Join = LineJoin.Round };
        }

        // Reads path data, in which small letters are ways and capital letters are places, and writes it with places of the slide.
        private void Add(Layer layer, Ink ink, string path, bool whole)
        {
            var placed = new StringBuilder();
            (double x, double y) = (0, 0);
            double last = double.NaN;
            (double left, double top, double right, double bottom) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
            foreach (Match part in Regex.Matches(path, "([MLHVCQZ])([^MLHVCQZ]*)", RegexOptions.IgnoreCase))
            {
                char command = part.Value[0];
                bool way = char.IsLower(command);
                char kind = char.ToUpperInvariant(command);
                if (kind == 'M' && !whole)
                {
                    Finish();
                }

                double[] numbers = [.. Regex.Matches(part.Groups[2].Value, @"-?\d*\.?\d+(E-?\d+)?").Select(static number => double.Parse(number.Value, CultureInfo.InvariantCulture))];
                (double X, double Y)[] points = kind switch
                {
                    'H' => [(numbers[0] + (way ? x : 0), y)],
                    'V' => [(x, numbers[0] + (way ? y : 0))],
                    _ => [.. numbers.Chunk(2).Select(pair => (pair[0] + (way ? x : 0), pair[1] + (way ? y : 0)))],
                };
                _ = placed.Append(kind is 'H' or 'V' ? 'L' : kind);
                for (int i = 0; i < points.Length; i++)
                {
                    (x, y) = points[i];
                    (double px, double py) = (Math.Round(X + (x * ScaleX)), Math.Round(Y + (y * ScaleY)));
                    if (kind == 'H' && px == last)
                    {
                        // A dot is a line of one pixel: PowerPoint does not draw a line without a length.
                        px++;
                    }

                    last = px;
                    (left, top, right, bottom) = (Math.Min(left, px), Math.Min(top, py), Math.Max(right, px), Math.Max(bottom, py));
                    _ = placed.Append(CultureInfo.InvariantCulture, $"{(i == 0 ? "" : " ")}{px} {py}");
                }
            }

            Finish();

            void Finish()
            {
                if (placed.Length > 0)
                {
                    double edge = ink.Width / 2;
                    Drawings.Add(new Drawing(Depth, layer, ink, placed.ToString(), left - edge, top - edge, right + edge, bottom + edge));
                    _ = placed.Clear();
                    (left, top, right, bottom) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
                }
            }
        }
    }

    private sealed record Ink(string Color, bool IsFilled, double Width, double Alpha);

    private sealed record Drawing(Depth Depth, Layer Layer, Ink Ink, string Path, double Left, double Top, double Right, double Bottom)
    {
        public bool Touches(Drawing other)
        {
            return Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;
        }
    }

    // ---- Tools ----

    private static string Disc(double x, double y, double radius)
    {
        double round = radius * 4 / 3;
        return $"M{x - radius} {y}C{x - radius} {y - round} {x + radius} {y - round} {x + radius} {y}C{x + radius} {y + round} {x - radius} {y + round} {x - radius} {y}Z";
    }

    private static void Glow(Slide slide, double x, double y, double radius, string color, double strength)
    {
        VectorShape glow = slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(x - radius, y - radius, 2 * radius, 2 * radius));
        var center = new RelativeRect(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50));
        glow.Name = "Glow";
        glow.Format.Line = new LineProperties { Fill = Fill.None };
        glow.Format.Fill = Fill.PathGradient(PathShadeKind.Circle, center, new GradientStop(Ratio.Zero, ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(strength))), new GradientStop(Ratio.FromPercent(45), ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(strength * 0.3))), new GradientStop(Ratio.One, ColorSpec.FromHex(color).WithAlpha(Ratio.Zero)));
    }

    private static double Between(double from, double to, double part)
    {
        return from + ((to - from) * part);
    }

    private static string Mix(string from, string to, double part)
    {
        return string.Concat(Enumerable.Range(0, 3).Select(i => $"{(int)Math.Round(Between(Convert.ToInt32(from.Substring(i * 2, 2), 16), Convert.ToInt32(to.Substring(i * 2, 2), 16), Math.Clamp(part, 0, 1))):X2}"));
    }

    private static SolidFill Solid(string color, double alpha = 1)
    {
        return Fill.Solid(ColorSpec.FromHex(color).WithAlpha(Ratio.FromFraction(alpha)));
    }

    private static Length Points(double value)
    {
        return Length.FromPoints(value);
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new(Points(x), Points(y), Points(width), Points(height));
    }
}
