import assert from 'node:assert/strict';
import { test } from 'node:test';
import { highlight, type Language } from './highlight.ts';

const plain = (html: string) => html.replace(/<[^>]*>/g, '').replaceAll('&lt;', '<').replaceAll('&gt;', '>').replaceAll('&quot;', '"').replaceAll('&amp;', '&');

test('C# has colors for words, texts, comments and numbers', () => {
  assert.equal(highlight('var x = "<b>"; // why 1', 'code'), '<span class="k">var</span> x = <span class="s">&quot;&lt;b&gt;&quot;</span>; <span class="c">// why 1</span>');
  assert.equal(highlight('new(0.9, 11)', 'code'), '<span class="k">new</span>(<span class="n">0.9</span>, <span class="n">11</span>)');
  assert.equal(highlight('@"\\frac{a}"', 'code'), '<span class="s">@&quot;\\frac{a}&quot;</span>');
});

test('a name in JSON looks different from a value', () => {
  assert.equal(highlight('{ "op": "setFill", "size": 28 }', 'operations'), '{ <span class="k">&quot;op&quot;</span>: <span class="s">&quot;setFill&quot;</span>, <span class="k">&quot;size&quot;</span>: <span class="n">28</span> }');
});

test('nothing is lost or added, also in text that is not finished', () => {
  const texts = ['"open', '/* open', '$"{a & b}" \'x\' """raw"""', '# One\n\n- **two**\n\n$$\nx\n$$\n', '<script>alert(1)</script>', '{ "a": "\\"" , -1.5e3'];
  for (const text of texts) for (const language of ['code', 'operations', 'markdown'] satisfies Language[]) assert.equal(plain(highlight(text, language)), text);
});
