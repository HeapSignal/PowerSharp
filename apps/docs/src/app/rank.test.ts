import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Entry } from './content.ts';
import { most, search } from './rank.ts';

const entries: Entry[] = [
  ['Presentation', 'api/PowerSharp/Presentation/', 'PowerSharp', 'A deck.', 'Save Slides'],
  ['PresentationOptions', 'api/PowerSharp/PresentationOptions/', 'PowerSharp', 'How a deck is opened.', ''],
  ['Animation', 'guides/animation/', 'Guide', 'Effects and transitions.', 'Morph'],
  ['PS0411 FontMissing', 'codes/fonts/#PS0411', 'Report', 'A font is missing.', ''],
];

test('an exact title comes before one that begins with it', () => {
  assert.deepEqual(search(entries, 'presentation').map(hit => hit.title), ['Presentation', 'PresentationOptions']);
});

test('a member leads to its place on the page of the type', () => {
  assert.deepEqual(search(entries, 'save')[0], { title: 'Presentation.Save', page: 'api/PowerSharp/Presentation/#Save', kind: 'PowerSharp', about: 'A deck.' });
});

test('a code is found, and every word has to fit', () => {
  assert.equal(search(entries, 'ps0411')[0]?.page, 'codes/fonts/#PS0411');
  assert.deepEqual(search(entries, 'animation nothing'), []);
  assert.deepEqual(search(entries, '  '), []);
});

test('there are never more results than the list shows', () => {
  const many = Array.from({ length: 100 }, (_, i): Entry => [`Shape${i}`, `api/${i}/`, 'PowerSharp', '', '']);
  assert.equal(search(many, 'shape').length, most);
});
