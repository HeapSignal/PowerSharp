import { App, expect, test } from '../fixtures/app.ts';
import { hold, refuse } from '../fixtures/slow.ts';
import { call, createWorkspace, edit } from '../../support/deck.ts';

// What happens between a click and the answer of a slow or failing server (FR-AGT-415, FR-AGT-433).

const PIXEL = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');

const notesOf = async (app: App, id: string, slide: number): Promise<string> =>
  ((await (await call(app.server, `/api/v1/workspaces/${id}/slides/${slide}/view?detail=layout`)).json()) as { deck: { slides: { notes?: string }[] } }).deck.slides[0]?.notes ?? '';

test('notes that are being written stay with their slide while the agent goes to another one', async ({ app, page }) => {
  const id = await app.open('Notes');
  await edit(app.server, id, { op: 'setNotes', slide: 'slide:258', text: 'Notes of slide 3' });
  // The request waits, not the answer: the page hears from the state of the workspace too where the agent is.
  const run = await hold(page, /\/agui$/, 'POST', 'request');
  await app.say('Polish the third slide');
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Notes of the slide' });
  await dialog.getByLabel('Notes').fill('Half a thought');
  await run.arrived();
  run.release();
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 3/);
  await expect(app.status).toContainText('Done');
  await expect(dialog.getByLabel('Notes')).toHaveValue('Half a thought');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(await notesOf(app, id, 256)).toBe('Half a thought');
  expect(await notesOf(app, id, 258)).toBe('Notes of slide 3');
});

test('notes are saved also when the page has just got a new version and reads the slide anew', async ({ app, page }) => {
  const id = await app.open('Saved at once');
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Notes of the slide' });
  await dialog.getByLabel('Notes').fill('Half a thought');
  const contents = await hold(page, /\/slides\/256\/view/);
  await edit(app.server, id, { op: 'setNotes', slide: 'slide:258', text: 'Notes of slide 3' });
  await contents.arrived();
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog.getByRole('button', { name: 'Saving' })).toBeVisible();
  contents.release();
  await expect(dialog).toBeHidden();
  expect(await notesOf(app, id, 256)).toBe('Half a thought');
  expect(await notesOf(app, id, 258)).toBe('Notes of slide 3');
});

test('what was written for a slide that somebody deletes can still be copied', async ({ app, page }) => {
  const id = await app.open('Gone');
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Notes of the slide' });
  await dialog.getByLabel('Notes').fill('Half a thought');
  await edit(app.server, id, { op: 'deleteSlide', slides: ['slide:256'] });
  await expect(app.thumbnails).toHaveCount(4);
  await expect(dialog.getByLabel('Notes')).toHaveValue('Half a thought');
  await expect(dialog.getByRole('alert')).toContainText('no longer in the deck');
  await expect(dialog.getByRole('button', { name: 'Save' })).toBeDisabled();
});

test('the notes open after they could not be read the first time', async ({ app, page }) => {
  await app.open('Again');
  await refuse(page, /\/slides\/256\/view/);
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  await expect(page.getByRole('alert').filter({ hasText: 'could not be read' })).toBeVisible();
  await page.getByRole('button', { name: /^Dismiss/ }).click();
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'Notes of the slide' })).toBeVisible();
});

test('notes begin with what the deck has when they are opened', async ({ app, page }) => {
  const id = await app.open('Fresh');
  const notes = page.getByRole('dialog').getByLabel('Notes');
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  await expect(notes).toHaveValue('');
  await page.keyboard.press('Escape');
  await edit(app.server, id, { op: 'setNotes', slide: 'slide:256', text: 'Of another page' });
  await expect(page.getByRole('button', { name: 'Undo', exact: true })).toBeEnabled();
  const contents = await hold(page, /\/slides\/256\/view/);
  await page.getByRole('button', { name: 'Notes', exact: true }).click();
  await contents.arrived();
  await expect(notes).toHaveCount(0);
  contents.release();
  await expect(notes).toHaveValue('Of another page');
  await expect(page.getByTestId('stale')).toHaveCount(0);
});

test('a form that was closed while it was saved closes no other one, and its failure is shown', async ({ app, page }) => {
  await app.open('Closed');
  const write = async (text: string) => {
    await page.getByRole('button', { name: 'Notes', exact: true }).click();
    await page.getByRole('dialog').getByLabel('Notes').fill(text);
  };
  const answer = await hold(page, /\/operations$/);
  await write('First');
  await page.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
  await answer.arrived();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await write('Second');
  answer.release();
  await expect(page.getByRole('dialog').getByRole('status')).toHaveText('Notes changed.');
  await expect(page.getByRole('dialog').getByLabel('Notes')).toHaveValue('Second');
  // It began with what was saved, so it tells of no change of somebody else.
  await expect(page.getByTestId('stale')).toHaveCount(0);
  await page.keyboard.press('Escape');

  const arrived = Promise.withResolvers<void>();
  const released = Promise.withResolvers<void>();
  await page.route(/\/operations$/, async (route) => {
    arrived.resolve();
    await released.promise;
    await route.fulfill({ status: 422, contentType: 'application/problem+json', json: { title: 'x', status: 422, detail: 'No.', code: 'PSA0905' } });
  });
  await write('Third');
  await page.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
  await arrived.promise;
  await page.keyboard.press('Escape');
  released.resolve();
  await expect(page.getByRole('alert').filter({ hasText: 'PSA0905' })).toBeVisible();
});

test('undo waits for the change that is on its way, and each press is a step', async ({ app, page }) => {
  await app.open('Undo');
  await app.thumbnail(5).click();
  await page.getByRole('button', { name: 'Hide the slide' }).click();
  await expect(app.thumbnail(5)).toContainText('Hidden');
  const answer = await hold(page, /\/operations$/);
  await page.getByRole('button', { name: 'Delete the slide' }).click();
  await answer.arrived();
  await page.keyboard.press('ControlOrMeta+Z');
  await page.keyboard.press('ControlOrMeta+Z');
  answer.release();
  await expect(app.thumbnails).toHaveCount(5);
  await expect(app.thumbnail(5)).not.toContainText('Hidden');
  await expect(app.conflict).toHaveCount(0);
});

test('an element is deleted with the key before its contents are here', async ({ app, page }) => {
  await app.open('Delete');
  await page.getByText(/^Elements/).click();
  const list = page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button');
  await expect(list).toHaveCount(2);
  const contents = await hold(page, /\/slides\/256\/view/);
  await list.first().click();
  await contents.arrived();
  await list.first().press('Delete');
  await expect(list).toHaveCount(1);
  contents.release();
});

test('a move with the arrow keys is not lost when the person goes on at once', async ({ app, page }) => {
  await app.open('Moved');
  const batches = app.batches();
  await app.select('Shape 1');
  await page.getByTestId('move').focus();
  await page.keyboard.press('ArrowRight');
  await page.keyboard.press('PageDown');
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 2/);
  await expect.poll(() => batches.length).toBe(1);
});

test('a slide that is dragged is the one that is dropped, also when somebody adds a slide meanwhile', async ({ app, page }) => {
  const id = await app.open('Dragged');
  const [from, to] = [(await app.thumbnail(2).boundingBox())!, (await app.thumbnail(4).boundingBox())!];
  await page.mouse.move(from.x + 40, from.y + 30);
  await page.mouse.down();
  await page.mouse.move(from.x + 40, from.y + 60, { steps: 4 });
  await edit(app.server, id, { op: 'duplicateSlide', slide: 'slide:256' });
  await expect(app.thumbnails).toHaveCount(6);
  await page.mouse.move(to.x + 40, to.y + to.height - 4, { steps: 4 });
  await page.mouse.up();
  await expect(app.thumbnail(2)).toContainText('Q3 review');
  await expect(app.thumbnail(3)).not.toContainText('Where we stand');
  await expect(app.thumbnails.filter({ hasText: 'Where we stand' })).toHaveCount(1);
  await expect(app.thumbnail(4)).toContainText('Where we stand');
});

test('a message waits for the file that is still on its way', async ({ app, page }) => {
  await app.open('Upload');
  const upload = await hold(page, /\/files$/, 'POST', 'request');
  await page.getByTestId('attach-input').setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: PIXEL });
  await upload.arrived();
  await app.say('Use this picture');
  await expect(page.getByText('Goes out when the file is there')).toBeVisible();
  await expect(app.composer).toHaveValue('Use this picture');
  upload.release();
  await expect(app.log.getByText('logo.png')).toBeVisible();
  await expect(app.composer).toHaveValue('');
});

test('a message that waited takes the focus from nobody', async ({ app, page }) => {
  await app.open('Focus');
  await app.say('Give me a long answer');
  await expect(app.log.getByText('Sentence 2 of a long answer.')).toBeVisible();
  await app.say('Hello');
  await page.getByRole('button', { name: 'Notes', exact: true }).focus();
  // Another page of the person stops the run.
  const runs = page.waitForRequest(/\/cancel$/);
  await app.status.getByRole('button', { name: 'Stop' }).evaluate((button: HTMLButtonElement) => button.click());
  await runs;
  await expect(app.log.getByText('I have nothing to change.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Notes', exact: true })).toBeFocused();
});

test('a message that is written on while it waits is not sent half done', async ({ app, page }) => {
  await app.open('Written on');
  await app.say('Give me a long answer');
  await expect(app.log.getByText('Sentence 2 of a long answer.')).toBeVisible();
  await app.say('Hello');
  await expect(page.getByText('Goes out when the agent is done')).toBeVisible();
  await app.composer.pressSequentially(', and');
  await expect(page.getByText('Goes out when the agent is done')).toHaveCount(0);
  await app.status.getByRole('button', { name: 'Stop' }).click();
  await expect(app.status).toContainText('Stopped');
  await page.waitForTimeout(300);
  await expect(app.composer).toHaveValue('Hello, and');
});

test('a translation that was called off leads nowhere, also when the dialog is open again', async ({ app, page }) => {
  await app.open('Called off');
  const copy = await hold(page, /\/workspaces$/, 'POST', 'request');
  await page.getByTestId('open-commands').click();
  await page.getByRole('dialog').getByRole('button', { name: 'Translate into a new deck' }).click();
  await page.getByRole('dialog').getByLabel('Language').selectOption('de-DE');
  await page.getByRole('dialog').getByRole('button', { name: 'Start' }).click();
  await copy.arrived();
  await page.keyboard.press('Escape');
  await page.getByTestId('open-commands').click();
  const gone = page.waitForResponse((response) => response.request().method() === 'DELETE');
  copy.release();
  expect((await gone).status()).toBe(204);
  await expect(page.getByRole('dialog')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Called off', includeHidden: true })).toHaveCount(1);
});

test('a word that is chosen from an input method sends nothing', async ({ app, page }) => {
  await app.open('Input method');
  await app.composer.fill('日本');
  // Safari ends the composition before it tells the key.
  await app.composer.evaluate((field) => field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', keyCode: 229, bubbles: true, cancelable: true })));
  await page.waitForTimeout(200);
  await expect(app.composer).toHaveValue('日本');
});

test('pictures and elements that a broken line held back come when it is back', async ({ page, server, sample, line }) => {
  const app = new App(page, server, sample, line.origin);
  await app.open('Pictures');
  await expect(app.thumbnail(5).locator('img')).toBeVisible();
  line.cut();
  await expect(page.getByTestId('connection-lost')).toBeVisible();
  await app.thumbnail(3).click();
  await expect(app.canvas.getByText('NETWORK')).toBeVisible();
  line.restore();
  await page.getByRole('button', { name: /^Try again/ }).first().click();
  await expect(page.getByTestId('connection-lost')).toBeHidden();
  await app.mapOf(258);
  await expect(app.canvas.getByText('NETWORK')).toHaveCount(0);
});

test('an export that fails after its dialog was closed is told', async ({ app, page }) => {
  await app.open('Late');
  const released = Promise.withResolvers<void>();
  await page.route(/\/exports$/, async (route) => {
    await released.promise;
    await route.fulfill({ status: 422, contentType: 'application/problem+json', json: { title: 'x', status: 422, detail: 'No.', code: 'PSA2701' } });
  });
  await page.getByRole('button', { name: 'Export' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Export' }).click();
  await page.keyboard.press('Escape');
  released.resolve();
  await expect(page.getByRole('alert').filter({ hasText: 'PSA2701' })).toBeVisible();
});

test('the full screen shows no slide under the name of another one, and stays where the person is', async ({ app, page }) => {
  await app.open('Shown');
  await expect(app.thumbnail(2).locator('img')).toBeVisible();
  const run = await hold(page, /\/agui$/, 'POST', 'request');
  await app.say('Polish the third slide');
  await page.getByRole('button', { name: 'Show full screen' }).click();
  const picture = page.getByRole('dialog').getByRole('img');
  await expect(picture).toHaveAttribute('alt', /^Slide 1/);
  await run.arrived();
  run.release();
  await expect(app.thumbnail(3)).toContainText('Polished');
  await page.waitForTimeout(300);
  await expect(picture).toHaveAttribute('alt', /^Slide 1/);

  const first = await picture.getAttribute('src');
  const large = await hold(page, /\/slides\/257\/image\?/);
  await page.keyboard.press('ArrowRight');
  await expect(picture).toHaveAttribute('alt', /^Slide 2/);
  await large.arrived();
  expect(await picture.getAttribute('src')).not.toBe(first);
  large.release();
});

test('a list of decks that comes late brings no deleted deck back', async ({ app, page }) => {
  const id = await createWorkspace(app.server, 'Short life');
  await createWorkspace(app.server, 'Other deck');
  await app.signIn();
  await expect(page.getByRole('link', { name: 'Short life' })).toBeVisible();
  // The list after the new name is slow, and meanwhile the deck goes.
  const list = await hold(page, /\/workspaces$/, 'GET');
  await page.getByRole('button', { name: 'Rename Short life' }).click();
  await page.getByRole('dialog').getByLabel('Name').fill('Shorter life');
  await page.keyboard.press('Enter');
  await list.arrived();
  await page.getByRole('button', { name: 'Delete Short life' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Delete the deck' }).click();
  await expect(page.getByRole('link', { name: /Short/ })).toHaveCount(0);
  list.release();
  await page.waitForTimeout(300);
  await expect(page.getByRole('link', { name: /Short/ })).toHaveCount(0);
  expect((await fetch(`${app.server.origin}/api/v1/workspaces/${id}`, { headers: { Authorization: `Bearer ${app.server.token}` } })).status).toBe(404);
});

test('two decks are downloaded at once, and each says so', async ({ app, page }) => {
  await createWorkspace(app.server, 'Left', app.sample);
  await createWorkspace(app.server, 'Right', app.sample);
  await app.signIn();
  const left = await hold(page, /\/deck$/);
  await page.getByRole('button', { name: /^Download.*Left/ }).click();
  await left.arrived();
  const right = await hold(page, /\/deck$/);
  await page.getByRole('button', { name: /^Download.*Right/ }).click();
  await right.arrived();
  await expect(page.getByRole('button', { name: /^Download.*Left/ })).toBeDisabled();
  await expect(page.getByRole('button', { name: /^Download.*Right/ })).toBeDisabled();
  left.release();
  right.release();
  await expect(page.getByRole('button', { name: /^Download.*Left/ })).toBeEnabled();
  await expect(page.getByRole('button', { name: /^Download.*Right/ })).toBeEnabled();
});

test('a dialog of the decks that was closed while it was sent closes no other one and leads nowhere', async ({ app, page }) => {
  await createWorkspace(app.server, 'Closing');
  await createWorkspace(app.server, 'Staying');
  await app.signIn();
  const answer = await hold(page, /\/workspaces\/[^/]+$/, 'PATCH');
  await page.getByRole('button', { name: 'Rename Closing' }).click();
  await page.getByRole('dialog').getByLabel('Name').fill('Closed');
  await page.keyboard.press('Enter');
  await answer.arrived();
  await page.keyboard.press('Escape');
  await page.getByRole('button', { name: 'Rename Staying' }).click();
  await page.getByRole('dialog').getByLabel('Name').fill('Half a name');
  answer.release();
  await expect(page.getByRole('link', { name: 'Closed', includeHidden: true })).toHaveCount(1);
  await expect(page.getByRole('dialog').getByLabel('Name')).toHaveValue('Half a name');
  await page.keyboard.press('Escape');

  const created = await hold(page, /\/workspaces$/, 'POST');
  await page.getByRole('button', { name: 'New deck' }).click();
  await page.getByRole('dialog').getByLabel('Name').fill('Never made');
  await page.keyboard.press('Enter');
  await created.arrived();
  await page.keyboard.press('Escape');
  const gone = page.waitForResponse((response) => response.request().method() === 'DELETE');
  created.release();
  expect((await gone).status()).toBe(204);
  await expect(page.getByRole('heading', { name: 'Decks' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Never made' })).toHaveCount(0);
});

test('a deck that was brought in and could not be named is not brought in twice', async ({ app, page, sample }) => {
  await app.signIn();
  await refuse(page, /\/workspaces\/[^/]+$/, { method: 'PATCH' });
  let sent = 0;
  page.on('request', (request) => (sent += request.method() === 'POST' && request.url().endsWith('/workspaces') ? 1 : 0));
  await page.getByRole('button', { name: 'New deck' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Name').fill('Once');
  await dialog.getByLabel('A deck of mine').check();
  await dialog.getByLabel('File').setInputFiles({ name: 'mine.pptx', mimeType: 'application/octet-stream', buffer: Buffer.from(sample) });
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(dialog.getByRole('alert')).toContainText('PSA4109');
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(page.getByRole('heading', { name: 'Once' })).toBeVisible();
  expect(sent).toBe(1);
});

test('a deck that another tab has deleted goes from the list, and its page says so', async ({ app, page }) => {
  const id = await createWorkspace(app.server, 'Twice deleted');
  await app.signIn();
  await expect(page.getByRole('link', { name: 'Twice deleted' })).toBeVisible();
  await call(app.server, `/api/v1/workspaces/${id}`, { method: 'DELETE' });
  await page.getByRole('button', { name: 'Delete Twice deleted' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Delete the deck' }).click();
  await expect(page.getByRole('link', { name: 'Twice deleted' })).toHaveCount(0);

  const other = await app.open('Deleted below');
  await call(app.server, `/api/v1/workspaces/${other}`, { method: 'DELETE' });
  await expect(page.getByRole('main').getByRole('link', { name: 'All decks' }).or(page.locator('.banner').getByRole('link', { name: 'All decks' }))).toBeVisible();
});
