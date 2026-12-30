// Sounds and videos (FR-WEB-177). Nothing plays before the viewer did something; what a slide asked for until then waits.
let hasGesture = false;
let waiting = [];

// The media that the show has started, and those of them that wait while the show stands still.
const started = new Set();
let held = [];

const pauseMedia = slide => {
  held = [...started].filter(media => !media.paused && slide && slide.section.contains(media));
  held.forEach(media => media.pause());
};
const resumeMedia = () => {
  const all = held;
  held = [];
  all.forEach(media => media.play().catch(() => {}));
};

const runMedia = (slide, effect) => {
  if (!hasGesture) {
    waiting.push([slide, effect]);
    return;
  }
  const shape = effect.target.split("-")[1];
  const media = slide.box.querySelector(".ps-player[data-ref=\"slide:" + slide.id + "/shape:" + shape + "\"]");
  if (!media) {
    return;
  }
  const command = effect.command === "toggle" ? (media.paused ? "resume" : "pause") : effect.command;
  if (command === "play") {
    media.currentTime = (effect.atMs || 0) / 1000;
  }
  if (command === "play" || command === "resume") {
    // A browser may still refuse; the viewer has the controls of the media.
    started.add(media);
    media.play().catch(() => {});
    return;
  }
  media.pause();
  if (command === "stop") {
    media.currentTime = 0;
  }
};

const stopMedia = slide => {
  waiting = [];
  held = [];
  for (const media of slide.section.querySelectorAll("video,audio")) {
    media.pause();
  }
};

// A step that is taken back takes its sounds with it.
const endMedia = (slide, effects) => {
  const isOf = effect => effect.command && effect.command !== "pause" && effect.command !== "stop";
  waiting = waiting.filter(item => !effects.includes(item[1]));
  if (hasGesture) {
    effects.filter(isOf).forEach(effect => runMedia(slide, { ...effect, command: "stop" }));
  }
};

const noteGesture = () => {
  if (!hasGesture) {
    hasGesture = true;
    const all = waiting;
    waiting = [];
    all.forEach(item => runMedia(...item));
  }
};
addEventListener("pointerdown", noteGesture, true);
addEventListener("keydown", noteGesture, true);
