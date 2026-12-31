# Animation and transitions

Each slide has a timing with a main sequence of effects, and a transition that runs when the slide appears.

<!-- snippet-context
static Slide slide = null!;
static VectorShape list = null!;
-->

The examples need the package `PowerSharp` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Transitions;
```

They use what your program has already: `slide` (`Slide`) and `list` (`VectorShape`).

## Effects

```csharp
AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(list, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
effect.TextBuild!.ShowByLevel();
```

## Transitions

```csharp
SlideTransition transition = slide.GetOrCreateTransition();
transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
transition.Duration = TimeSpan.FromMilliseconds(700);
transition.AdvanceAfter = TimeSpan.FromSeconds(5);
```

See the samples [BuildBullets](../../samples/Animation/BuildBullets/Program.cs), [DeckTransitions](../../samples/Animation/DeckTransitions/Program.cs) and [ExportFrames](../../samples/Animation/ExportFrames/Program.cs), which renders an animation to pictures.
