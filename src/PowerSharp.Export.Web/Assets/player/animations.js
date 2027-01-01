// The layers of the slides and their values (FR-WEB-163, SR-WEB-042, SR-WEB-043).
const drawn = "path,rect,text,tspan,use,circle,ellipse,polygon,line";
const found = new Map();
const keyOf = part => part.target + " " + part.property + " " + (part.on || "");

// Sounds, videos and links lie over the drawing and move with their shapes. They are not in its units, so lengths are parts of the slide for them, and
// one whose shape is not all there yet is not there.
const unit = (stage.querySelector(".ps-visual>svg")?.viewBox.baseVal.width || 100) / 100;
const valueOf = (element, property, value) => {
  const text = property === "visibility" && value === "visible" ? "inherit" : value;
  if (!(element instanceof HTMLElement)) {
    return [property, text];
  }
  return property === "clipPath" ? ["opacity", text && "0"] : [property, text.replace(/(-?[\d.]+)px/g, (all, length) => length / unit + "cqw")];
};
const placeOver = element => {
  if (element instanceof HTMLElement) {
    const at = side => -parseFloat(element.style[side] || element.style.getPropertyValue("--ps-" + side)) || 0;
    element.closest(".ps-slide-box").style.containerType = "size";
    element.style.transformOrigin = at("left") + "cqw " + at("top") + "cqh";
  }
};

// The elements that a value is set on. A color goes to what is drawn, because each path has a color of its own.
const find = part => {
  const key = keyOf(part);
  let elements = found.get(key);
  if (!elements) {
    elements = [...stage.querySelectorAll("[data-layer=\"" + part.target + "\"]")];
    if (part.on) {
      elements = elements.flatMap(layer => [...layer.querySelectorAll(drawn)])
        .filter(element => !!element.closest("[data-text]") === (part.on === "text") && getComputedStyle(element)[part.property] !== "none");
    }
    elements.forEach(placeOver);
    // The button of a trigger is there when its shape is. It takes nothing else of the shape.
    if (part.property === "visibility") {
      elements.push(...stage.querySelectorAll("[data-seen=\"" + part.target + "\"]"));
    }
    found.set(key, elements);
  }
  return elements;
};

// Sets a value; the empty one is that of the drawing. A layer that shows is hidden with the layer around it.
const set = (part, value) => {
  for (const element of find(part)) {
    const [property, text] = valueOf(element, part.property, value);
    element.style[property] = text;
  }
};

const partsOf = effect => effect.tracks.map(track => ({ target: effect.target, property: track.property, on: track.on, frames: track.keyframes }));
const lastOf = part => part.frames[part.frames.length - 1].v;
const endOf = effect => effect.delayMs + effect.durationMs;

// Everything that a slide changes, so that it can be taken back.
const changesOf = slide => {
  if (!slide.changes) {
    const parts = [...slide.initial, ...[...slide.steps, ...slide.triggers].flatMap(step => step.effects).flatMap(partsOf)];
    slide.changes = [...new Map(parts.map(part => [keyOf(part), part])).values()];
  }
  return slide.changes;
};

const framesOf = (element, part, effect) => {
  const frames = part.frames.map(frame => {
    const [property, text] = valueOf(element, part.property, frame.v);
    return text === "" ? { offset: frame.t, easing: frame.easing } : { offset: frame.t, easing: frame.easing, [property]: text };
  });
  // A browser may end an animation a rounding error too early, so the last value comes just before the end.
  if (effect.repeat !== null) {
    frames.forEach(frame => { frame.offset = Math.min(frame.offset, 1 - 1e-6); });
  }
  const last = frames[frames.length - 1];
  if (last.offset < 1) {
    frames.push({ ...last, offset: 1 });
  }
  return frames;
};

const animate = (part, effect) => {
  const timing = { delay: effect.delayMs, duration: effect.durationMs, iterations: effect.repeat === null ? Infinity : 1, fill: "forwards" };
  return find(part).map(element => {
    const animation = element.animate(framesOf(element, part, effect), timing);
    if (isPaused) {
      animation.pause();
    }
    return animation;
  });
};
