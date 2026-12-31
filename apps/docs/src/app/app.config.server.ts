import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { type ApplicationConfig, mergeApplicationConfig } from '@angular/core';
import { provideServerRendering, RenderMode, type ServerRoute, withRoutes } from '@angular/ssr';
import { appConfig } from './app.config';
import { playgrounds } from './app.routes';
import { READ, type Read } from './content';

/** The content of the version that is built: tools/DocsSite has written it, and DOCS_CONTENT names the folder. */
const folder = process.env['DOCS_CONTENT'] ?? '';
const shared = new Map<string, Promise<unknown>>();

const read: Read = path => {
  // Thousands of pages have the same lists beside them.
  const known = shared.get(path);
  if (known) return known;
  const content = readFile(join(folder, path), 'utf8').then(text => JSON.parse(text) as unknown);
  if (path.startsWith('lists/') || path === 'site.json') shared.set(path, content);
  return content;
};

const routes: ServerRoute[] = [
  { path: '', renderMode: RenderMode.Prerender },
  {
    path: '**',
    renderMode: RenderMode.Prerender,
    getPrerenderParams: async () => ((await read('pages.json')) as string[]).map(page => page.replace(/\/$/, '')).filter(page => page !== '' && !playgrounds.includes(page)).map(page => ({ '**': page })),
  },
];

const server: ApplicationConfig = { providers: [provideServerRendering(withRoutes(routes)), { provide: READ, useValue: read }] };
export const serverConfig = mergeApplicationConfig(appConfig, server);
