import type { Entry } from './content';

export interface Hit { readonly title: string; readonly page: string; readonly kind: string; readonly about: string }

const memberOf = (words: string, term: string) => words.split(' ').find(word => word.toLowerCase() === term);

/** An exact title comes first, then its beginning, its words, and what else is known about the page. */
export function rank([title, , kind, about, words]: Entry, terms: readonly string[], whole: string): number {
  const name = title.toLowerCase();
  let points = name === whole ? 100 : name.startsWith(whole) ? 60 - Math.min(name.length - whole.length, 30) : 0;
  for (const term of terms) {
    const at = name.indexOf(term);
    if (at >= 0) points += at === 0 || /[^a-z0-9]/.test(name[at - 1]!) || /[A-Z]/.test(title[at]!) ? 20 : 8;
    else if (memberOf(words, term)) points += 75;
    else if (words.toLowerCase().includes(term)) points += 5;
    else if (about.toLowerCase().includes(term)) points += 3;
    else return 0;
  }
  return points + (kind === 'Guide' ? 6 : 0);
}

export const most = 24;

/** The best results. A search for a member leads to the member and not only to its type. */
export function search(entries: readonly Entry[], text: string): Hit[] {
  const whole = text.trim().toLowerCase();
  const terms = whole.split(/\s+/).filter(Boolean);
  if (terms.length === 0) return [];
  return entries
    .map(entry => ({ entry, points: rank(entry, terms, whole) }))
    .filter(({ points }) => points > 0)
    .sort((a, b) => b.points - a.points || a.entry[0].length - b.entry[0].length)
    .slice(0, most)
    .map(({ entry: [title, page, kind, about, words] }) => {
      const member = page.startsWith('api/') && !title.toLowerCase().includes(whole) ? memberOf(words, whole) : undefined;
      return { title: member ? `${title}.${member}` : title, page: page + (member ? '#' + member : ''), kind, about };
    });
}
