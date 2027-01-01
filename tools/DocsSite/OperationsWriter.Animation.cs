// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Transitions;

namespace PowerSharp.DocsSite;

// How the slides follow each other and what moves on them.
internal static partial class OperationsWriter
{
    private sealed partial class Batch
    {
        // The transition of each slide, to write one operation when all are the same.
        private readonly List<JsonObject?> _transitions = [];

        private void AddTransition(Slide slide)
        {
            bool isShared = deck.Slides.Count > 1 && deck.Slides.Select(s => TransitionOf(s)?.ToJsonString()).Distinct().Count() == 1;
            JsonObject? transition = TransitionOf(slide);
            if (transition is null)
            {
                return;
            }

            if (isShared)
            {
                _transitions.Add(transition);
                return;
            }

            JsonObject op = Obj(("op", "setTransition"), ("slides", (string[])["$" + _slides[slide.Id]]));
            Append(op, [.. transition.Select(static m => (m.Key, (object?)m.Value))]);
            _ = Add(op);
        }

        private void AddSharedTransition()
        {
            if (_transitions.Count > 0)
            {
                Break();
                JsonObject op = Obj(("op", "setTransition"), ("slides", "all"));
                Append(op, [.. _transitions[0]!.Select(static m => (m.Key, (object?)m.Value))]);
                _ = Add(op);
            }
        }

        private JsonObject? TransitionOf(Slide slide)
        {
            if (slide.Transition is not { } transition)
            {
                return null;
            }

            JsonObject? options = OptionsOf(transition.Options);
            if (options is not null)
            {
                // What a new transition of the kind has anyway.
                using var fresh = Presentation.Create();
                SlideTransition usual = fresh.Slides.Add(fresh.Layouts[0]).GetOrCreateTransition();
                usual.Set(transition.Kind);
                foreach ((string name, JsonNode? value) in OptionsOf(usual.Options)?.ToArray() ?? [])
                {
                    if (JsonNode.DeepEquals(options[name], value))
                    {
                        _ = options.Remove(name);
                    }
                }
            }

            if (transition.Sound is not null)
            {
                Miss("the sound of the transition");
            }

            return Obj(
                ("kind", Camel(transition.Kind)), ("options", options is { Count: > 0 } ? options : null), ("speed", transition.Speed is { } speed && transition.Duration is null ? Camel(speed) : null),
                ("durationMs", transition.Duration is { } time ? Milliseconds(time) : null), ("advanceOnClick", transition.AdvanceOnClick == false ? false : null), ("advanceAfterMs", transition.AdvanceAfter is { } wait ? Milliseconds(wait) : null));
        }

        private static JsonObject? OptionsOf(TransitionOptions options)
        {
            return options switch
            {
                OrientationOptions o => Obj(("orientation", Camel(o.Orientation))),
                EightDirectionOptions o => Obj(("direction", Camel(o.Direction))),
                SideDirectionOptions o => Obj(("direction", Camel(o.Direction))),
                CornerDirectionOptions o => Obj(("direction", Camel(o.Direction))),
                LeftRightOptions o => Obj(("direction", Camel(o.Direction))),
                InOutOptions o => Obj(("direction", Camel(o.Direction))),
                SplitOptions o => Obj(("orientation", Camel(o.Orientation)), ("direction", Camel(o.Direction))),
                ThroughBlackOptions o => Obj(("throughBlack", o.ThroughBlack)),
                WheelOptions o => Obj(("spokes", o.Spokes)),
                RevealOptions o => Obj(("direction", Camel(o.Direction)), ("throughBlack", o.ThroughBlack)),
                RippleOptions o => Obj(("direction", Camel(o.Origin))),
                GlitterOptions o => Obj(("direction", Camel(o.Direction)), ("pattern", Camel(o.Pattern))),
                ShredOptions o => Obj(("direction", Camel(o.Direction)), ("pattern", Camel(o.Pattern))),
                FlyThroughOptions o => Obj(("direction", Camel(o.Direction)), ("bounce", o.Bounce)),
                PresetTransitionOptions o => Obj(("invertX", o.InvertX), ("invertY", o.InvertY)),
                MorphOptions o => Obj(("granularity", Camel(o.Granularity))),
                _ => null,
            };
        }

        private static long Milliseconds(TimeSpan time)
        {
            return (long)Math.Round(time.TotalMilliseconds);
        }

        private void AddAnimations(Slide slide, Slide twin)
        {
            if (slide.Timing is not { HasRoot: true } timing)
            {
                return;
            }

            Break();
            AddSequence(timing, timing.MainSequence, slide, twin, null);
            foreach (InteractiveSequence sequence in timing.InteractiveSequences)
            {
                Break();
                if (sequence.TriggerShape is { } trigger && _aliases.TryGetValue(trigger, out string? alias))
                {
                    AddSequence(timing, sequence, slide, twin, Obj(("onShapeClick", "$" + alias)));
                }
                else
                {
                    Miss("animations that no shape starts");
                }
            }
        }

        private void AddSequence(SlideTiming timing, AnimationSequence sequence, Slide slide, Slide twin, JsonObject? start)
        {
            IReadOnlyList<AnimationEffect> effects = sequence.Effects;
            for (int i = 0; i < effects.Count; i++)
            {
                AnimationEffect effect = effects[i];
                if (effect.Target is not ShapeTarget target || slide.Shapes.Descendants().FirstOrDefault(s => s.Id == target.ShapeId) is not { } shape || !_aliases.TryGetValue(shape, out string? alias))
                {
                    Miss($"effect {i + 1}, whose target is {effect.Target}");
                    continue;
                }

                _place = Say($"slide {slide.Index + 1}, effect {i + 1} on {alias}");
                if (effect.PresetInfo is not { } preset)
                {
                    Miss($"an effect without a preset ({effect.Preset})");
                    continue;
                }

                AnimationEffect[] steps = StepsOf(timing, effects, i, shape, target);
                AddEffect(effect, steps, preset, shape, alias, target, twin, start);
                i += steps.Length - 1;
            }
        }

        // The effects that one operation makes: those of a build, or the one alone.
        private static AnimationEffect[] StepsOf(SlideTiming timing, IReadOnlyList<AnimationEffect> effects, int first, Shape shape, ShapeTarget target)
        {
            AnimationEffect effect = effects[first];
            Func<AnimationEffect, bool>? isPart = shape switch
            {
                VectorShape when effect.TextBuild is { Kind: TextBuildKind.AllParagraphsAtOnce or TextBuildKind.ByLevel } build => build.Effects.Contains,
                ChartShape or DiagramShape when target.Sub is not null && timing.Builds.OfType<GraphicBuild>().Any(b => b.ShapeId == target.ShapeId && b.Mode != GraphicBuildMode.AsOne) =>
                    other => other.Target is ShapeTarget { Sub: not null } part && part.ShapeId == target.ShapeId && other.Preset.Equals(effect.Preset),
                _ => null,
            };
            return isPart is null ? [effect] : [.. effects.Skip(first).TakeWhile(isPart)];
        }

        private void AddEffect(AnimationEffect effect, AnimationEffect[] steps, EffectPreset preset, Shape shape, string alias, ShapeTarget target, Slide twin, JsonObject? start)
        {
            string words = preset.Name == "motionUser" ? "move" : preset.Name;
            string name = Named(words, isCounted: true);
            JsonNode? trigger = start is not null ? start : effect.Trigger == EffectTrigger.OnClick ? null : Camel(effect.Trigger);
            JsonObject op;
            AnimateMotionBehavior? motion = effect.Behaviors.OfType<AnimateMotionBehavior>().FirstOrDefault();
            bool isPath = effect.Preset.Class == EffectClass.MotionRoute && motion?.Path is not null;
            if (isPath)
            {
                bool isUsual = preset.Template is { HasPath: false } && preset.Name != "motionUser" && UsualPathOf(preset) == motion!.Path!.ToCanonicalString();
                op = Obj(("op", "setMotionPath"), ("target", "$" + alias), ("trigger", trigger), ("path", isUsual ? Obj(("preset", preset.Name)) : PathOf(motion!.Path!)), ("as", name));
            }
            else
            {
                bool isAmbiguous = EffectPresets.All.Count(p => p.Name == preset.Name) > 1;
                EffectSubtypeInfo? subtype = preset.FindSubtype(effect.Preset.Subtype);
                op = Obj(
                    ("op", "setAnimation"), ("target", "$" + alias + PartOf(shape, target, steps)), ("effect", preset.Name), ("class", isAmbiguous ? ClassOf(effect.Preset.Class) : null),
                    ("direction", subtype is null || subtype.Name == AnimationVariant.None || preset.Subtypes.Count < 2 ? null : Camel(subtype.Name)), ("trigger", trigger));
                AddBuild(op, effect, steps, shape);
                op["as"] = name;
            }

            // The first try shows what the effect has without more members.
            int before = CountOf(twin);
            if (Run(op) is not { } made)
            {
                return;
            }

            AnimationEffect[] own = [.. AllOf(twin).Skip(before)];
            if (own.Length == 0 && start is not null)
            {
                own = [.. AllOf(twin).TakeLast(made.Created.Count)];
            }

            _ = op.Remove("as");
            JsonObject times = TimesOf(effect, own[0]);
            if (!isPath)
            {
                // The operation that adds an effect takes most of its times itself.
                foreach (string member in (string[])["delayMs", "durationMs", "repeat", "autoReverse", "rewind"])
                {
                    if (times[member] is { } value)
                    {
                        _ = times.Remove(member);
                        op[member] = value;
                    }
                }

                AddValues(op, effect, own[0]);
            }

            if (effect.AfterAnimation is { Kind: not AfterAnimationKind.None } after && !isPath)
            {
                op["afterAnimation"] = Obj(("kind", after.Kind == AfterAnimationKind.Dim ? "dim" : after.Kind == AfterAnimationKind.HideAfterAnimation ? "hideAfter" : "hideOnNextClick"), ("color", after.Color is null ? null : ColorOf(after.Color)));
            }

            if (effect.Sound is not null)
            {
                Miss("the sound of the effect");
            }

            op["as"] = name;
            _ops.Add(op);
            if (steps.Length != own.Length)
            {
                Miss(Say($"the build has {steps.Length} steps and the operation makes {own.Length}"));
            }

            if (times.Count > 0)
            {
                JsonObject timing = Obj(("op", "setAnimationTiming"), ("effect", "$" + name));
                Append(timing, [.. times.Select(static m => (m.Key, (object?)m.Value))]);
                _ops.Add(timing);
            }

            for (int i = 1; i < Math.Min(steps.Length, own.Length); i++)
            {
                JsonObject rest = TimesOf(steps[i], own[i]);
                foreach (string member in (string[])["delayMs", "durationMs", "repeat", "autoReverse", "rewind", "accelerate", "decelerate", "speedPercent"])
                {
                    if (JsonNode.DeepEquals(rest[member], op[member] ?? times[member]))
                    {
                        _ = rest.Remove(member);
                    }
                }

                if (rest.Count > 0)
                {
                    string slide = _slides[shape.Tree is null ? 0 : deck.Slides.First(s => s.Shapes.Descendants().Contains(shape)).Id];
                    string reference = made.Created[i].ToString();
                    JsonObject timing = Obj(("op", "setAnimationTiming"), ("effect", $"${slide}{reference[reference.IndexOf('/', StringComparison.Ordinal)..]}"));
                    Append(timing, [.. rest.Select(static m => (m.Key, (object?)m.Value))]);
                    _ops.Add(timing);
                }
            }
        }

        private static IEnumerable<AnimationEffect> AllOf(Slide slide)
        {
            return slide.Timing is not { } timing ? [] : [.. timing.MainSequence.Effects, .. timing.InteractiveSequences.SelectMany(static s => s.Effects)];
        }

        private static int CountOf(Slide slide)
        {
            return AllOf(slide).Count();
        }

        private static string ClassOf(EffectClass kind)
        {
            return kind switch { EffectClass.MotionRoute => "path", EffectClass.MediaCall => "media", EffectClass.OleVerb => "verb", _ => Camel(kind) };
        }

        // The part of the shape that the effect is for, when it is no build.
        private string PartOf(Shape shape, ShapeTarget target, AnimationEffect[] steps)
        {
            if (steps.Length > 1 || target.Sub is null || steps[0].TextBuild is { Kind: TextBuildKind.AllParagraphsAtOnce or TextBuildKind.ByLevel })
            {
                return "";
            }

            switch (target.Sub)
            {
                case ParagraphRangeSubTarget range when range.Start == range.End && shape is VectorShape:
                    return Say($"/text/para:{range.Start}");
                case ChartElementSubTarget { Step: ChartBuildStep.Series, SeriesIndex: { } series }:
                    return Say($"/chart/series:{series}");
                case ChartElementSubTarget { Step: ChartBuildStep.PointInSeries, SeriesIndex: { } series, CategoryIndex: { } point }:
                    return Say($"/chart/series:{series}/point:{point}");
                default:
                    Miss($"an effect on the part {target.Sub}");
                    return "";
            }
        }

        private void AddBuild(JsonObject op, AnimationEffect effect, AnimationEffect[] steps, Shape shape)
        {
            if (shape is ChartShape or DiagramShape && steps.Length > 0 && effect.Target is ShapeTarget { Sub: not null } target)
            {
                GraphicBuild? build = effect.Sequence.Effects.Count == 0 ? null : BuildOf(shape, target);
                if (build?.Chart is { Build: { } kind } chart)
                {
                    op["chartBuild"] = kind switch { ChartBuildKind.Series => "bySeries", ChartBuildKind.Category => "byCategory", ChartBuildKind.SeriesElement => "bySeriesElement", _ => "byCategoryElement" };
                    if (chart.AnimateBackground == false || target.Sub is not ChartElementSubTarget { Step: ChartBuildStep.GridLegend })
                    {
                        op["chartBackground"] = "none";
                    }
                    else if (steps.Length > 1 && steps[1].Trigger == EffectTrigger.WithPrevious && effect.Trigger != EffectTrigger.WithPrevious)
                    {
                        op["chartBackground"] = "withFirst";
                    }
                }
                else if (build?.Diagram is { Build: { } order } diagram)
                {
                    op["smartArtBuild"] = order switch
                    {
                        DiagramBuildKind.One => "oneByOne",
                        DiagramBuildKind.LevelOne => "levelOneByOne",
                        DiagramBuildKind.LevelAtOnce => "levelAtOnce",
                        _ => "allAtOnce",
                    };
                    if (diagram.Reverse == true)
                    {
                        op["reverse"] = true;
                    }
                }
            }

            if (effect.TextBuild is { } text && text.Kind is TextBuildKind.ByLevel or TextBuildKind.AllParagraphsAtOnce)
            {
                op["textBuild"] = text.Kind == TextBuildKind.ByLevel ? "byLevel" : "allParagraphs";
                Append(op, ("level", text.Kind == TextBuildKind.ByLevel && text.Level is { } level and not 1 ? level : null), ("reverse", text.Reverse ? true : null));
            }

            if (effect.TextIteration is { } iteration && iteration.Unit != IterationUnit.Element)
            {
                Append(
                    op, ("textUnit", Camel(iteration.Unit)), ("textIntervalPercent", iteration.IntervalTime is null && !iteration.IsIntervalDefaulted && iteration.IntervalFraction is { } part ? Percent(part) : null),
                    ("textIntervalMs", iteration.IntervalTime?.Milliseconds));
                if (iteration.Backwards)
                {
                    Miss("letters that come from the end (no member in setAnimation)");
                }
            }
        }

        private GraphicBuild? BuildOf(Shape shape, ShapeTarget target)
        {
            return deck.Slides.First(s => s.Shapes.Descendants().Contains(shape)).Timing?.Builds.OfType<GraphicBuild>().FirstOrDefault(b => b.ShapeId == target.ShapeId);
        }

        // The times that differ from those that the operation gives an effect.
        private static JsonObject TimesOf(AnimationEffect effect, AnimationEffect own)
        {
            EffectTiming times = effect.Timing;
            EffectTiming usual = own.Timing;
            return Obj(
                ("trigger", effect.Trigger == own.Trigger ? null : Camel(effect.Trigger)), ("delayMs", times.Delay == usual.Delay ? null : Milliseconds(times.Delay)),
                ("durationMs", times.Duration is { } duration && duration != usual.Duration ? Milliseconds(duration) : null), ("repeat", Equals(times.Repeat, usual.Repeat) ? null : RepeatOf(times.Repeat)),
                ("autoReverse", times.AutoReverse == usual.AutoReverse ? null : times.AutoReverse), ("rewind", times.Rewind == usual.Rewind ? null : times.Rewind),
                ("restart", times.Restart == usual.Restart ? null : Camel(times.Restart)), ("speedPercent", times.Speed == usual.Speed ? null : Percent(times.Speed)),
                ("accelerate", times.Accelerate == usual.Accelerate ? null : Part(times.Accelerate)), ("decelerate", times.Decelerate == usual.Decelerate ? null : Part(times.Decelerate)));

            static JsonNode? RepeatOf(EffectRepeat repeat)
            {
                return repeat.Kind switch
                {
                    EffectRepeatKind.UntilEndOfSlide => "untilEndOfSlide",
                    EffectRepeatKind.UntilNextClick => "untilNextClick",
                    EffectRepeatKind.Count => Math.Round(repeat.Times, 3),
                    EffectRepeatKind.Time => new JsonObject { ["forMs"] = Milliseconds(repeat.Time) },
                    _ => "none",
                };
            }
        }

        // The size, the turn and the color that an effect goes to.
        private void AddValues(JsonObject op, AnimationEffect effect, AnimationEffect own)
        {
            BehaviorNode[] behaviors = [.. effect.Behaviors];
            BehaviorNode[] usual = [.. own.Behaviors];
            for (int i = 0; i < Math.Min(behaviors.Length, usual.Length); i++)
            {
                switch (behaviors[i], usual[i])
                {
                    case (AnimateScaleBehavior { By: { } by }, AnimateScaleBehavior { By: { } before }) when !by.Equals(before):
                        op["amount"] = Percent(by.X);
                        if (by.X != by.Y)
                        {
                            Miss("a size with another width than height (setAnimation has one amount)");
                        }

                        break;
                    case (AnimateRotationBehavior { By: { } by }, AnimateRotationBehavior { By: { } before }) when by != before:
                        op["angleDegrees"] = Degrees(by);
                        break;
                    case (AnimateColorBehavior { ToColor: { } to }, AnimateColorBehavior before) when !to.Equals(before.ToColor):
                        op["color"] = ColorOf(to);
                        break;
                    case (SetBehavior { ToValue: ColorVariant to }, SetBehavior { ToValue: ColorVariant before }) when !to.Equals(before):
                        op["color"] = ColorOf(to.Value);
                        break;
                    case (SetBehavior { ToValue: StringVariant to }, SetBehavior { ToValue: StringVariant before }) when to != before && double.TryParse(to.Value, System.Globalization.CultureInfo.InvariantCulture, out double opacity):
                        op["amount"] = Math.Round((1 - opacity) * 100, 3);
                        break;
                    case (AnimateBehavior { ToValue: { } to }, AnimateBehavior { ToValue: { } before }) when to != before && double.TryParse(to, System.Globalization.CultureInfo.InvariantCulture, out double size):
                        op["amount"] = Math.Round(size * 100, 3);
                        break;
                    default:
                        break;
                }
            }

            if (behaviors.Length != usual.Length)
            {
                Miss("behaviors that are not those of the preset");
            }
        }

        private static string? UsualPathOf(EffectPreset preset)
        {
            return preset.Template is null ? null : preset.Template.Expand(preset, 0, new ShapeTarget(1)).Timing.Children.OfType<AnimateMotionBehavior>().FirstOrDefault()?.Path?.ToCanonicalString();
        }

        private static JsonObject PathOf(MotionRoute path)
        {
            var segments = new List<JsonNode?>();
            (double x, double y) = (0, 0);
            foreach (MotionPathSegment segment in path.Segments)
            {
                if (segment.Command == MotionPathCommand.End)
                {
                    continue;
                }

                char command = segment.Command switch { MotionPathCommand.MoveTo => 'M', MotionPathCommand.LineTo => 'L', MotionPathCommand.CurveTo => 'C', _ => 'Z' };
                (double fromX, double fromY) = segment.IsRelative ? (x, y) : (0, 0);
                segments.Add(Obj(("cmd", command.ToString()), ("points", segment.Points.Count == 0 ? null : segment.Points.Select(p => (JsonNode?)Obj(("x", Near(p.X + fromX)), ("y", Near(p.Y + fromY)))))));
                if (segment.Points.Count > 0)
                {
                    (x, y) = (segment.Points[^1].X + fromX, segment.Points[^1].Y + fromY);
                }
            }

            return Obj(("segments", segments));

            // A path is in parts of the slide, so the fifth digit is a hundredth of a pixel.
            static double Near(double value)
            {
                double rounded = Math.Round(value, Enumerable.Range(1, 4).FirstOrDefault(d => Math.Abs(value - Math.Round(value, d)) < 1e-6, 5));
                return rounded == 0 ? 0 : rounded;
            }
        }
    }
}
