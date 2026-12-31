using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

// harbor.pptx is the deck of the first page of this site. It lies beside your program.
using var deck = Presentation.Load("harbor.pptx");
Slide first = deck.Slides[0];

Console.WriteLine("What is on the slide:");
foreach (Shape shape in first.Shapes.Shapes)
{
    Console.WriteLine($"  {shape.Name}, {shape.GetType().Name}");
}

// A second slide, made from the first.
Slide second = deck.Slides.AddCopy(first);
_ = second.Shapes.Shapes.Remove(second.Shapes.Shapes.First(shape => shape.Name == "Note"));
_ = second.Shapes.Shapes.Remove(second.Shapes.Shapes.First(shape => shape.Name == "Line"));
second.Background.SetFill(Fill.Solid(ColorSpec.FromHex("3A1A3D")));

// The columns grow on both slides, and the second slide wipes over the first.
foreach (Slide slide in deck.Slides)
{
    _ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.Shapes.First(shape => shape.Name == "Chart"),
        EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom), EffectTrigger.WithPrevious, new EffectOptions { Duration = TimeSpan.FromSeconds(1.5) });
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Left));
    transition.Duration = TimeSpan.FromSeconds(0.8);
    transition.AdvanceAfter = TimeSpan.FromSeconds(4);
}

int changed = deck.ReplaceText("busiest before seven", "quiet after nine").Replaced;
Console.WriteLine($"{changed} texts changed");

deck.Save("changed.pptx");
