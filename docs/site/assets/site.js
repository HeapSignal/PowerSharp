// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
const root = document.documentElement.dataset.root;
const all = (selector, from = document) => [...from.querySelectorAll(selector)];

// Theme
document.querySelector(".theme").addEventListener("click", () => {
  const now = document.documentElement.dataset.theme ?? (matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light");
  const next = now === "dark" ? "light" : "dark";
  document.documentElement.dataset.theme = next;
  try { localStorage.setItem("theme", next); } catch { /* It holds for this page only. */ }
});

// What a screen reader is told when something changes that has no focus
const say = text => { document.querySelector(".said").textContent = text; };

// Copy
for (const button of all(".copy")) {
  button.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(button.parentElement.querySelector("code").textContent);
      button.textContent = "Copied";
      say("Copied");
    } catch {
      button.textContent = "Select and copy by hand";
      say("The code was not copied. Select it and copy it by hand.");
    }
    setTimeout(() => { button.textContent = "Copy"; say(""); }, 1800);
  });
}

// The list of pages on a narrow screen
const opener = document.querySelector(".open-contents");
opener?.addEventListener("click", () => {
  opener.setAttribute("aria-expanded", String(opener.getAttribute("aria-expanded") !== "true"));
});
const current = document.querySelector(".contents [aria-current]");
if (current) {
  const list = current.closest(".contents");
  if (list.scrollHeight > list.clientHeight) list.scrollTop = current.offsetTop - list.clientHeight / 2;
}

// On this page: the heading that was passed last
const entries = new Map(all(".on-page a").map(a => [decodeURIComponent(a.hash.slice(1)), a]));
if (entries.size) {
  const heads = [...entries.keys()].map(id => document.getElementById(id)).filter(Boolean);
  const mark = () => {
    const passed = heads.filter(h => h.getBoundingClientRect().top < 140).at(-1) ?? heads[0];
    for (const [id, a] of entries) {
      a.classList.toggle("here", id === passed.id);
      if (id === passed.id) a.setAttribute("aria-current", "location");
      else a.removeAttribute("aria-current");
    }
  };
  addEventListener("scroll", mark, { passive: true });
  mark();
}

// The slide of the first page: a shape and its code are selected together.
const slide = document.querySelector(".making .slide");
if (slide) {
  const script = document.querySelector(".script");
  const select = (name, show) => {
    for (const pick of all(".pick")) {
      const on = pick.dataset.shape === name;
      pick.setAttribute("aria-pressed", String(on));
    }
    for (const part of all("pre[data-shape]", script)) {
      const on = part.dataset.shape === name;
      part.classList.toggle("on", on);
      if (on && show) script.scrollTo({ top: part.offsetTop - 24, behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth" });
    }
  };
  for (const pick of all(".pick")) {
    for (const event of ["pointerenter", "focus", "click"]) pick.addEventListener(event, () => select(pick.dataset.shape, true));
  }
  for (const part of all("pre[data-shape]", script)) {
    for (const event of ["pointerenter", "click"]) part.addEventListener(event, () => select(part.dataset.shape, false));
  }
  slide.addEventListener("pointerleave", () => select("", false));
}

// Versions
fetch(root + "../versions.json").then(r => r.ok ? r.json() : []).then(versions => {
  if (versions.length < 2) return;
  const label = document.querySelector(".top .version");
  const released = document.createElement("a");
  released.href = root + "../latest/index.html";
  released.textContent = "Go to the latest release";
  document.querySelector("p.unreleased")?.append(" ", released);
  const links = () => versions.map(version => {
    const link = document.createElement("a");
    link.href = `${root}../${version === "next" ? version : "v" + version}/index.html`;
    link.textContent = version;
    if (version === label.textContent) link.setAttribute("aria-current", "true");
    return link;
  });
  // Links and not a <select>, which would leave the page as soon as an arrow key changes its value. The list at the end of the page is there on a narrow screen too.
  document.querySelector(".bottom .versions").append("Versions: ", ...links());
  const choice = document.createElement("details");
  choice.className = "version";
  const summary = choice.appendChild(document.createElement("summary"));
  summary.setAttribute("aria-label", "Version " + label.textContent);
  summary.textContent = label.textContent;
  choice.appendChild(document.createElement("div")).append(...links());
  choice.addEventListener("keydown", event => {
    if (event.key !== "Escape" || !choice.open) return;
    choice.open = false;
    summary.focus();
  });
  choice.addEventListener("focusout", event => { if (event.relatedTarget && !choice.contains(event.relatedTarget)) choice.open = false; });
  addEventListener("click", event => { if (!choice.contains(event.target)) choice.open = false; });
  label.replaceWith(choice);
}).catch(() => { /* The number stays. */ });

// Search
const dialog = document.querySelector("dialog.search");
const input = dialog.querySelector("input");
const results = dialog.querySelector("ul");
const hint = dialog.querySelector(".hint");
let entriesOfSite;
const open = async () => {
  if (dialog.open) return;
  dialog.showModal();
  input.select();
  try {
    entriesOfSite ??= await fetch(root + "assets/search.json").then(r => r.json());
    show();
  } catch {
    hint.textContent = "The search needs the site to be opened from a web server.";
  }
};
document.querySelector(".find").addEventListener("click", open);
// No shortcut of a single character: speech input would press it in the middle of a word.
if (/Mac|iPhone|iPad/.test(navigator.platform)) document.querySelector(".find kbd").textContent = "\u2318 K";
addEventListener("keydown", event => {
  if (event.key === "k" && (event.metaKey || event.ctrlKey)) {
    event.preventDefault();
    open();
  }
});
dialog.addEventListener("click", event => { if (event.target === dialog) dialog.close(); });

const memberOf = (words, term) => words.split(" ").find(word => word.toLowerCase() === term);

// An exact title comes first, then its beginning, its words, and what else is known about the page.
const rank = ([title, , kind, about, words], terms, whole) => {
  const name = title.toLowerCase();
  let points = name === whole ? 100 : name.startsWith(whole) ? 60 - Math.min(name.length - whole.length, 30) : 0;
  for (const term of terms) {
    const at = name.indexOf(term);
    const member = words && memberOf(words, term);
    if (at >= 0) points += at === 0 || /[^a-z0-9]/.test(name[at - 1]) || /[A-Z]/.test(title[at]) ? 20 : 8;
    else if (member) points += 75;
    else if (words && words.toLowerCase().includes(term)) points += 5;
    else if (about.toLowerCase().includes(term)) points += 3;
    else return 0;
  }
  return points + (kind === "Guide" ? 6 : 0);
};
function show() {
  const whole = input.value.trim().toLowerCase();
  if (!entriesOfSite) return;
  const terms = whole.split(/\s+/).filter(Boolean);
  const found = terms.length === 0 ? [] : entriesOfSite.map(e => [rank(e, terms, whole), e]).filter(([points]) => points > 0).sort((a, b) => b[0] - a[0] || a[1][0].length - b[1][0].length).slice(0, 24);
  results.replaceChildren(...found.map(([, [title, page, kind, about, words]]) => {
    // A search for a member leads to the member and not only to its type.
    const member = page.startsWith("api/") && !title.toLowerCase().includes(whole) && memberOf(words, whole);
    const item = document.createElement("li");
    const link = item.appendChild(document.createElement("a"));
    link.href = root + page + (member ? "#" + member : "");
    link.appendChild(document.createElement("b")).textContent = member ? `${title}.${member}` : title;
    link.appendChild(document.createElement("small")).textContent = kind;
    if (about) link.appendChild(document.createElement("span")).textContent = about;
    return item;
  }));
  hint.textContent = terms.length === 0 ? "Try a type such as Presentation, a code such as PS0411, or a word such as animation." : found.length === 0 ? `Nothing found for “${input.value.trim()}”. Try a shorter word.` : found.length === 24 ? "The 24 best results" : found.length === 1 ? "1 result" : `${found.length} results`;
}
input.addEventListener("input", show);
results.addEventListener("click", () => dialog.close());
dialog.querySelector("form button").addEventListener("click", () => dialog.close());
dialog.querySelector("form").addEventListener("submit", event => {
  event.preventDefault();
  results.querySelector("a")?.click();
});
dialog.addEventListener("keydown", event => {
  if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
  event.preventDefault();
  const links = all("a", results);
  const next = links.indexOf(document.activeElement) + (event.key === "ArrowDown" ? 1 : -1);
  (links[next] ?? (next < 0 ? input : links.at(-1)))?.focus();
});

// The show of the first page plays in the page. It has a button to pause, and stands still for those who want less motion. Without this script the picture leads to it.
const poster = document.querySelector(".show a");
if (poster) {
  const show = document.createElement("iframe");
  show.src = poster.href;
  show.title = "Nine slides as a show";
  show.addEventListener("load", () => poster.parentElement.classList.add("plays"));
  poster.after(show);
}
