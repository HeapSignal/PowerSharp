import type { Locator, Page } from '@playwright/test';
import { expect, test } from '../fixtures/app.ts';
import { createWorkspace, edit } from '../../support/deck.ts';

// Where the focus is after each action (FR-AGT-420). A control that switches itself off or goes away would leave a person with a keyboard at the top of the page.

/** Presses a control with the keyboard. */
async function press(target: Locator): Promise<void> {
  await target.focus();
  await target.press('Enter');
}

const isLost = (page: Page): Promise<boolean> => page.evaluate(() => document.activeElement === null || document.activeElement === document.body);

test('a button that waits for the server keeps the focus', async ({ app, page }) => {
  await app.open('Kept');
  const button = (name: string | RegExp) => page.getByRole('button', { name, exact: true });
  await app.thumbnail(3).click();
  await press(button('Hide the slide'));
  await expect(app.thumbnail(3)).toContainText('Hidden');
  await expect(button('Show the slide again')).toBeFocused();
  await press(button('Duplicate the slide'));
  await expect(app.thumbnails).toHaveCount(6);
  await expect(button('Duplicate the slide')).toBeFocused();
  await press(button('Move the slide back'));
  await expect(button('Move the slide back')).toBeFocused();
  await press(button('Delete the slide'));
  await expect(app.thumbnails).toHaveCount(5);
  await expect(button('Delete the slide')).toBeFocused();

  await press(button('Undo'));
  await expect(app.thumbnails).toHaveCount(6);
  await expect(button('Undo')).toBeFocused();
  await press(button('Redo'));
  await expect(app.thumbnails).toHaveCount(5);
  // There is nothing more to redo, and the focus is still there.
  await expect(button('Redo')).toBeDisabled();
  await expect(button('Redo')).toBeFocused();

  const [download] = await Promise.all([page.waitForEvent('download'), press(page.getByRole('button', { name: /^Download/ }))]);
  await download.path();
  await expect(page.getByRole('button', { name: /^Download/ })).toBeFocused();
});

test('the last slide and the largest zoom do not take the focus away', async ({ app, page }) => {
  await app.open('Ends');
  await app.thumbnail(4).click();
  const next = page.getByRole('button', { name: 'Next slide' });
  await press(next);
  await expect(app.canvas.getByRole('img')).toHaveAttribute('alt', /^Slide 5/);
  await expect(next).toBeDisabled();
  await expect(next).toBeFocused();
  const fit = page.getByRole('button', { name: 'Fit' });
  await page.getByRole('button', { name: 'Zoom in' }).click();
  await press(fit);
  await expect(page.getByTestId('zoom')).toHaveText('100%');
  await expect(fit).toBeFocused();
});

test('the focus goes to the message when the run or the question is over', async ({ app }) => {
  await app.open('Over');
  await app.say('Give me a long answer');
  const stop = app.status.getByRole('button', { name: 'Stop' });
  await expect(app.log.getByText('Sentence 2 of a long answer.')).toBeVisible();
  await press(stop);
  await expect(app.status).toContainText('Stopped');
  await expect(app.composer).toBeFocused();

  await app.say('Delete the last slide');
  await press(app.card.getByRole('button', { name: 'Decline…' }));
  await press(app.card.getByRole('button', { name: 'Back' }));
  await expect(app.card.getByRole('button', { name: 'Decline…' })).toBeFocused();
  await press(app.card.getByRole('button', { name: 'Approve' }));
  await expect(app.thumbnails).toHaveCount(4);
  await expect(app.composer).toBeFocused();
});

test('what is closed or taken away hands the focus on', async ({ app, page }) => {
  await app.open('Handed on');
  await press(page.getByRole('button', { name: 'Do not mention slide 1' }));
  await expect(page.getByRole('button', { name: 'Do not mention slide 1' })).toHaveCount(0);
  await expect(app.composer).toBeFocused();

  for (const name of ['one.exe', 'two.exe'])
    await page.getByTestId('attach-input').setInputFiles({ name, mimeType: 'application/octet-stream', buffer: Buffer.from('MZ\0\0') });
  const dismiss = page.getByRole('button', { name: /^Dismiss/ });
  await expect(dismiss).toHaveCount(2);
  await press(dismiss.first());
  await expect(dismiss).toHaveCount(1);
  await expect(dismiss).toBeFocused();
  await press(dismiss);
  await expect(dismiss).toHaveCount(0);
  expect(await isLost(page)).toBe(false);
});

test('what works on an element, a finding or a version hands the focus on', async ({ app, page }) => {
  const id = await app.open('Works on');
  await edit(app.server, id, { op: 'addShape', parent: 'slide:256', kind: 'vectorShape', preset: 'rect', bounds: { x: '30cm', y: '12cm', width: '8cm', height: '3cm' } });
  await page.getByText(/^Elements/).click();
  const elements = page.getByRole('list', { name: 'Elements of the slide' }).getByRole('button');
  await expect(elements).toHaveCount(3);
  await elements.last().click();
  await elements.last().press('Delete');
  await expect(elements).toHaveCount(2);
  await expect(page.getByText(/^Elements/)).toBeFocused();
  await elements.last().click();
  await press(page.getByRole('group', { name: 'Edit', exact: true }).getByRole('button', { name: 'Delete' }));
  await expect(elements).toHaveCount(1);
  await expect(page.getByText(/^Elements/)).toBeFocused();

  await page.getByRole('tab', { name: 'Versions' }).click();
  const undo = page.getByTestId('changes').getByRole('button', { name: 'Undo this' }).first();
  await press(undo);
  await expect(elements).toHaveCount(2);
  expect(await isLost(page)).toBe(false);

  await page.getByRole('tab', { name: 'Check' }).click();
  await press(page.getByRole('button', { name: 'Ask the agent' }).first());
  await expect(app.log.getByText(/^Fix the finding/)).toBeVisible();
  await expect(app.composer).toBeFocused();
});

test('a page that is opened tells its name and takes the focus', async ({ app, page }) => {
  await createWorkspace(app.server, 'By link', app.sample);
  await app.signIn();
  await press(page.getByRole('link', { name: 'By link' }));
  await expect(page.getByRole('heading', { name: 'By link' })).toBeFocused();
  await press(page.getByRole('link', { name: 'All decks' }));
  await expect(page.getByRole('heading', { name: 'Decks' })).toBeFocused();
});

test('a dialog that is dragged out of stays open, and a click beside it closes it', async ({ app, page }) => {
  await app.signIn();
  await page.getByRole('button', { name: 'New deck' }).click();
  const field = page.getByRole('dialog').getByLabel('Name');
  await field.fill('A name that is marked with the mouse');
  const box = (await field.boundingBox())!;
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down();
  await page.mouse.move(5, box.y + box.height / 2, { steps: 5 });
  await page.mouse.up();
  await expect(field).toHaveValue('A name that is marked with the mouse');
  await page.mouse.click(5, 5);
  await expect(page.getByRole('dialog')).toHaveCount(0);
});

test('what happens while a dialog is open is said inside of it', async ({ app, page }) => {
  await app.open('Said');
  await page.getByRole('button', { name: 'Export' }).click();
  const dialog = page.getByRole('dialog', { name: 'Export' });
  await dialog.getByRole('button', { name: 'Export' }).click();
  await expect(dialog.getByRole('button', { name: 'Download Said.pdf' })).toBeVisible();
  // Everything behind a modal dialog is silent.
  await expect(dialog.getByRole('status').filter({ hasText: 'Said.pdf' })).toHaveCount(1);
});
