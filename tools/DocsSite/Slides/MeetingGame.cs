// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.DocsSite.Slides;

/// <summary>
/// "Escape the meeting": a game to point and click that is nothing but a deck. A deck has no variables, so what the player knows or has done is the slide that he is on. There are two kinds of places to click:
/// <see cref="Stage.Go"/> leads to another slide, and <see cref="Stage.Click"/> plays effects on the same one. Nothing else goes on by a click, and every slide has a way out.
/// </summary>
internal static class MeetingGame
{
    /// <summary>The alternative text of the first slide.</summary>
    public const string Picture = "The start of a game: the words Escape the meeting, a clock whose hands turn, three people asleep at a table, and a button that says Sit down.";

    // Things to click have warm colors, and the room around them has cold ones.
    private const string Ink = "1B1740";
    private const string Night = "2C2668";
    private const string Wall = "7A86F7";
    private const string Floor = "4C54C4";
    private const string Sky = "B9C4FF";
    private const string Paper = "FFF5E1";
    private const string Sun = "FFC933";
    private const string Coral = "FF5D4D";
    private const string Mint = "26C6A0";
    private const string Leaf = "128A70";
    private const string Light = "FFD0AE";
    private const string Dark = "A65E3C";

    // The slides in their order. The text is the title of the slide, and stands below the picture.
    private static readonly Scene[] s_scenes =
    [
        new("Start", "A game for one mouse. Click on things.", TransitionKind.Fade, null, Start),
        new("Room", "Slide 47 of 112. It is hour three. Find a way out.", TransitionKind.Fade, null, Room),
        new("Ledge", "The pigeons have a meeting too. You are now in it.", TransitionKind.Push, new SideDirectionOptions(SideDirection.Right), Ledge),
        new("Question", "You raise your hand. This was a mistake.", TransitionKind.Zoom, new InOutOptions(InOutDirection.In), Question),
        new("Duct", "The air duct. Dark, dusty, still better.", TransitionKind.Push, new SideDirectionOptions(SideDirection.Down), Duct),
        new("Other", "You fall into a meeting. It is not even yours.", TransitionKind.Push, new SideDirectionOptions(SideDirection.Up), Other),
        new("Door", "The door wants a code of two digits.", TransitionKind.Zoom, new InOutOptions(InOutDirection.In), stage => Keypad(stage, "", 4, "Door4")),
        new("Door4", "A green light! One more digit.", TransitionKind.Cut, null, stage => Keypad(stage, "4", 7, "Hall")),
        new("Hall", "You are out! But someone with a laptop is coming.", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out), Hall),
        new("Elevator", "The boss of your boss. There is no other elevator.", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out), Elevator),
        new("Promoted", "Ending 1 of 2: You did so well that you now lead the meeting.", TransitionKind.Circle, null, Promoted),
        new("Free", "Ending 2 of 2: Fresh air, a bench, a sandwich. You did it.", TransitionKind.Fade, null, Free),
    ];

    public static Presentation Build()
    {
        Presentation deck = SlideGallery.NewDeck();

        // In a kiosk show only the links move PowerPoint on: no key and no wheel jumps over a puzzle.
        deck.SlideShow.Mode = SlideShowMode.Kiosk;
        SlideLayout layout = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.TitleOnly);
        Dictionary<string, Slide> slides = s_scenes.ToDictionary(static scene => scene.Name, _ => deck.Slides.Add(layout));
        foreach (Scene scene in s_scenes)
        {
            Slide slide = slides[scene.Name];
            SlideTransition transition = slide.GetOrCreateTransition();
            transition.Set(scene.Transition, scene.Options);
            transition.Duration = TimeSpan.FromMilliseconds(600);
            transition.AdvanceOnClick = false;
            var stage = new Stage(slide, slides);
            scene.Draw(stage);
            stage.Caption(scene.Text);
        }

        return deck;
    }

    // ---- The slides ----

    private static void Start(Stage stage)
    {
        stage.Back(Wall);
        _ = stage.Text(64, 56, 760, 260, "Escape\nthe meeting", 118, Paper);
        stage.Button(70, 330, 260, "Sit down", "Room");

        _ = stage.Disc(1040, 200, 166, Ink);
        _ = stage.Disc(1040, 200, 143, Paper);
        for (int hour = 0; hour < 12; hour++)
        {
            (double sin, double cos) = Math.SinCos(hour * Math.PI / 6);
            _ = stage.Disc(1040 + (118 * sin), 200 - (118 * cos), hour % 3 == 0 ? 11 : 6, Ink);
        }

        // A shape turns around the middle of its frame, so the frame of a hand is twice as long as the hand.
        stage.Idle.Turn(stage.Draw(940, 100, 200, 200, "M100 104 L100 34", Ink, line: 16), 0, 36, 360, Loop.Round);
        stage.Idle.Turn(stage.Draw(920, 80, 240, 240, "M120 126 L120 14", Coral, line: 10), 0, 3, 360, Loop.Round);
        _ = stage.Disc(1040, 200, 14, Ink);

        Sleepers(stage, 400, 420);
        _ = stage.Box(0, 560, 1280, 68, Night);
    }

    private static void Sleepers(Stage stage, double x, double y)
    {
        (string Shirt, string Skin, string Hair)[] people = [(Mint, Dark, Ink), (Paper, Light, Coral), (Sun, Light, Ink)];
        for (int i = 0; i < people.Length; i++)
        {
            Shape person = stage.Person(x + (i * 200), y, people[i].Shirt, people[i].Skin, people[i].Hair, Mood.Asleep);
            stage.Idle.Move(person, i * 0.4, 1.6, (0, 9), Loop.Swing);
            stage.Snore(x + 112 + (i * 200), y - 24, i * 0.7);
        }
    }

    private static void Room(Stage stage)
    {
        stage.Back(Wall);
        _ = stage.Box(0, 490, 1280, 138, Floor);

        // The window, with a pigeon that looks in.
        _ = stage.Box(36, 56, 204, 210, Paper, 10);
        _ = stage.Box(50, 70, 176, 182, Sky);
        stage.Idle.Move(stage.Cloud(62, 84, 0.5), 0, 5, (60, 0), Loop.Swing);
        stage.Idle.Move(stage.Pigeon(104, 168, 0.8), 1, 0.4, (0, 7), Loop.Swing);
        _ = stage.Box(26, 252, 224, 20, Paper, 6);
        stage.Go(30, 50, 216, 222, "The window", "Ledge");

        // The screen that never ends. A click goes on, but not for long.
        _ = stage.Box(296, 40, 470, 290, Ink, 14);
        _ = stage.Box(310, 54, 442, 262, Paper);
        _ = stage.Text(326, 62, 300, 60, "Synergy", 44, Ink);
        _ = stage.Draw(336, 130, 390, 120, "M0 110 L70 60 L130 84 L210 20 L270 70 L330 40 L380 100", Coral, line: 12);
        _ = stage.Text(500, 258, 242, 54, "47 / 112", 38, Ink, ParagraphAlignment.Right);
        Shape questions = stage.Group(stage.Box(310, 54, 442, 262, Mint), stage.Text(320, 96, 422, 70, "Any questions?", 50, Ink, ParagraphAlignment.Center), stage.Text(500, 258, 242, 54, "48 / 112", 38, Ink, ParagraphAlignment.Right));
        Shape update = stage.Group(stage.Box(310, 54, 442, 262, Night), stage.Text(320, 120, 422, 120, "Update 3%\nDo not breathe", 44, Paper, ParagraphAlignment.Center));

        // The vent has only one screw left.
        _ = stage.Box(918, 44, 130, 80, Ink, 8);
        Shape vent = stage.Group(stage.Box(918, 44, 130, 80, Sun, 8), stage.Draw(936, 62, 94, 44, "M0 2 L94 2 M0 22 L94 22 M0 42 L94 42", Ink, line: 7));
        stage.Idle.Turn(vent, 0.5, 0.7, 5, Loop.Swing);
        stage.Go(908, 34, 150, 100, "The air vent", "Duct");

        // The speaker.
        stage.Idle.Turn(stage.Draw(666, 150, 340, 340, "M170 170 L40 64", Ink, line: 10), 0, 1.1, -14, Loop.Swing);
        _ = stage.Person(790, 214, Coral, Light, Ink, Mood.Talking, 1.15);
        _ = stage.Draw(776, 442, 176, 186, "M0 0 L176 0 L176 26 L150 26 L150 186 L26 186 L26 26 L0 26 Z", Night);
        stage.Go(780, 206, 168, 404, "The speaker. Raise your hand?", "Question");

        // The coffee machine.
        _ = stage.Box(952, 470, 128, 130, Night, 6);
        Shape stream = stage.Box(1009, 400, 10, 50, Dark);
        Shape machine = stage.Group(stage.Draw(960, 330, 112, 140, "M8 0 L104 0 Q112 0 112 8 L112 140 L0 140 L0 8 Q0 0 8 0 Z M24 58 L24 122 L88 122 L88 58 Z", Coral), stage.Disc(984, 356, 8, Sun), stage.Disc(1010, 356, 8, Paper));
        Shape cup = stage.Draw(994, 428, 50, 26, "M0 0 L36 0 L36 4 C52 2 52 20 33 18 L30 26 L6 26 Z", Paper);
        for (int i = 0; i < 2; i++)
        {
            stage.Idle.Move(stage.Draw(984 + (i * 34), 282, 20, 44, "M10 44 C-6 30 26 16 10 0", Paper, line: 6), i * 0.6, 1.3, (0, -12), Loop.Swing);
        }

        // The door.
        _ = stage.Box(1096, 120, 164, 440, Ink, 8);
        _ = stage.Box(1108, 132, 140, 428, Sun);
        _ = stage.Box(1124, 300, 40, 64, Ink, 6);
        _ = stage.Disc(1144, 316, 7, Night);
        stage.Idle.Blink(stage.Disc(1144, 316, 7, Coral), 0, 0.7);
        _ = stage.Box(1122, 382, 44, 14, Ink, 7);
        _ = stage.Sign(1122, 156, 112, 54, "EXIT", 34, Mint, Ink);
        stage.Go(1092, 116, 172, 446, "The door", "Door");

        // The table and the others.
        Shape sleeper = stage.Person(326, 386, Mint, Dark, Ink, Mood.Asleep);
        Shape awake = stage.Person(326, 350, Mint, Dark, Ink, Mood.Talking);
        stage.Snore(446, 384, 0);
        stage.Idle.Move(stage.Person(560, 360, Sky, Light, Night, Mood.Bored), 0.3, 0.9, (0, 10), Loop.Swing);
        _ = stage.Draw(270, 520, 670, 108, "M50 0 L620 0 L670 108 L0 108 Z", Ink);
        _ = stage.Draw(480, 524, 110, 44, "M12 0 L98 0 L110 44 L0 44 Z", Paper);

        // The plant, and what somebody hid in it.
        Shape leaves = stage.Draw(56, 330, 170, 190, "M85 190 C60 120 10 110 0 60 C50 60 80 100 85 150 C70 90 60 40 85 0 C112 40 104 90 88 150 C94 100 120 62 170 64 C160 112 110 120 85 190 Z", Mint);
        _ = stage.Draw(92, 510, 98, 104, "M0 0 L98 0 L98 22 L90 22 L80 104 L18 104 L8 22 L0 22 Z", Coral);
        stage.Idle.Turn(stage.Draw(6, 250, 270, 270, "M135 268 C150 200 190 170 236 160 C226 214 186 236 135 268 Z", Leaf), 0, 1.4, 6, Loop.Swing);
        Shape leaf = stage.Draw(200, 560, 60, 36, "M0 18 C16 -4 44 -4 60 18 C44 40 16 40 0 18 Z", Leaf);
        Shape note = stage.Note(24, 486, 276, 128, "Door code = slide number. New slide, new code.");

        Shape agree = stage.Say(296, 226, 230, 88, "I agree!", 400, 366);
        Shape hint = stage.Say(296, 200, 330, 118, "The plant... knows the code...", 400, 366);
        Shape sorry = stage.Say(560, 336, 236, 70, "Oops. Back.", 820, 300);
        Shape decaf = stage.Say(1010, 214, 240, 82, "Decaf only.", 1024, 346);
        Shape milk = stage.Say(1000, 180, 260, 116, "Error 7: too much hope.", 1024, 346);

        stage.Click(56, 310, 190, 306, "The plant",
            cue =>
            {
                cue.Shake(leaves, 0);
                cue.Show(note, 0.4);
                cue.Move(note, 0.4, 0.7, (0, 0), from: (30, -200));
            },
            cue =>
            {
                cue.Shake(leaves, 0);
                cue.Show(leaf, 0.3);
                cue.Move(leaf, 0.3, 1.4, (0, 0), from: (-60, -170));
            });
        stage.Click(310, 344, 170, 170, "The colleague who sleeps", cue => Wake(cue, agree, 1.8), cue => Wake(cue, hint, 3.4));
        stage.Click(296, 40, 470, 290, "The screen",
            cue =>
            {
                cue.Flicker(questions, 0, 2.2);
                cue.Say(sorry, 1.7, 1.8);
            },
            cue => cue.Flicker(update, 0, 2.4));
        stage.Click(948, 280, 136, 320, "The coffee machine",
            cue =>
            {
                cue.Shake(machine, 0);
                cue.Shake(cup, 0);
                cue.Pour(stream, 0.6, 1.2);
                cue.Say(decaf, 1.6, 2);
            },
            cue =>
            {
                cue.Shake(machine, 0);
                cue.Shake(cup, 0);
                cue.Say(milk, 0.5, 2.6);
            });

        void Wake(Cues cue, Shape words, double seconds)
        {
            cue.Hide(sleeper, 0);
            cue.Show(awake, 0);
            cue.Say(words, 0.1, seconds);
            cue.Hide(awake, seconds + 0.3);
            cue.Show(sleeper, seconds + 0.3);
        }
    }

    private static void Ledge(Stage stage)
    {
        stage.Back(Sky);
        stage.Idle.Move(stage.Cloud(360, 60, 1.1), 0, 8, (120, 0), Loop.Swing);
        stage.Idle.Move(stage.Cloud(900, 120, 0.8), 0, 6, (-90, 0), Loop.Swing);
        _ = stage.Draw(0, 300, 1280, 330, "M0 330 L0 120 L120 120 L120 60 L240 60 L240 170 L420 170 L420 20 L540 20 L540 150 L700 150 L700 90 L860 90 L860 190 L1010 190 L1010 40 L1150 40 L1150 130 L1280 130 L1280 330 Z", Wall);

        // The window that you came from.
        _ = stage.Box(0, 90, 270, 420, Night);
        _ = stage.Box(26, 116, 218, 370, Sun);
        _ = stage.Person(60, 290, Coral, Light, Ink, Mood.Talking);
        _ = stage.Box(0, 486, 1280, 142, Night);
        _ = stage.Box(0, 486, 1280, 18, Paper);
        stage.Button(30, 520, 270, "Climb back in", "Room");
        stage.Go(26, 116, 218, 370, "The window of your meeting room", "Room");

        // The agenda is bread.
        _ = stage.Draw(1010, 170, 230, 330, "M40 220 L10 330 M190 220 L220 330", Ink, line: 12);
        _ = stage.Box(1000, 150, 250, 260, Ink, 10);
        _ = stage.Box(1012, 162, 226, 236, Paper);
        _ = stage.Text(1012, 170, 226, 60, "Bread", 46, Ink, ParagraphAlignment.Center);
        _ = stage.Draw(1040, 250, 170, 120, "M0 10 L50 40 L90 30 L160 110", Coral, line: 12);

        Shape[] pigeons = [.. Enumerable.Range(0, 4).Select(i => stage.Pigeon(370 + (i * 155), 380, 1.6))];
        for (int i = 0; i < pigeons.Length; i++)
        {
            stage.Idle.Move(pigeons[i], i * 0.35, i == 3 ? 0.35 : 0.8, (0, i == 3 ? 16 : 8), Loop.Swing);
        }

        Shape late = stage.Say(560, 220, 360, 120, "You are late. Please take a seat.", 890, 400);
        stage.Idle.Say(late, 0.8);
        Shape coo = stage.Say(326, 264, 180, 82, "Coo.", 440, 400);
        Shape translated = stage.Say(286, 228, 262, 118, "Coo!\n(That is a no.)", 440, 400);
        stage.Click(360, 370, 440, 116, "The pigeons", cue => cue.Say(coo, 0, 1.8), cue => cue.Say(translated, 0, 2.6));
    }

    private static void Question(Stage stage)
    {
        stage.Back(Floor);
        stage.Idle.Turn(stage.Draw(-310, -520, 1500, 1500, "M750 750 L650 0 L850 0 Z M750 750 L1500 650 L1500 850 Z M750 750 L650 1500 L850 1500 Z M750 750 L0 650 L0 850 Z M750 750 L1210 150 L1350 290 Z M750 750 L1350 1210 L1210 1350 Z M750 750 L290 1350 L150 1210 Z M750 750 L150 290 L290 150 Z", "5A62D6"), 0, 40, 360, Loop.Round);
        _ = stage.Person(250, 120, Coral, Light, Ink, Mood.Talking, 2.5);
        stage.Idle.Say(stage.Say(680, 44, 530, 150, "Great question!\nLet us go back to slide 1.", 540, 290), 0.4);

        // The number runs back.
        int[] numbers = [47, 31, 18, 6, 1];
        for (int i = 0; i < numbers.Length; i++)
        {
            Shape number = stage.Sign(690, 262, 220, 160, $"{numbers[i]}", 96, Ink, Paper);
            if (i > 0)
            {
                stage.Idle.Show(number, 1.2 + (i * 0.4));
            }

            if (i < numbers.Length - 1)
            {
                stage.Idle.Hide(number, 1.6 + (i * 0.4));
            }
        }

        // Everybody looks at you.
        _ = stage.Draw(0, 500, 1280, 128, "M0 128 L0 70 C40 10 130 10 170 70 C210 0 300 0 340 70 C390 14 470 14 510 70 C560 4 640 4 690 70 C730 16 810 16 850 70 C900 0 980 0 1030 70 C1070 14 1150 14 1190 70 C1220 40 1250 34 1280 40 L1280 128 Z", Ink);
        for (int i = 0; i < 6; i++)
        {
            Shape eyes = stage.Group(stage.Disc(66 + (i * 173), 566, 13, Paper), stage.Disc(106 + (i * 173), 566, 13, Paper), stage.Disc(66 + (i * 173), 561, 6, Ink), stage.Disc(106 + (i * 173), 561, 6, Ink));
            stage.Idle.Move(eyes, i * 0.3, 0.8, (0, -5), Loop.Swing);
        }

        stage.Button(950, 260, 280, "Sorry. Go on.", "Room");
        stage.Button(950, 350, 280, "I have an idea!", "Promoted");
    }

    private static void Duct(Stage stage)
    {
        stage.Back(Ink);
        string[] rings = ["241E55", Night, "3A3384", "48409E"];
        for (int i = 0; i < rings.Length; i++)
        {
            _ = stage.Box(120 + (i * 110), 30 + (i * 62), 1040 - (i * 220), 568 - (i * 124), rings[i], 16);
        }

        // Two ways out.
        _ = stage.Draw(0, 190, 210, 360, "M0 0 L210 60 L210 300 L0 360 Z", Sun);
        _ = stage.Draw(1070, 190, 210, 360, "M210 0 L0 60 L0 300 L210 360 Z", Mint);
        stage.Idle.Blink(stage.Draw(0, 190, 210, 360, "M0 0 L210 60 L210 300 L0 360 Z", Coral), 0, 1.6);
        _ = stage.Text(0, 296, 200, 150, "Smells\nof old\ncoffee", 36, Ink, ParagraphAlignment.Center);
        _ = stage.Text(1080, 296, 200, 150, "You\nhear\nvoices", 36, Ink, ParagraphAlignment.Center);
        stage.Go(0, 190, 210, 360, "To the smell of coffee", "Room");
        stage.Go(1070, 190, 210, 360, "To the voices", "Other");

        // Somebody lives here.
        Shape eyes = stage.Group(stage.Disc(608, 320, 24, Paper), stage.Disc(672, 320, 24, Paper), stage.Disc(612, 322, 10, Ink), stage.Disc(668, 322, 10, Ink));
        stage.Idle.Move(eyes, 0.5, 1.4, (18, 0), Loop.Swing);
        Shape[] words = [stage.Say(440, 96, 400, 130, "I came in for five minutes. In 2019.", 640, 290), stage.Say(440, 96, 400, 130, "The code? They all look at it all day.", 640, 290), stage.Say(440, 96, 400, 130, "Do you have a sandwich?", 640, 290)];
        stage.Click(560, 270, 160, 100, "Two eyes in the dark", [.. words.Select(static word => (Action<Cues>)(cue => cue.Say(word, 0, 3)))]);
        stage.Idle.Move(stage.Draw(520, 556, 110, 44, "M0 36 C4 24 14 16 24 14 C24 2 38 2 40 10 C62 6 76 20 78 34 C92 36 100 28 106 16 L110 19 C104 36 94 44 78 42 L4 42 Z", Sky), 1, 3, (180, 0), Loop.Swing);
    }

    private static void Other(Stage stage)
    {
        stage.Back(Mint);
        _ = stage.Box(0, 490, 1280, 138, Leaf);
        _ = stage.Box(420, 40, 520, 280, Ink, 14);
        _ = stage.Box(434, 54, 492, 252, Paper);
        _ = stage.Text(434, 80, 492, 130, "Why we have\nmeetings", 52, Ink, ParagraphAlignment.Center);
        _ = stage.Text(620, 244, 290, 56, "3 / 400", 40, Ink, ParagraphAlignment.Right);
        _ = stage.Draw(120, 0, 170, 90, "M0 0 L170 0 L150 90 L20 90 Z", Ink);
        stage.Idle.Turn(stage.Draw(60, -60, 290, 290, "M100 150 L190 150 L214 240 L90 226 Z", Sun), 0, 1, 7, Loop.Swing);
        stage.Go(100, 0, 220, 190, "The hole in the ceiling", "Duct");

        // They all look like you.
        for (int i = 0; i < 4; i++)
        {
            stage.Idle.Move(stage.Person(330 + (i * 170), 356, Paper, Light, Coral, i == 1 ? Mood.Talking : Mood.Bored), 0, 0.7, (0, 10), Loop.Swing);
        }

        _ = stage.Draw(250, 520, 820, 108, "M50 0 L770 0 L820 108 L0 108 Z", Ink);
        stage.Idle.Say(stage.Say(40, 220, 350, 126, "Welcome! For you we start again.", 540, 412), 0.6);
        _ = stage.Box(1086, 120, 164, 440, Ink, 8);
        _ = stage.Box(1098, 132, 140, 428, Sun);
        _ = stage.Text(1098, 170, 140, 150, "To your\nown\nmeeting", 32, Ink, ParagraphAlignment.Center);
        _ = stage.Disc(1120, 360, 11, Ink);
        stage.Go(1082, 116, 172, 446, "The door to your own meeting", "Room");
    }

    // A right key leads to a slide where it is typed; every other key only makes noise.
    private static void Keypad(Stage stage, string typed, int right, string next)
    {
        stage.Back(Sun);
        _ = stage.Draw(0, 0, 1280, 628, "M0 0 L36 0 L36 628 L0 628 Z M1244 0 L1280 0 L1280 628 L1244 628 Z", Ink);
        _ = stage.Box(420, 24, 440, 584, Ink, 26);
        _ = stage.Box(452, 54, 376, 100, Night, 12);
        for (int i = 0; i < typed.Length; i++)
        {
            _ = stage.Sign(480 + (i * 80), 58, 80, 92, $"{typed[i]}", 72, Night, Mint);
        }

        for (int i = typed.Length; i < 2; i++)
        {
            Shape line = stage.Box(494 + (i * 80), 130, 52, 9, Paper);
            if (i == typed.Length)
            {
                stage.Idle.Blink(line, 0, 0.5);
            }
        }

        _ = stage.Disc(784, 104, 17, typed.Length > 0 ? Mint : Floor);
        Shape red = stage.Disc(784, 104, 17, Coral);
        Shape no = stage.Sign(460, 58, 290, 92, "Nope.", 60, Night, Coral);
        for (int i = 0; i < 10; i++)
        {
            int digit = (i + 1) % 10;
            double x = 452 + ((digit == 0 ? 1 : i % 3) * 132);
            double y = 176 + (i / 3 * 106);
            Shape key = stage.Sign(x, y, 112, 92, $"{digit}", 58, Paper, Ink);
            if (digit == right)
            {
                stage.Go(x, y, 112, 92, $"{digit}", next);
                continue;
            }

            stage.Click(x, y, 112, 92, $"{digit}", cue =>
            {
                cue.Shake(key, 0);
                cue.Flash(red, 0, 1);
                cue.Flash(no, 0, 1);
            });
        }

        _ = stage.Note(76, 90, 306, 170, "Never write the code on a note! It is in the plant.");
        stage.Button(64, 510, 330, "Back to your chair", "Room");
        Shape handle = stage.Draw(930, 300, 250, 120, "M30 0 L80 0 L80 34 L220 34 Q246 34 246 60 Q246 86 220 86 L80 86 L80 120 L30 120 Z", Ink);
        Shape locked = stage.Say(910, 140, 280, 82, "Still closed.", 1050, 300);
        stage.Click(920, 290, 270, 140, "The handle", cue =>
        {
            cue.Shake(handle, 0);
            cue.Say(locked, 0.3, 2);
        });
    }

    private static void Hall(Stage stage)
    {
        stage.Back(Wall);
        _ = stage.Draw(0, 0, 1280, 628, "M0 628 L430 400 L850 400 L1280 628 Z", Floor);
        _ = stage.Draw(0, 0, 1280, 628, "M0 0 L430 130 L850 130 L1280 0 Z", Sky);
        _ = stage.Box(430, 130, 420, 270, Night);
        stage.Idle.Move(stage.Box(596, 380, 32, 96, Ink, 8), 0, 0.3, (0, -14), Loop.Swing);
        stage.Idle.Move(stage.Box(640, 366, 32, 96, Ink, 8), 0, 0.3, (0, 14), Loop.Swing);
        stage.Idle.Move(stage.Group(stage.Person(560, 200, Sun, Dark, Ink, Mood.Talking), stage.Draw(576, 340, 118, 44, "M14 0 L104 0 L118 44 L0 44 Z", Paper)), 0, 0.3, (0, 7), Loop.Swing);
        stage.Idle.Say(stage.Say(446, 40, 388, 112, "Do you have two minutes?", 650, 214), 1.2);

        // The elevator is full of voices.
        _ = stage.Draw(60, 60, 270, 540, "M0 0 L270 60 L270 420 L0 540 Z", Ink);
        _ = stage.Draw(80, 96, 112, 474, "M0 0 L112 24 L112 424 L0 474 Z", Coral);
        _ = stage.Draw(200, 122, 112, 394, "M0 0 L112 24 L112 344 L0 394 Z", Coral);
        stage.Idle.Blink(stage.Draw(188, 120, 14, 398, "M0 0 L14 3 L14 392 L0 398 Z", Sun), 0, 0.8);
        stage.Go(56, 60, 278, 540, "The elevator", "Elevator");
        _ = stage.Sign(110, 14, 190, 64, "Elevator", 38, Coral, Ink);

        // The stairs are work.
        _ = stage.Draw(950, 60, 270, 540, "M270 0 L0 60 L0 420 L270 540 Z", Ink);
        _ = stage.Draw(966, 230, 238, 330, "M0 230 L0 190 L60 190 L60 140 L120 140 L120 90 L180 90 L180 40 L238 40 L238 330 Z", Sun);
        Shape sign = stage.Sign(1010, 14, 150, 64, "Stairs", 38, Sun, Ink);
        stage.Idle.Turn(sign, 0, 0.9, 5, Loop.Swing);
        stage.Go(946, 60, 278, 540, "The stairs", "Free");

        // A fifth thing that only wants attention.
        _ = stage.Box(772, 370, 60, 90, Paper, 6);
        _ = stage.Box(778, 296, 48, 76, Sky, 12);
        Shape bubble = stage.Disc(802, 350, 9, Paper);
        Shape glug = stage.Say(700, 196, 170, 80, "Glug.", 800, 300);
        stage.Click(762, 286, 82, 180, "The water", cue =>
        {
            cue.Flash(bubble, 0, 0.9);
            cue.Move(bubble, 0, 0.9, (0, -44));
            cue.Say(glug, 0.3, 1.6);
        });
    }

    private static void Elevator(Stage stage)
    {
        stage.Back(Night);
        _ = stage.Box(250, 0, 780, 628, Sky);
        _ = stage.Box(250, 520, 780, 108, Floor);
        _ = stage.Box(560, 16, 160, 66, Ink, 10);
        stage.Idle.Move(stage.Draw(616, 36, 48, 34, "M0 34 L24 0 L48 34 Z", Coral), 0, 0.6, (0, -9), Loop.Swing);
        stage.Idle.Move(stage.Person(480, 190, Coral, Dark, Ink, Mood.Talking, 2), 0, 1.4, (0, 8), Loop.Swing);
        _ = stage.Draw(250, 0, 780, 628, "M0 0 L46 0 L46 628 L0 628 Z M734 0 L780 0 L780 628 L734 628 Z", Ink);
        stage.Idle.Say(stage.Say(770, 110, 440, 160, "Going up?\nLike your career!\nI have a job for you.", 690, 330), 0.6);
        Shape joke = stage.Say(60, 120, 370, 120, "Ha ha!\nSo that is a yes.", 570, 330);
        stage.Pill(60, 500, 330, "No, thank you");
        stage.Click(60, 500, 330, 72, "No, thank you", cue => cue.Say(joke, 0, 3));
        stage.Button(890, 500, 330, "Yes, of course", "Promoted");
        stage.Button(60, 410, 330, "Jump out", "Hall");
    }

    private static void Promoted(Stage stage)
    {
        stage.Back(Sun);
        string[] colors = [Coral, Mint, Floor, Paper];
        for (int i = 0; i < 16; i++)
        {
            double x = 30 + (i * 397 % 1220);
            Shape paper = stage.Box(x, -40, 20, 32, colors[i % colors.Length]);
            stage.Idle.Move(paper, i * 0.23, 3 + (i % 3), (30 - (i % 4 * 20), 660), Loop.Round);
        }

        _ = stage.Text(60, 50, 760, 130, "Promoted!", 118, Ink);
        _ = stage.Text(66, 190, 640, 150, "Your first slide is ready.\nIt is slide 1 of 224.", 42, Ink);
        stage.Button(70, 380, 360, "Start the meeting", "Room");
        stage.Button(70, 474, 360, "Play again", "Start");

        Shape you = stage.Group(
            stage.Person(870, 150, Paper, Light, Coral, Mood.Bored, 2),
            stage.Draw(928, 78, 184, 90, "M0 90 L0 10 L46 50 L92 0 L138 50 L184 10 L184 90 Z", Floor));
        stage.Idle.Move(you, 0, 1.2, (0, 10), Loop.Swing);
        _ = stage.Draw(810, 480, 420, 148, "M40 0 L380 0 L420 148 L0 148 Z", Ink);
        _ = stage.Text(810, 516, 420, 80, "Team lead", 52, Paper, ParagraphAlignment.Center);
    }

    private static void Free(Stage stage)
    {
        stage.Back(Sky);
        stage.Idle.Turn(stage.Draw(880, -120, 460, 460, "M230 0 L254 110 L206 110 Z M460 230 L350 254 L350 206 Z M230 460 L206 350 L254 350 Z M0 230 L110 206 L110 254 Z M393 67 L332 162 L298 128 Z M393 393 L298 332 L332 298 Z M67 393 L128 298 L162 332 Z M67 67 L162 128 L128 162 Z", Sun), 0, 14, 360, Loop.Round);
        _ = stage.Disc(1110, 110, 98, Sun);
        stage.Idle.Move(stage.Cloud(620, 60, 1.2), 0, 7, (150, 0), Loop.Swing);
        _ = stage.Draw(0, 380, 1280, 248, "M0 100 C200 0 420 0 640 70 C860 140 1080 40 1280 60 L1280 248 L0 248 Z", Mint);
        _ = stage.Draw(0, 500, 1280, 128, "M0 40 C300 -20 700 60 1280 10 L1280 128 L0 128 Z", Leaf);
        _ = stage.Text(60, 40, 560, 170, "Free!", 150, Ink);
        stage.Button(70, 240, 260, "Play again", "Start");

        // The bench, the sandwich, and a pigeon with an interest in it.
        _ = stage.Draw(560, 380, 420, 220, "M0 20 L420 20 M0 70 L420 70 M0 130 L420 130 M50 130 L50 220 M370 130 L370 220", Night, line: 18);
        stage.Idle.Move(stage.Person(670, 256, Paper, Light, Coral, Mood.Happy, 1.2), 0, 1.5, (0, 5), Loop.Swing);
        _ = stage.Box(560, 500, 420, 20, Night, 8);
        _ = stage.Draw(690, 500, 140, 120, "M0 0 L140 0 L140 120 L96 120 L96 44 L44 44 L44 120 L0 120 Z", Ink);
        _ = stage.Draw(800, 446, 86, 42, "M0 20 Q43 -20 86 20 L86 26 L0 26 Z M0 32 L86 32 L86 42 L0 42 Z", Sun);
        stage.Idle.Move(stage.Pigeon(1040, 480, 1.3), 0, 0.4, (-14, 0), Loop.Swing);

        // The phone.
        Shape phone = stage.Group(stage.Box(590, 440, 44, 62, Ink, 8), stage.Box(596, 448, 32, 42, Coral, 3));
        stage.Idle.Blink(stage.Draw(570, 414, 84, 30, "M8 24 L0 6 M42 18 L42 0 M76 24 L84 6", Coral, line: 7), 0.5, 0.4);
        Shape[] mails = [stage.Say(230, 330, 330, 118, "1 new mail: What you missed.", 600, 460), stage.Say(230, 330, 330, 118, "It has two lines. That was all.", 600, 460), stage.Say(230, 330, 330, 118, "P.S. Same time tomorrow!", 600, 460)];
        stage.Click(566, 410, 92, 100, "The phone", [.. mails.Select(mail => (Action<Cues>)(cue =>
        {
            cue.Shake(phone, 0);
            cue.Say(mail, 0.3, 3);
        }))]);
    }

    // ---- What the slides are made of ----

    private sealed record Scene(string Name, string Text, TransitionKind Transition, TransitionOptions? Options, Action<Stage> Draw);

    private enum Mood
    {
        Asleep,
        Bored,
        Talking,
        Happy,
    }

    private enum Loop
    {
        None,
        Swing,
        Round,
    }

    /// <summary>A slide, in pixels of 1280 by 720.</summary>
    private sealed class Stage(Slide slide, IReadOnlyDictionary<string, Slide> slides)
    {
        /// <summary>What moves by itself.</summary>
        public Cues Idle { get; } = new(slide.GetOrCreateTiming().MainSequence, EffectTrigger.WithPrevious);

        // ---- Places to click ----

        /// <summary>A place that leads to another slide. It is a shape of its own that nobody sees, so what is below it can move.</summary>
        public void Go(double x, double y, double width, double height, string name, string target)
        {
            HotSpot(x, y, width, height, name).ClickAction = Hyperlink.ToSlide(slides[target]);
        }

        /// <summary>A place that plays effects: those of the first click, then those of the second, and then again from the start.</summary>
        public void Click(double x, double y, double width, double height, string name, params Action<Cues>[] clicks)
        {
            InteractiveSequence sequence = slide.GetOrCreateTiming().AddInteractiveSequence(HotSpot(x, y, width, height, name));
            foreach (Action<Cues> click in clicks)
            {
                click(new Cues(sequence, EffectTrigger.OnClick));
            }
        }

        public void Button(double x, double y, double width, string text, string target)
        {
            Pill(x, y, width, text);
            Go(x, y, width, 72, text, target);
        }

        public void Pill(double x, double y, double width, string text)
        {
            _ = Box(x, y + 7, width, 72, Ink, 36);
            _ = Sign(x, y, width, 72, text, 34, Paper, Ink, 36);
        }

        // PowerPoint does not feel a shape without a fill, but it does feel one that nobody can see.
        private VectorShape HotSpot(double x, double y, double width, double height, string name)
        {
            VectorShape shape = Box(x, y, width, height, Paper);
            shape.Format.Fill = Fill.Solid(ColorSpec.FromHex(Paper).WithAlpha(Ratio.Zero));
            (shape.Name, shape.AltText, shape.IsDecorative) = (name, name, false);
            return shape;
        }

        // ---- Text ----

        public void Caption(string text)
        {
            VectorShape title = slide.Shapes.Shapes.OfType<VectorShape>().First();
            title.Transform = new DeclaredTransform(Point(0, 628), Box(0, 0, 1280, 92).Size, null, null, null);
            title.Format.Fill = Solid(Ink);
            Write(title, text, 36, Paper, ParagraphAlignment.Center);
            slide.Shapes.Shapes.BringToFront(title);
        }

        public VectorShape Text(double x, double y, double width, double height, string text, double size, string color, ParagraphAlignment alignment = ParagraphAlignment.Left)
        {
            VectorShape box = slide.Shapes.Shapes.AddTextBox(Box(x, y, width, height), text);
            Write(box, text, size, color, alignment);
            box.TextBody!.Properties.Anchor = TextAnchor.Top;
            return box;
        }

        /// <summary>A plate with a text in its middle.</summary>
        public VectorShape Sign(double x, double y, double width, double height, string text, double size, string color, string textColor, double radius = 12)
        {
            VectorShape sign = Box(x, y, width, height, color, radius);
            Write(sign, text, size, textColor, ParagraphAlignment.Center);
            return sign;
        }

        /// <summary>What somebody says. The bubble points to a place.</summary>
        public VectorShape Say(double x, double y, double width, double height, string text, double mouthX, double mouthY)
        {
            VectorShape bubble = Box(x, y, width, height, "FFFFFF");
            bubble.Geometry = PresetGeometry.Create(PresetShape.WedgeRoundRectangleCallout)
                .WithAdjustment("adj1", (long)(100_000 * (mouthX - x - (width / 2)) / width))
                .WithAdjustment("adj2", (long)(100_000 * (mouthY - y - (height / 2)) / height))
                .WithAdjustment("adj3", 25_000);
            Write(bubble, text, 34, Ink, ParagraphAlignment.Center);
            return bubble;
        }

        public VectorShape Note(double x, double y, double width, double height, string text)
        {
            VectorShape note = Sign(x, y, width, height, text, 30, Paper, Ink, 4);
            note.Format.Line = Line(Coral, 5);
            return note;
        }

        private static void Write(VectorShape shape, string text, double size, string color, ParagraphAlignment alignment)
        {
            shape.TextBody!.SetText(text);
            shape.TextBody.Properties.Anchor = TextAnchor.Center;
            shape.IsDecorative = false;
            foreach (Paragraph paragraph in shape.TextBody.Paragraphs)
            {
                paragraph.Properties.Alignment = alignment;
                paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(88));
                foreach (RunProperties run in paragraph.Runs.Select(static run => run.Properties))
                {
                    (run.Size, run.Bold, run.Fill) = (Pixels(size), true, Solid(color));
                }
            }
        }

        // ---- Shapes ----

        public void Back(string color)
        {
            slide.Background.SetFill(Solid(color));
        }

        public VectorShape Box(double x, double y, double width, double height, string color, double radius = 0)
        {
            VectorShape shape = Add(radius > 0 ? PresetShape.RoundRectangle : PresetShape.Rectangle, x, y, width, height, color);
            if (radius > 0)
            {
                shape.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)(100_000 * radius / Math.Min(width, height)));
            }

            return shape;
        }

        public VectorShape Disc(double x, double y, double radius, string color)
        {
            return Add(PresetShape.Ellipse, x - radius, y - radius, 2 * radius, 2 * radius, color);
        }

        /// <summary>A shape from the path data of SVG, in pixels of its frame; with a width it is a line.</summary>
        public VectorShape Draw(double x, double y, double width, double height, string path, string color, double scale = 1, double line = 0)
        {
            VectorShape shape = Add(PresetShape.Rectangle, x, y, width * scale, height * scale, color);
            shape.Geometry = CustomGeometry.FromSvgPathData(path, new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, width, height) });
            if (line > 0)
            {
                (shape.Format.Fill, shape.Format.Line) = (Fill.None, Line(color, line * scale));
            }

            return shape;
        }

        public ShapeGroup Group(params Shape[] parts)
        {
            return slide.Shapes.Group(parts);
        }

        private VectorShape Add(PresetShape form, double x, double y, double width, double height, string color)
        {
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(form, Box(x, y, width, height));
            (shape.Format.Fill, shape.Format.Line, shape.IsDecorative) = (Solid(color), new LineProperties { Fill = Fill.None }, true);
            return shape;
        }

        // ---- Who and what is in more than one slide ----

        public ShapeGroup Person(double x, double y, string shirt, string skin, string hair, Mood mood, double scale = 1)
        {
            (string eyes, string mouth) = mood switch
            {
                Mood.Asleep => ("M0 6 Q8 14 16 6 M32 6 Q40 14 48 6", "M20 32 L28 32"),
                Mood.Bored => ("M4 6 L14 6 M34 6 L44 6", "M14 32 L34 32"),
                Mood.Talking => ("M8 4 L8 9 M40 4 L40 9", "M16 28 Q24 44 32 28 Z"),
                _ => ("M0 9 Q8 0 16 9 M32 9 Q40 0 48 9", "M10 26 Q24 44 38 26"),
            };
            return Group(
                Draw(x, y + (98 * scale), 150, 120, "M0 120 C0 30 26 0 75 0 C124 0 150 30 150 120 Z", shirt, scale),
                Draw(x + (58 * scale), y + (76 * scale), 34, 40, "M0 0 L34 0 L34 26 Q17 46 0 26 Z", skin, scale),
                Draw(x + (36 * scale), y + (6 * scale), 78, 90, "M39 0 C64 0 78 18 78 44 C78 72 62 90 39 90 C16 90 0 72 0 44 C0 18 14 0 39 0 Z", skin, scale),
                Draw(x + (30 * scale), y, 90, 52, "M4 52 C-8 16 14 0 46 0 C78 0 98 18 86 52 C80 40 76 32 70 26 C48 30 28 28 18 22 C12 32 8 40 4 52 Z", hair, scale),
                Draw(x + (51 * scale), y + (44 * scale), 48, 44, eyes + mouth, Ink, scale, 5));
        }

        public ShapeGroup Pigeon(double x, double y, double scale)
        {
            return Group(
                Draw(x, y, 80, 66, "M0 40 C10 60 40 66 56 54 C70 44 66 26 70 16 C70 0 46 -4 42 12 C40 26 20 26 0 40 Z", Floor, scale),
                Draw(x + (12 * scale), y + (26 * scale), 40, 26, "M0 14 C10 0 30 -4 40 4 C36 22 16 32 0 14 Z", Night, scale),
                Draw(x + (68 * scale), y + (12 * scale), 16, 12, "M0 0 L16 7 L0 12 Z", Coral, scale),
                Disc(x + (58 * scale), y + (13 * scale), 4 * scale, Paper));
        }

        public VectorShape Cloud(double x, double y, double scale)
        {
            return Draw(x, y, 200, 80, "M30 80 C-10 80 -10 36 30 38 C34 -4 96 -14 110 24 C140 6 172 24 164 46 C210 46 210 80 170 80 Z", Paper, scale);
        }

        public void Snore(double x, double y, double start)
        {
            for (int i = 0; i < 2; i++)
            {
                VectorShape letter = Draw(x + (i * 22), y - (i * 26), 24, 24, "M2 2 L20 2 L2 22 L22 22", Paper, 0.8 + (i * 0.4), 5);
                Idle.Move(letter, start + (i * 0.4), 1.2, (8, -12), Loop.Swing);
            }
        }

        // ---- Measures ----

        private static Length Pixels(double value)
        {
            return Length.FromInches(value / 96);
        }

        private static Point2D Point(double x, double y)
        {
            return new(Pixels(x), Pixels(y));
        }

        private static Rect2D Box(double x, double y, double width, double height)
        {
            return new(Pixels(x), Pixels(y), Pixels(width), Pixels(height));
        }

        private static SolidFill Solid(string color)
        {
            return Fill.Solid(ColorSpec.FromHex(color));
        }

        private static LineProperties Line(string color, double width)
        {
            return new() { Fill = Solid(color), Width = Pixels(width), Cap = LineCap.Round, Join = LineJoin.Round };
        }
    }

    /// <summary>Effects that start together, each at a second of its own.</summary>
    private sealed class Cues(AnimationSequence sequence, EffectTrigger first)
    {
        private EffectTrigger _trigger = first;

        public void Show(Shape shape, double at)
        {
            _ = Add(shape, AnimationPreset.Appear, EffectClass.Entrance, at, 0.01);
        }

        public void Hide(Shape shape, double at)
        {
            _ = Add(shape, AnimationPreset.Appear, EffectClass.Exit, at, 0.01);
        }

        public void Flash(Shape shape, double at, double seconds)
        {
            Show(shape, at);
            Hide(shape, at + seconds);
        }

        /// <summary>A bubble comes, and goes when it has a time for that.</summary>
        public void Say(Shape bubble, double at, double? seconds = null)
        {
            _ = Add(bubble, AnimationPreset.Fade, EffectClass.Entrance, at, 0.2);
            if (seconds is { } stay)
            {
                _ = Add(bubble, AnimationPreset.Fade, EffectClass.Exit, at + stay, 0.2);
            }
        }

        public void Flicker(Shape shape, double at, double seconds)
        {
            Flash(shape, at, 0.08);
            Flash(shape, at + 0.18, 0.06);
            Flash(shape, at + 0.34, seconds);
        }

        public void Pour(Shape stream, double at, double seconds)
        {
            _ = Add(stream, AnimationPreset.Wipe, EffectClass.Entrance, at, 0.3, AnimationVariant.Top);
            _ = Add(stream, AnimationPreset.Wipe, EffectClass.Exit, at + seconds, 0.3, AnimationVariant.Top);
        }

        public void Shake(Shape shape, double at)
        {
            _ = Add(shape, AnimationPreset.Teeter, EffectClass.Emphasis, at, 0.6);
        }

        public void Blink(Shape shape, double at, double seconds)
        {
            Repeat(Add(shape, AnimationPreset.Fade, EffectClass.Entrance, at, seconds), Loop.Swing);
        }

        public void Turn(Shape shape, double at, double seconds, double degrees, Loop loop)
        {
            Repeat(Add(shape, AnimationPreset.Spin, EffectClass.Emphasis, at, seconds, options: new EffectOptions { Angle = Angle.FromDegrees(degrees) }), loop);
        }

        /// <summary>Moves a shape between two places, which are pixels away from where it stands.</summary>
        public void Move(Shape shape, double at, double seconds, (double X, double Y) to, Loop loop = Loop.None, (double X, double Y) from = default)
        {
            MotionRoute path = MotionPathBuilder.Line(new SlidePoint(from.X / 1280, from.Y / 720), new SlidePoint(to.X / 1280, to.Y / 720));
            Repeat(Add(shape, AnimationPreset.MotionUser, EffectClass.MotionRoute, at, seconds, options: new EffectOptions { Path = path }), loop);
        }

        private static void Repeat(AnimationEffect effect, Loop loop)
        {
            if (loop != Loop.None)
            {
                effect.Timing.AutoReverse = loop == Loop.Swing;
                effect.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
            }
        }

        private AnimationEffect Add(Shape shape, AnimationPreset type, EffectClass kind, double at, double seconds, AnimationVariant subtype = AnimationVariant.None, EffectOptions? options = null)
        {
            AnimationEffect effect = sequence.AddEffect(shape, EffectPresets.Resolve(type, subtype, kind), _trigger, (options ?? new EffectOptions()) with { Delay = TimeSpan.FromSeconds(at), Duration = TimeSpan.FromSeconds(seconds) });
            _trigger = EffectTrigger.WithPrevious;
            return effect;
        }
    }
}
