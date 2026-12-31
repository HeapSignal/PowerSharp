/** Colors for the editor of the playground, with the classes that tools/DocsSite gives the code of the guides: k, s, c and n. */
export type Language = 'code' | 'operations' | 'markdown';

const keywords = 'abstract as async await base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach get global goto if implicit in init int interface internal is lock long nameof namespace new not null object operator or out override params private protected public readonly record ref required return sbyte sealed set short sizeof static string struct switch this throw true try typeof uint ulong using var virtual void volatile when where while with yield';

/** One group for each class. Text between two finds has no color. */
const rules: Record<Language, RegExp> = {
  code: new RegExp([
    '(?<c>//[^\\n]*|/\\*[\\s\\S]*?(?:\\*/|$))',
    '(?<s>"""[\\s\\S]*?(?:"""|$)|\\$?@"(?:""|[^"])*(?:"|$)|@\\$"(?:""|[^"])*(?:"|$)|\\$?"(?:\\\\.|[^"\\\\\\n])*"?|\'(?:\\\\.|[^\'\\\\\\n])+\')',
    `(?<k>\\b(?:${keywords.replaceAll(' ', '|')})\\b)`,
    '(?<n>\\b\\d[\\d_]*(?:\\.\\d+)?(?:[eE][+-]?\\d+)?[a-zA-Z]*\\b)',
  ].join('|'), 'g'),
  operations: /(?<k>"(?:\\.|[^"\\\n])*"(?=\s*:)|\b(?:true|false|null)\b)|(?<s>"(?:\\.|[^"\\\n])*"?)|(?<n>-?\b\d+(?:\.\d+)?(?:[eE][+-]?\d+)?\b)/g,
  markdown: /(?<k>^#{1,6} [^\n]*|^\s*(?:[-*+]|\d+\.)(?= )|^---$|^\$\$$)|(?<s>`[^`\n]+`|\*\*[^*\n]+\*\*|\[[^\]\n]*\]\([^)\n]*\))|(?<c><!--[\s\S]*?(?:-->|$))/gm,
};

const escape = (text: string) => text.replace(/[&<>"]/g, sign => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[sign]!);

const longest = 60_000;

/** The text as HTML. Without its tags it is the same text. */
export function highlight(text: string, language: Language): string {
  // Every key press colors the whole text, which a long one does not allow.
  if (text.length > longest) return escape(text);
  let html = '';
  let end = 0;
  for (const found of text.matchAll(rules[language])) {
    const kind = Object.entries(found.groups!).find(([, value]) => value !== undefined)![0];
    html += `${escape(text.slice(end, found.index))}<span class="${kind}">${escape(found[0])}</span>`;
    end = found.index + found[0].length;
  }
  return html + escape(text.slice(end));
}
