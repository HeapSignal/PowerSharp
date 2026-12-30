// The panel with the notes and comments of the slide (FR-WEB-182). Their elements move into it and back; nothing is copied.
let lent = [];
const giveBack = () => {
  lent.forEach(([element, mark]) => mark.replaceWith(element));
  lent = [];
};
const showNotes = () => {
  if (!panel) {
    return;
  }
  const hadFocus = panel.contains(document.activeElement);
  giveBack();
  if (!panel.hidden) {
    for (const element of current().section.querySelectorAll(".ps-notes,.ps-comments")) {
      const mark = document.createComment("");
      element.replaceWith(mark);
      panel.append(element);
      lent.push([element, mark]);
    }
  }
  if (hadFocus && !panel.contains(document.activeElement)) {
    panel.focus({ preventScroll: true });
  }
  fit();
};
const toggleNotes = () => {
  if (panel) {
    if (panel.contains(document.activeElement)) {
      show.focus({ preventScroll: true });
    }
    panel.hidden = !panel.hidden;
    showNotes();
    changed(false);
  }
};
listeners.push(isNewSlide => {
  if (isNewSlide) {
    showNotes();
  }
});
