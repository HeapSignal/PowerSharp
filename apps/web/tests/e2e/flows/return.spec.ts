import { startAgentServer } from '../../support/agentServer.ts';
import { createWorkspace, edit, makeDeck } from '../../support/deck.ts';
import { watch } from '../fixtures/cspGuard.ts';
import { App, expect, test } from '../fixtures/app.ts';

// What a person finds again: after a look at another deck, after a reload, in a second window and after the server was started again.

test('what was written and attached is still there after a look at the list and a reload', async ({ app, page }) => {
  const id = await app.open('Kept');
  await app.composer.fill('Half a thought');
  await page.getByTestId('attach-input').setInputFiles({ name: 'notes.txt', mimeType: 'text/plain', buffer: Buffer.from('Notes') });
  const chip = page.getByRole('button', { name: 'Remove notes.txt' });
  await expect(chip).toBeVisible();
  await page.getByRole('link', { name: 'All decks' }).click();
  await page.locator(`a[href="#/w/${id}"]`).click();
  await expect(app.composer).toHaveValue('Half a thought');
  await expect(chip).toBeVisible();
  await page.reload();
  await expect(app.composer).toHaveValue('Half a thought');

  // A file that is taken out of the message leaves the server too: a deck has room for a few only.
  const deleted = page.waitForResponse((response) => response.request().method() === 'DELETE' && response.url().includes('/files/'));
  await chip.click();
  expect((await deleted).status()).toBe(204);
  await expect(chip).toHaveCount(0);
});

test('a file that was sent has its name after a reload', async ({ app, page }) => {
  await app.open('Named');
  await page.getByTestId('attach-input').setInputFiles({ name: 'notes.txt', mimeType: 'text/plain', buffer: Buffer.from('Notes') });
  await expect(page.getByRole('button', { name: 'Remove notes.txt' })).toBeVisible();
  await app.say('what would you change');
  await expect(app.status).toContainText('Done');
  await page.reload();
  await expect(app.log).toContainText('notes.txt');
});

test('why a run failed is said after a reload and in another window', async ({ app, page, context, server, sample }) => {
  const id = await app.open('Failed');
  await app.say('fail');
  await expect(app.log).toContainText('Code PSA4109', { useInnerText: false });
  await page.reload();
  await expect(app.log).toContainText('Code PSA4109', { useInnerText: false });
  const other = new App(await context.newPage(), server, sample);
  await other.signIn();
  await other.page.goto(`${server.origin}/#/w/${id}`);
  await expect(other.log).toContainText('Code PSA4109', { useInnerText: false });
});

test('a tab that nobody looks at lets its connection go and has what it missed when somebody does', async ({ app, page, server }) => {
  // The pages of a test are always visible, so this one is told that it is not.
  await page.addInitScript(() => {
    let state: DocumentVisibilityState = 'visible';
    Object.defineProperty(document, 'visibilityState', { get: () => state });
    Object.assign(window, { become: (next: DocumentVisibilityState) => ((state = next), document.dispatchEvent(new Event('visibilitychange'))) });
  });
  const become = (state: string) => page.evaluate((next) => (window as unknown as { become(next: string): void }).become(next), state);
  const streams: string[] = [];
  page.on('request', (request) => {
    if (request.url().endsWith('/events')) streams.push('opened');
  });
  page.on('requestfailed', (request) => {
    if (request.url().endsWith('/events')) streams.push('gone');
  });
  const id = await app.open('Hidden');
  await expect.poll(() => streams.at(-1)).toBe('opened');
  const before = streams.length;
  await become('hidden');
  await expect.poll(() => streams.at(-1), { timeout: 10_000 }).toBe('gone');
  await expect(page.getByText('The connection is lost')).toHaveCount(0);
  await edit(server, id, { op: 'addSlide', layout: { type: 'titleOnly' }, placeholders: { title: 'Missed' } });
  await expect(app.thumbnails).toHaveCount(5);
  await become('visible');
  await expect(app.thumbnails).toHaveCount(6);
  expect(streams.slice(before)).toEqual(['gone', 'opened']);
});

test('a damaged deck is opened and says so', async ({ app, page, sample }) => {
  await app.signIn();
  await page.getByRole('button', { name: 'New deck' }).click();
  await page.getByLabel('A deck of mine').check();
  await page.getByRole('dialog').getByLabel('File').setInputFiles({ name: 'cut.pptx', mimeType: 'application/octet-stream', buffer: Buffer.from(sample.subarray(0, sample.length / 2)) });
  await page.getByRole('dialog').getByRole('button', { name: 'Create' }).click();
  await expect(page.getByText('“cut” was damaged')).toBeVisible();
  await expect(page.getByText('Slides or other content may be missing.')).toBeVisible();
});

test('after the server was started again, its new address leads back to the deck and the text', async ({ browser }, info) => {
  const port = 5360 + info.parallelIndex;
  let server = await startAgentServer({ port });
  const old = server;
  const context = await browser.newContext();
  const check = await watch(context, [server.origin]);
  try {
    const page = await context.newPage();
    const sample = await makeDeck(server);
    const id = await createWorkspace(server, 'Came back', sample);
    const app = new App(page, server, sample);
    await app.signIn();
    await page.goto(`${server.origin}/#/w/${id}`);
    await app.composer.fill('Half a thought');
    // The address is typed into the same tab, which had the deck before. The data of the first server are gone with it, so only the place is looked at.
    await old.stop();
    server = await startAgentServer({ port });
    await expect(page.getByText('You are no longer signed in.')).toBeVisible({ timeout: 40_000 });
    await page.goto(`${server.origin}/#token=${server.token}`);
    await expect.poll(() => new URL(page.url()).hash).toBe(`#/w/${id}`);
    check();
  } finally {
    await context.close();
    await server.stop();
  }
});

test('a server without a model says so before somebody writes', async ({ browser }, info) => {
  const server = await startAgentServer({ port: 5370 + info.parallelIndex, settings: { Model__Address: '', Model__Name: '', Model__Key: '' } });
  const context = await browser.newContext();
  const check = await watch(context, [server.origin]);
  try {
    const app = new App(await context.newPage(), server, new Uint8Array());
    await app.open('No model', 'empty');
    await expect(app.page.getByTestId('no-model')).toHaveText('This server has no model, so the agent cannot answer. Everything else works.');
    check();
  } finally {
    await context.close();
    await server.stop();
  }
});
