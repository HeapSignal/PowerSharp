import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { pauseWhileHidden } from './hiddenTab';

beforeEach(() => void vi.useFakeTimers());
afterEach(() => void vi.useRealTimers());

function setUp(visibilityState: DocumentVisibilityState) {
  const listeners = new Set<() => void>();
  const page = { visibilityState, addEventListener: (_: string, listener: () => void) => void listeners.add(listener), removeEventListener: (_: string, listener: () => void) => void listeners.delete(listener) };
  const target = { pause: vi.fn(), resume: vi.fn() };
  const end = pauseWhileHidden(target, page);
  const become = (state: DocumentVisibilityState) => {
    page.visibilityState = state;
    listeners.forEach((listener) => listener());
  };
  return { target, end, become, listeners };
}

it('pauses a while after the page was hidden, and goes on when somebody looks', () => {
  const { target, become } = setUp('visible');
  become('hidden');
  vi.advanceTimersByTime(4000);
  become('visible');
  vi.advanceTimersByTime(60_000);
  expect(target.pause).not.toHaveBeenCalled();
  become('hidden');
  vi.advanceTimersByTime(5000);
  expect(target.pause).toHaveBeenCalledTimes(1);
  become('visible');
  expect(target.resume).toHaveBeenCalledTimes(2);
});

it('begins paused in a tab that opens in the background, and ends', () => {
  const { target, end, become, listeners } = setUp('hidden');
  expect(target.pause).toHaveBeenCalledTimes(1);
  become('hidden');
  end();
  vi.advanceTimersByTime(60_000);
  expect(target.pause).toHaveBeenCalledTimes(1);
  expect(listeners.size).toBe(0);
});
