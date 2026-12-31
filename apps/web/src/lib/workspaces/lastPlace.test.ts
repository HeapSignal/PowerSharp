import { expect, it } from 'vitest';
import { keepPlace, placeOf } from './lastPlace';

function memory(kept: Record<string, string> = {}) {
  return { getItem: (key: string) => kept[key] ?? null, setItem: (key: string, value: string) => void (kept[key] = value), removeItem: (key: string) => void delete kept[key] } as unknown as Storage;
}

it('the slide is kept for each deck', () => {
  const storage = memory();
  keepPlace('a', { ref: 'slide:300', index: 69 }, storage);
  expect(placeOf('a', storage)).toEqual({ ref: 'slide:300', index: 69 });
  expect(placeOf('b', storage)).toBeNull();
});

it.each(['', '{', 'null', '7', '{"ref":1,"index":2}', '{"ref":"slide:1","index":-1}', '{"ref":"slide:1"}'])('what is no place (%j) is none', (text) => {
  expect(placeOf('a', memory({ 'powersharp.slide.a': text }))).toBeNull();
});

it('a browser that keeps nothing breaks nothing', () => {
  const full = { getItem: () => null, setItem: () => { throw new Error('Full'); } } as unknown as Storage;
  expect(() => keepPlace('a', { ref: 'slide:300', index: 1 }, full)).not.toThrow();
  expect(placeOf('a', full)).toBeNull();
});
