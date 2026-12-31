import { App, expect, test } from '../fixtures/app.ts';
import { download } from '../fixtures/download.ts';
import { call, edit } from '../../support/deck.ts';

// What a person runs into in the first hour with the app.

const lengths = () => ({ page: document.documentElement.scrollHeight, window: innerHeight });

test('a long conversation and long lists scroll in their panel and not with the page', async ({ app, page }) => {
  await page.setViewportSize({ width: 1440, height: 700 });
  await app.open('Long');
  for (let i = 1; i <= 5; i++) {
    await app.say('What would you change?');
    await expect(app.log.getByText('What would you change?', { exact: true })).toHaveCount(i);
    await expect(app.status).toContainText('Done');
  }
  expect(await app.log.evaluate((log) => log.scrollHeight > log.clientHeight * 1.5), 'the conversation is longer than its panel').toBe(true);
  for (const tab of ['Conversation', 'Check', 'Versions']) {
    await page.getByRole('tab', { name: tab }).click();
    await page.getByRole('tabpanel', { name: tab }).waitFor();
    const { page: length, window } = await page.evaluate(lengths);
    expect(length, tab).toBeLessThanOrEqual(window);
  }
});

test('on a phone a deck opens with its slide, wherever the page before was scrolled to', async ({ app, page }) => {
  const id = await app.open('Phone');
  await app.say('What would you change?');
  await expect(app.status).toContainText('Done');
  await page.setViewportSize({ width: 390, height: 700 });
  await page.reload();
  await expect(app.log).toContainText('What would you change?');
  await app.mapOf(256);
  expect(await page.evaluate(() => scrollY)).toBe(0);

  await page.evaluate(() => scrollTo(0, 300));
  await page.goto(`${app.server.origin}/#/`);
  await expect(page.getByRole('heading', { name: 'Decks', exact: true })).toBeVisible();
  await expect.poll(() => page.evaluate(() => scrollY)).toBe(0);
  await page.goto(`${app.server.origin}/#/w/${id}`);
  await expect(app.canvas).toBeInViewport();
});

test('a reload and a look at the list lead back to the slide where the person was', async ({ app, page }) => {
  await app.open('Place');
  await app.thumbnail(4).click();
  await app.mapOf(259);
  await page.reload();
  await app.mapOf(259);
  await page.getByRole('link', { name: 'All decks' }).click();
  await page.getByRole('link', { name: 'Place', exact: true }).first().click();
  await app.mapOf(259);
});

test('a deck and its check that did not load come by themselves when the line is back', async ({ page, server, sample, line }) => {
  test.setTimeout(60_000);
  const app = new App(page, server, sample, line.origin);
  const id = await app.open('Back again');
  await page.getByRole('link', { name: 'All decks' }).click();
  const link = page.locator(`a[href="#/w/${id}"]`);
  await link.waitFor();
  line.cut();
  await link.click();
  await expect(page.getByRole('heading', { name: 'This deck cannot be opened' })).toBeVisible();
  line.restore();
  await expect(app.canvas).toBeVisible({ timeout: 20_000 });

  line.cut();
  await expect(page.getByTestId('connection-lost')).toBeVisible();
  await page.getByRole('tab', { name: 'Check' }).click();
  const panel = page.getByRole('tabpanel', { name: 'Check' });
  await expect(panel).toContainText('NETWORK');
  line.restore();
  await page.getByTestId('connection-lost').getByRole('button', { name: /^Try again/ }).click();
  await expect(panel).not.toContainText('NETWORK');
});

test('a deck that was deleted elsewhere says so', async ({ app, page }) => {
  const id = await app.open('Gone');
  await call(app.server, `/api/v1/workspaces/${id}`, { method: 'DELETE' });
  await expect(page.getByRole('status').filter({ hasText: 'PSA4101' })).toContainText('This deck is not there any more.', { timeout: 20_000 });
});

test('a title from right to left keeps its beginning in the list of slides', async ({ app, page }) => {
  const id = await app.open('Directions');
  const text = 'مراجعة الربع الثالث والنتائج المالية للمنطقة الشمالية';
  const shapes = (await (await call(app.server, `/api/v1/workspaces/${id}/slides/256/hitmap?width=960&height=540&scope=topLevel`)).json()) as { entries: { ref: string }[] };
  await edit(app.server, id, { op: 'setText', target: shapes.entries[0]!.ref, text });
  const title = app.thumbnail(1).getByText(text);
  await expect(title).toHaveCSS('direction', 'rtl');
  expect(await title.evaluate((element) => ({ isCut: element.scrollWidth > element.clientWidth, display: getComputedStyle(element).display, end: getComputedStyle(element).textOverflow }))).toEqual({ isCut: true, display: 'block', end: 'ellipsis' });
  await expect(title).toHaveAttribute('title', text);
  await expect(page.getByRole('navigation', { name: 'Slides' })).toBeVisible();
});

test('a file with nothing in it is refused with the reason', async ({ app, page }) => {
  await app.signIn();
  await page.getByRole('button', { name: 'New deck' }).click();
  const dialog = page.getByRole('dialog', { name: 'New deck' });
  await dialog.getByLabel('A deck of mine').check();
  await dialog.getByLabel('File').setInputFiles({ name: 'nothing.pptx', mimeType: 'application/octet-stream', buffer: Buffer.alloc(0) });
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(dialog.getByRole('alert')).toContainText('The file is empty.');
  await expect(dialog.getByRole('alert')).toContainText('Look for another copy of the file');
  await expect(dialog.getByRole('alert')).toContainText('PSA4112');
});

test('a tall question is shown from its beginning', async ({ app, page }) => {
  await page.setViewportSize({ width: 1440, height: 700 });
  await app.open('Tall', 'empty');
  await expect(page.getByRole('main')).toContainText('Say what the deck is about, or add a slide.');
  await app.say('Make me a deck');
  await expect(app.card.getByRole('button', { name: 'Build', exact: false }).first()).toBeAttached();
  await expect(app.card.getByRole('heading').first()).toBeInViewport();
});

test('a file that the agent exported is downloaded where the conversation names it', async ({ app, page }) => {
  await app.open('Exported');
  await app.say('Export it');
  await app.card.getByRole('button', { name: 'Approve' }).click();
  await expect(app.log.getByText('The file is ready.')).toBeVisible();
  const button = app.log.getByRole('button', { name: 'Download deck.md' });
  await download(page, 'deck.md', () => button.click());
  await page.reload();
  await expect(button).toBeVisible();
});

test('the elements of a slide are not said to be none while they load', async ({ app, page }) => {
  await app.open('Parts');
  await page.getByText(/^Elements/).click();
  let release = () => {};
  const held = new Promise<void>((resolve) => (release = resolve));
  await page.route('**/slides/*/hitmap*', async (route) => {
    await held;
    await route.continue();
  });
  await app.thumbnail(2).click();
  const list = page.locator('details').filter({ hasText: 'Elements' });
  await expect(list).toContainText('Loading…');
  release();
  await app.mapOf(257);
  await expect(list).not.toContainText('Loading…');
});
